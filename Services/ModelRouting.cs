using Microsoft.Extensions.DependencyInjection;
using WPFLLM.Models;
using Ziarno;

namespace WPFLLM.Services;

public static class ModelTasks
{
    public const string Chat = "chat";
    public const string Analysis = "document-analysis";
    public const string Title = "conversation-title";
    public const string Embedding = "library";
}

public sealed record ProviderRoute(string Type, string Endpoint, string Model, string? EmbeddingModel);
public sealed record InvalidRoute(string Message);
public union RouteResult(ProviderRoute, InvalidRoute);

public static class ModelRouting
{
    public static bool SafeEndpoint(string? address) => Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && (uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback))
        && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;

    public static RouteResult Select(AppSettings s)
    {
        if (string.IsNullOrWhiteSpace(s.Model)) return new InvalidRoute("Choose a chat model in Settings.");
        if (!SafeEndpoint(s.ApiEndpoint)) return new InvalidRoute("Use HTTPS or a loopback endpoint.");
        var endpoint = s.ApiEndpoint.Trim().TrimEnd('/');
        var model = s.Model.Trim();
        var embedding = string.IsNullOrWhiteSpace(s.EmbeddingModel) ? null : s.EmbeddingModel.Trim();
        if (s.UseOpenRouter)
        {
            if (!endpoint.Equals(ApiProviders.OpenRouterEndpoint, StringComparison.OrdinalIgnoreCase))
                return new InvalidRoute("OpenRouter requires its own endpoint. Choose direct mode for a custom server.");
            if (embedding is not null && !embedding.Contains('/')) embedding = $"openai/{embedding}";
            return new ProviderRoute("OpenAICompatible", endpoint, model, embedding);
        }

        var type = s.NativeProvider switch
        {
            "OpenAI" when endpoint.Equals(ApiProviders.GetEndpoint("OpenAI"), StringComparison.OrdinalIgnoreCase) => "OpenAI",
            "Anthropic" => "Anthropic",
            "Google" => "GeminiApi",
            "Azure OpenAI" => "AzureOpenAI",
            _ => "OpenAICompatible",
        };
        return new ProviderRoute(type, endpoint, model, type is "OpenAI" or "AzureOpenAI" ? embedding : null);
    }

    internal static ServiceProvider Build(AppSettings settings, ProviderRoute route, IStatusService? status,
        IEnumerable<ILlmUsageSink> sinks, string? organization)
    {
        var services = new ServiceCollection();
        services.AddZiarno(options =>
        {
            options.Retry.MaxRetries = 0;
            options.UseKnownPricing = true;
            options.Providers["chat"] = new ProviderOptions
            {
                Type = route.Type,
                ApiKey = settings.ApiKey,
                Endpoint = route.Type is "GeminiApi" or "Anthropic" &&
                    route.Endpoint.Equals(ApiProviders.GetEndpoint(settings.NativeProvider), StringComparison.OrdinalIgnoreCase)
                    ? null : route.Endpoint,
            };
            options.Models["selected"] = new ModelOptions
            {
                Provider = "chat",
                Model = route.Model,
                Reasoning = route.Type is "OpenAI" or "AzureOpenAI" && route.Model.StartsWith("gpt-6", StringComparison.OrdinalIgnoreCase)
                    ? "low" : null,
            };
            foreach (var task in new[] { ModelTasks.Chat, ModelTasks.Analysis, ModelTasks.Title })
            {
                options.Tasks[task] = new()
                {
                    Model = "selected",
                    MaxOutputTokens = task == ModelTasks.Title ? 128 : Math.Clamp(settings.MaxTokens, 64, 65536),
                    Temperature = (float)Math.Clamp(settings.Temperature, 0, 2),
                    TimeoutSeconds = 120,
                };
            }

            if (route.EmbeddingModel is { Length: > 0 } model)
            {
                // OpenRouter exposes an OpenAI-shaped embeddings endpoint at the SAME base URL.
                // The chat-completions adapter only handles chat, so the vector route is explicit.
                var provider = "chat";
                if (settings.UseOpenRouter)
                {
                    provider = "vectors";
                    options.Providers[provider] = new()
                    {
                        Type = "OpenAI", Endpoint = route.Endpoint, ApiKey = settings.ApiKey,
                    };
                }
                options.Embeddings[ModelTasks.Embedding] = new() { Model = model, Provider = provider };
            }
        }).AddOpenAI().AddGoogle().AddAnthropic();

        foreach (var sink in sinks) services.AddSingleton(sink);
        if (status is not null)
            services.ConfigureHttpClientDefaults(b => b.AddHttpMessageHandler(() => new NetworkCounter(status)));
        if (!string.IsNullOrWhiteSpace(organization) && route.Type == "OpenAI")
            services.ConfigureHttpClientDefaults(b => b.ConfigureHttpClient(c =>
                c.DefaultRequestHeaders.Add("OpenAI-Organization", organization)));
        return services.BuildServiceProvider();
    }
}

public sealed class NetworkCounter(IStatusService status) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        status.IncrementNetworkCalls();
        return base.SendAsync(request, cancellationToken);
    }
}
