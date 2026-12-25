using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using WPFLLM.Services;

namespace WPFLLM.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly IStatusService _statusService;

    [ObservableProperty]
    private object? _currentView;

    [ObservableProperty]
    private int _selectedTabIndex;

    [ObservableProperty]
    private bool _isOfflineMode = true;


    [ObservableProperty]
    private int _networkCallCount;

    [ObservableProperty]
    private string _statusText = "Ready";

    public SourcesViewModel SourcesViewModel { get; }
    public ChatViewModel ChatViewModel { get; }
    public SettingsViewModel SettingsViewModel { get; }
    public RagViewModel RagViewModel { get; }
    public EmbeddingsViewModel EmbeddingsViewModel { get; }
    public DocumentAnalysisViewModel DocumentAnalysisViewModel { get; }

    public MainViewModel()
    {
        _statusService = App.Services.GetRequiredService<IStatusService>();
        SourcesViewModel = App.Services.GetRequiredService<SourcesViewModel>();
        
        ChatViewModel = App.Services.GetRequiredService<ChatViewModel>();
        SettingsViewModel = App.Services.GetRequiredService<SettingsViewModel>();
        RagViewModel = App.Services.GetRequiredService<RagViewModel>();
        EmbeddingsViewModel = App.Services.GetRequiredService<EmbeddingsViewModel>();
        DocumentAnalysisViewModel = App.Services.GetRequiredService<DocumentAnalysisViewModel>();
        CurrentView = SourcesViewModel;
        SourcesViewModel.Compose += text =>
        {
            ChatViewModel.InputText = string.IsNullOrWhiteSpace(ChatViewModel.InputText)
                ? text : ChatViewModel.InputText + "\n\n" + text;
            SelectedTabIndex = 1;
        };
        SourcesViewModel.LibraryChanged += () => _ = RagViewModel.RefreshLibraryAsync();
        SourcesViewModel.OpenSettings += () => SelectedTabIndex = 5;

        RefreshStatus();
        _statusService.StatusChanged += (_, _) => App.Current.Dispatcher.InvokeAsync(RefreshStatus);
    }

    private void RefreshStatus()
    {
        IsOfflineMode = _statusService.IsOfflineMode;
        NetworkCallCount = _statusService.NetworkCallCount;
        StatusText = _statusService.CurrentStatus;
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value == 0) _ = SourcesViewModel.RefreshAsync();
        else SourcesViewModel.LeaveMemory();
        CurrentView = value switch
        {
            0 => SourcesViewModel,
            1 => ChatViewModel,
            2 => RagViewModel,
            3 => DocumentAnalysisViewModel,
            4 => EmbeddingsViewModel,
            5 => SettingsViewModel,
            _ => null
        };
    }
}
