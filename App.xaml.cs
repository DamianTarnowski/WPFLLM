using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;
using WPFLLM.Services;
using WPFLLM.Models;
using System.Net.Http;
using WPFLLM.ViewModels;

namespace WPFLLM;

[SupportedOSPlatform("windows")]
public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var verify = e.Args.Contains("--check-demo", StringComparer.OrdinalIgnoreCase);
        try
        {
            await StartProfileAsync(verify || e.Args.Contains("--demo", StringComparer.OrdinalIgnoreCase));
            MainWindow = new Views.MainWindow();
            if (verify)
            {
                Shutdown(await CheckDemoAsync(MainWindow) ? 0 : 1);
                return;
            }
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex.GetType().Name);
            if (!verify)
                MessageBox.Show("WPFLLM could not open this profile. Check access to the local application data folder. " +
                    "Use --demo to open a separate temporary profile.", "WPFLLM", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    // Check an extracted release with its own desktop runtime and SQLite library.
    // No API calls, normal profile, clipboard, dialog or test-only dependency.
    private static async Task<bool> CheckDemoAsync(Window window)
    {
        if (!ProfilePaths.IsDemo || window.DataContext is not MainViewModel vm) return false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = window.Top = -16000;
        window.ShowActivated = window.ShowInTaskbar = false;
        window.Opacity = 0;
        window.Show();
        var source = vm.SourcesViewModel;
        await source.Ready.WaitAsync(TimeSpan.FromSeconds(20));
        if (!source.IsSample || source.Hits.Count != 3 || source.Selected is null) return false;
        await source.UseInChatCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
        return vm.SelectedTabIndex == 1 && vm.ChatViewModel.InputText.Contains("east gate", StringComparison.Ordinal) &&
            Services.GetRequiredService<IStatusService>().NetworkCallCount == 0 &&
            await Services.GetRequiredService<IDatabaseService>().CountChunksAsync() == 0;
    }

    internal static async Task StartProfileAsync(bool demo)
    {
        if (demo) ProfilePaths.StartDemo();
        var services = new ServiceCollection();
        ConfigureServices(services);
        Services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await Services.GetRequiredService<IDatabaseService>().InitializeAsync();
        var settings = await Services.GetRequiredService<ISettingsService>().GetSettingsAsync();
        Services.GetRequiredService<ILocalizationService>().SetLanguage(settings.Language);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { (Services as IDisposable)?.Dispose(); }
        finally
        {
            ProfilePaths.FinishDemo();
            base.OnExit(e);
        }
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IDatabaseService, DatabaseService>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<ILocalizationService, LocalizationService>();
        services.AddSingleton<IStatusService, StatusService>();
        services.AddSingleton<ILlmService, LlmService>();
        services.AddSingleton<IRagService, RagService>();
        services.AddSingleton<IIngestionService, IngestionService>();
        services.AddSingleton<IDocumentAnalysisService, DocumentAnalysisService>();
        services.AddSingleton<IChatService, ChatService>();
        services.AddSingleton<IOpenRouterService, OpenRouterService>();
        services.AddSingleton<IModelDownloadService, ModelDownloadService>();
        services.AddSingleton<ILocalEmbeddingService, LocalEmbeddingService>();
        services.AddSingleton<ILocalLlmService, LocalLlmService>();
        services.AddSingleton<ILoggingService, LoggingService>();
        services.AddSingleton<IRateLimiter, RateLimiter>();
        services.AddSingleton<IExportService, ExportService>();

        services.AddSingleton<SampleLibrary>();
        services.AddSingleton<SourceLookup>();
        services.AddTransient<SourcesViewModel>();
        services.AddTransient<NetworkCounter>();
        services.ConfigureHttpClientDefaults(client => client.AddHttpMessageHandler<NetworkCounter>());
        services.AddHttpClient(SourceLookup.ClientName, http =>
        {
            http.Timeout = TimeSpan.FromSeconds(15);
            http.MaxResponseContentBufferSize = 2 * 1024 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient();

        services.AddTransient<MainViewModel>();
        services.AddTransient<ChatViewModel>();
        services.AddTransient<DocumentAnalysisViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<RagViewModel>();
        services.AddTransient<EmbeddingsViewModel>();
    }
}
