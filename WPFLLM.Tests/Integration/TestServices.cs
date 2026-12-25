using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WPFLLM.Models;
using WPFLLM.Services;
using Ziarno;

namespace WPFLLM.Tests.Integration;

// Network credentials stay out of test databases. Each test has a disposable SQLite file.
[TestClass]
public sealed class ProfileFixture
{
    [AssemblyInitialize]
    public static void Initialize(TestContext _) => ProfilePaths.StartDemo();

    [AssemblyCleanup]
    public static void Cleanup() => ProfilePaths.FinishDemo();
}

internal sealed class TestServices : IDisposable
{
    private readonly ServiceProvider _services;
    public ISettingsService Settings => _services.GetRequiredService<ISettingsService>();
    public ILlmService Models => _services.GetRequiredService<ILlmService>();
    public IModelDownloadService Downloads => _services.GetRequiredService<IModelDownloadService>();
    public ILocalLlmService Local => _services.GetRequiredService<ILocalLlmService>();
    public IRagService Rag => _services.GetRequiredService<IRagService>();
    public SourceLookup Lookup => _services.GetRequiredService<SourceLookup>();
    public IStatusService Status => _services.GetRequiredService<IStatusService>();

    public TestServices(IDatabaseService db, ILlmUsageSink? usage = null, string? organization = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<ILocalEmbeddingService, LocalEmbeddingService>();
        services.AddSingleton<IModelDownloadService, ModelDownloadService>();
        services.AddSingleton<ILocalLlmService, LocalLlmService>();
        services.AddSingleton<IRateLimiter, RateLimiter>();
        services.AddSingleton<ILoggingService, LoggingService>();
        services.AddSingleton<IStatusService, StatusService>();
        services.AddTransient<NetworkCounter>();
        services.ConfigureHttpClientDefaults(client => client.AddHttpMessageHandler<NetworkCounter>());
        services.AddHttpClient(SourceLookup.ClientName).ConfigurePrimaryHttpMessageHandler(
            () => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient();
        services.AddSingleton<ILlmService>(sp => new LlmService(
            sp.GetRequiredService<IHttpClientFactory>(), sp.GetRequiredService<ISettingsService>(),
            sp.GetRequiredService<ILocalEmbeddingService>(), sp.GetRequiredService<IRateLimiter>(),
            sp.GetRequiredService<ILoggingService>(), sp.GetRequiredService<ILocalLlmService>(),
            sp.GetRequiredService<IStatusService>(), usage is null ? [] : [usage], organization));
        services.AddSingleton<IRagService, RagService>();
        services.AddSingleton<SourceLookup>();
        _services = services.BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();
}
