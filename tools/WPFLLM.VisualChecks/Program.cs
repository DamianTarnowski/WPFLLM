using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using WPFLLM.Models;
using WPFLLM.Services;
using WPFLLM.ViewModels;
using WPFLLM.Views;

namespace WPFLLM.VisualChecks;

internal sealed class Preview : Application
{
    private readonly string _output;
    private readonly StringWriter _bindings = new();

    private Preview(string output)
    {
        _output = output;
        Directory.CreateDirectory(output);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length != 1) return 64;
        var app = new Preview(Path.GetFullPath(args[0]));
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        return app.Run();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        var success = false;
        try
        {
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
            PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(_bindings));
            Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/WPFLLM;component/Themes/Theme.xaml"),
            });
            Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/WPFLLM;component/Resources/Strings.en-US.xaml"),
            });
            await App.StartProfileAsync(demo: true);
            if (!ProfilePaths.IsDemo) throw new InvalidOperationException("Temporary profile required.");
            var window = new MainWindow
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                Left = -16000, Top = -16000, Width = 1280, Height = 820,
                Opacity = 0,
            };
            MainWindow = window;
            window.Show();
            var vm = (MainViewModel)window.DataContext;
            var explorer = vm.SourcesViewModel;
            await explorer.Ready;
            await CheckReady(explorer);
            await Capture(window, "sources");
            explorer.Location = 2;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (!explorer.NeedsSetup || explorer.Query != "" || explorer.Hits.Count > 0 || explorer.Verified)
                throw new InvalidOperationException("The private search carried over or the setup prompt was missing.");
            await Capture(window, "memory");
            explorer.Query = "private query";
            explorer.ConfigureCommand.Execute(null);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (vm.SelectedTabIndex != 5 || explorer.Query != "" || window.Preferences.PreferencesScroll.VerticalOffset <= 0 ||
                window.Preferences.MemoryHeading.TranslatePoint(new Point(), window.Preferences).Y < 0)
                throw new InvalidOperationException("Memory setup did not navigate to the project settings.");
            await Capture(window, "connection");
            vm.SelectedTabIndex = 0;
            explorer.Location = 1;
            await CheckReady(explorer);
            await explorer.VerifyCommand.ExecuteAsync(null);
            if (!explorer.Verified) throw new InvalidOperationException("Reverification failed.");

            window.Width = 1000;
            window.Height = 650;
            await Capture(window, "compact");
            window.Width = 1280;
            window.Height = 820;
            var languages = App.Services.GetRequiredService<ILocalizationService>();
            foreach (var language in languages.AvailableLanguages)
            {
                languages.SetLanguage(language.Code);
                var translated = Resources.MergedDictionaries[^1];
                if (languages.CurrentLanguage != language.Code || languages.GetString("Nav_Sources") == "Nav_Sources" ||
                    Resources.MergedDictionaries[1].Keys.Cast<object>().Any(key => !translated.Contains(key)))
                    throw new InvalidOperationException("Missing language dictionary " + language.Code);
                if (language.Code is "de-DE" or "zh-CN")
                {
                    await explorer.RefreshAsync();
                    await CheckReady(explorer);
                    window.Width = 1000;
                    window.Height = 650;
                    await Capture(window, "compact-" + language.Code);
                }
            }
            window.Width = 1280;
            window.Height = 820;
            languages.SetLanguage("pl-PL");
            await explorer.RefreshAsync();
            await CheckReady(explorer);
            await Capture(window, "sources-pl");
            languages.SetLanguage("en-US");
            await explorer.RefreshAsync();
            await CheckReady(explorer);
            await explorer.UseInChatCommand.ExecuteAsync(null);
            if (vm.SelectedTabIndex != 1 || !vm.ChatViewModel.InputText.Contains("east gate"))
                throw new InvalidOperationException("The selected quote did not reach the composer.");
            await Capture(window, "chat");
            foreach (var (i, label) in new[] { (2, "library"), (3, "analysis"), (4, "models"), (5, "settings"), (6, "help") })
            {
                vm.SelectedTabIndex = i;
                await Capture(window, label);
            }

            var database = App.Services.GetRequiredService<IDatabaseService>();
            if ((await database.GetConversationsAsync()).Count > 0 || (await database.GetDocumentsAsync()).Count > 0)
                throw new InvalidOperationException("The sample changed the library.");
            var notice = await database.ImportDocumentAsync("guide.txt", "Night entrance", ["Night entrance"]);
            await vm.RagViewModel.RefreshLibraryAsync();
            vm.SelectedTabIndex = 2;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (window.Library.GenerateVectors.IsEnabled || !window.Library.GenerateVectors.IsVisible)
                throw new InvalidOperationException("The vector action should explain the missing provider.");
            var settings = App.Services.GetRequiredService<ISettingsService>();
            var previous = await settings.GetSettingsAsync();
            await settings.SaveSettingsAsync(previous with { UseLocalEmbeddings = true, UseRag = true });
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (!window.Library.GenerateVectors.IsEnabled || vm.RagViewModel.IsRemoteIndex ||
                !vm.ChatViewModel.UseRag || !vm.RagViewModel.IsHybridMode)
                throw new InvalidOperationException("Local indexing or the linked RAG controls are unavailable.");
            window.Width = 1000;
            window.Height = 650;
            await Capture(window, "library-ready");
            window.Width = 1280;
            window.Height = 820;
            await settings.SaveSettingsAsync(previous);
            vm.SelectedTabIndex = 0;
            explorer.Location = 0;
            explorer.Query = "entrance";
            await explorer.SearchCommand.ExecuteAsync(null);
            await CheckReady(explorer);
            await database.DeleteDocumentAsync(notice.Id);
            await explorer.VerifyCommand.ExecuteAsync(null);
            if (explorer.Verified || explorer.Selection.Length != 0)
                throw new InvalidOperationException("Deleted source still marked verified.");

            // This local marker is not a provider credential and is never sent anywhere.
            const string marker = "visual-check-only";
            await database.SaveSettingsAsync(new AppSettings { ApiKey = marker, MemoryKey = marker });
            var loaded = await database.GetSettingsAsync();
            if (loaded.ApiKey != marker || loaded.MemoryKey != marker)
                throw new InvalidOperationException("Windows profile credentials did not round-trip.");
            if (App.Services.GetRequiredService<IStatusService>().NetworkCallCount != 0)
                throw new InvalidOperationException("Unexpected network access in offline flow.");
            Console.WriteLine("7 views, 11 resource dictionaries, 2 sizes, memory setup, no query carryover, quote handoff, deletion, Windows key storage, no network requests.");
            if (Environment.GetEnvironmentVariable("WPFLLM_TEST_MEMORY") == "1")
                await CheckServerAsync(window, vm);
            PresentationTraceSources.DataBindingSource.Flush();
            if (_bindings.ToString().Length > 0)
            {
                await File.WriteAllTextAsync(Path.Combine(_output, "bindings.log"), _bindings.ToString());
                throw new InvalidOperationException("WPF binding errors were captured.");
            }
            success = true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
        }
        finally
        {
            (App.Services as IDisposable)?.Dispose();
            ProfilePaths.FinishDemo();
            Shutdown(success ? 0 : 1);
        }
    }

    private async Task CheckServerAsync(MainWindow window, MainViewModel vm)
    {
        var url = Environment.GetEnvironmentVariable("WPFLLM_TEST_MEMORY_URL");
        var key = Environment.GetEnvironmentVariable("WPFLLM_TEST_MEMORY_KEY");
        if (!ProfilePaths.IsDemo || !Uri.TryCreate(url, UriKind.Absolute, out var address) ||
            !address.IsLoopback || string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Use only a loopback test fixture and a temporary profile.");

        var source = vm.SourcesViewModel;
        var status = App.Services.GetRequiredService<IStatusService>();
        source.Location = 2;
        source.ConfigureCommand.Execute(null);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var preferences = vm.SettingsViewModel;
        preferences.UseMemoryServer = true;
        preferences.MemoryEndpoint = address.AbsoluteUri;
        preferences.MemoryKey = key;
        await preferences.SaveSettingsCommand.ExecuteAsync(null);
        vm.SelectedTabIndex = 0;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        if (source.NeedsSetup || status.NetworkCallCount != 0 || !string.IsNullOrEmpty(source.Query))
            throw new InvalidOperationException("Saving a project should be local and start with an empty query.");

        source.Query = "observatory";
        source.Budget = 512;
        await source.SearchCommand.ExecuteAsync(null);
        await CheckReady(source);
        if (source.Selected?.Source is not ServerSource || !source.Selection.Contains("19:45") || status.NetworkCallCount != 3)
            throw new InvalidOperationException("Expected one recall, one verification and one note read.");
        await Capture(window, "memory-connected");
        vm.ChatViewModel.InputText = "";
        await source.UseInChatCommand.ExecuteAsync(null);
        var draft = vm.ChatViewModel.InputText;
        if (vm.SelectedTabIndex != 1 || !draft.Contains("19:45") || !draft.Contains("LLM Memory") ||
            draft.Contains(key) || draft.Contains(address.Host) || status.NetworkCallCount != 5 ||
            source.Hits.Count != 0 || !string.IsNullOrEmpty(source.Query))
            throw new InvalidOperationException("A verified draft must contain only the quote and its citation.");
        Console.WriteLine("LLM Memory in WPF. Five read requests, verified source in the composer, no provider call.");
    }

    private static async Task CheckReady(SourcesViewModel vm)
    {
        for (var i = 0; i < 80 && !vm.Verified; i++) await Task.Delay(25);
        if (!vm.Verified || vm.Selected is null)
            throw new InvalidOperationException("Quote was not ready. " + vm.Notice + " " + vm.EmptyHint);
    }

    private async Task Capture(Window window, string name)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        var view = (FrameworkElement)window.Content;
        int width = (int)Math.Round(view.ActualWidth), height = (int)Math.Round(view.ActualHeight);
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        image.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(Path.Combine(_output, name + ".png"));
        encoder.Save(output);
        Console.WriteLine($"{name} {width}x{height}");
    }
}
