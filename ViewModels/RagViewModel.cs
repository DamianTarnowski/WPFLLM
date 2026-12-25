using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using WPFLLM.Models;
using WPFLLM.Services;

namespace WPFLLM.ViewModels;

public partial class RagViewModel : ObservableObject
{
    private readonly IRagService _ragService;
    private readonly ISettingsService _settingsService;
    private CancellationTokenSource? _embeddingCts;

    [ObservableProperty]
    private ObservableCollection<RagDocument> _documents = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanDelete))]
    private RagDocument? _selectedDocument;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanIndex), nameof(CanDelete))]
    private bool _isProcessing;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanIndex))]
    private bool _hasDocuments;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanIndex), nameof(HasIndexTarget))]
    private string _indexTarget = "";

    [ObservableProperty] private bool _isRemoteIndex;
    [ObservableProperty] private bool _isIndexing;

    public bool CanIndex => HasDocuments && HasIndexTarget && !IsProcessing;
    public bool HasIndexTarget => IndexTarget.Length > 0;
    public bool CanDelete => SelectedDocument is not null && !IsProcessing;

    [ObservableProperty]
    private bool _useRag;

    [ObservableProperty]
    private int _ragTopK = 3;

    [ObservableProperty]
    private double _ragMinSimilarity = 0.5;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsHybridMode))]
    private RetrievalMode _ragRetrievalMode = RetrievalMode.Hybrid;

    [ObservableProperty]
    private double _rrfK = 60.0;

    [ObservableProperty]
    private double _hybridBalance = 0.5;

    public bool IsHybridMode => RagRetrievalMode == RetrievalMode.Hybrid;

    public IReadOnlyList<RetrievalMode> RetrievalModes { get; } = Enum.GetValues<RetrievalMode>();

    public RagViewModel(IRagService ragService, ISettingsService settingsService)
    {
        _ragService = ragService;
        _settingsService = settingsService;
        _settingsService.SettingsChanged += OnSettingsChanged;
        _ = InitializeAsync();
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            _embeddingCts?.Cancel();
            ApplySettings(settings);
        });
    }

    private async Task InitializeAsync()
    {
        ApplySettings(await _settingsService.GetSettingsAsync());
        await LoadDocumentsAsync();
    }

    private bool _loading;

    private void ApplySettings(AppSettings settings)
    {
        _loading = true;
        try
        {
            UseRag = settings.UseRag;
            RagTopK = settings.RagTopK;
            RagMinSimilarity = settings.RagMinSimilarity;
            RagRetrievalMode = settings.RagRetrievalMode;
            RrfK = settings.RrfK;
            HybridBalance = settings.HybridBalance;
            IsRemoteIndex = false;
            IndexTarget = "";
            if (settings.UseLocalEmbeddings)
            {
                if (!string.IsNullOrEmpty(settings.LocalEmbeddingModel) &&
                    EmbeddingModels.Available.TryGetValue(settings.LocalEmbeddingModel, out var model))
                    IndexTarget = model.DisplayName;
            }
            else if (!settings.UseLocalLlm && !string.IsNullOrWhiteSpace(settings.ApiKey) &&
                     ModelRouting.Select(settings) is ProviderRoute { EmbeddingModel: { } vector } route)
            {
                IndexTarget = $"{new Uri(route.Endpoint).Host} · {vector}";
                IsRemoteIndex = true;
            }
        }
        finally { _loading = false; }
    }

    async partial void OnUseRagChanged(bool value)
    {
        await SaveRagSettingsAsync();
    }

    async partial void OnRagTopKChanged(int value)
    {
        await SaveRagSettingsAsync();
    }

    async partial void OnRagMinSimilarityChanged(double value)
    {
        await SaveRagSettingsAsync();
    }

    async partial void OnRagRetrievalModeChanged(RetrievalMode value)
    {
        await SaveRagSettingsAsync();
    }

    async partial void OnRrfKChanged(double value)
    {
        await SaveRagSettingsAsync();
    }

    async partial void OnHybridBalanceChanged(double value)
    {
        await SaveRagSettingsAsync();
    }

    private async Task SaveRagSettingsAsync()
    {
        if (_loading) return;
        var current = await _settingsService.GetSettingsAsync();
        try
        {
            await _settingsService.SaveSettingsAsync(current with
            {
                UseRag = UseRag, RagTopK = RagTopK, RagMinSimilarity = RagMinSimilarity,
                RagRetrievalMode = RagRetrievalMode, RrfK = RrfK, HybridBalance = HybridBalance,
            });
        }
        catch (Exception)
        {
            ApplySettings(current);
            StatusMessage = GetLocalizedString("Chat_SaveFailed");
        }
    }

    internal Task RefreshLibraryAsync() => LoadDocumentsAsync();

    private async Task LoadDocumentsAsync()
    {
        var docs = await _ragService.GetDocumentsAsync();
        Documents = new ObservableCollection<RagDocument>(docs);
        UpdateDocumentStatus();
    }

    private void UpdateDocumentStatus()
    {
        HasDocuments = Documents.Count > 0;
    }

    [RelayCommand]
    private async Task AddDocumentAsync()
    {
        if (IsProcessing) return;
        var dialog = new OpenFileDialog
        {
            Filter = $"{GetLocalizedString("KB_Documents")}|*.txt;*.md;*.markdown;*.pdf;*.docx;*.json;*.csv;*.xml;*.html;*.htm",
            Multiselect = true,
            Title = GetLocalizedString("Btn_AddDocuments")
        };

        if (dialog.ShowDialog() != true) return;
        IsProcessing = true;
        try
        {
            foreach (var file in dialog.FileNames)
                Documents.Add(await Task.Run(() => _ragService.AddDocumentAsync(file)));
            StatusMessage = GetLocalizedString("Sources_Imported");
        }
        catch (Exception) { StatusMessage = GetLocalizedString("Sources_ImportError"); }
        finally
        {
            UpdateDocumentStatus();
            IsProcessing = false;
        }
    }

    [RelayCommand]
    private async Task DeleteDocumentAsync()
    {
        if (SelectedDocument is not { } target || IsProcessing) return;
        try
        {
            await _ragService.DeleteDocumentAsync(target.Id);
            Documents.Remove(target);
            SelectedDocument = null;
            StatusMessage = GetLocalizedString("Status_Ready");
            UpdateDocumentStatus();
        }
        catch (Exception) { StatusMessage = GetLocalizedString("Common_Error"); }
    }

    [RelayCommand]
    private async Task GenerateEmbeddingsAsync()
    {
        if (!CanIndex) return;
        IsProcessing = IsIndexing = true;
        _embeddingCts = new CancellationTokenSource();

        var source = _embeddingCts;
        var progress = new Progress<string>(msg => { if (_embeddingCts == source) StatusMessage = msg; });

        try
        {
            await _ragService.GenerateEmbeddingsAsync(progress, source.Token);
            StatusMessage = GetLocalizedString("KB_Indexed");
        }
        catch (OperationCanceledException)
        {
            StatusMessage = GetLocalizedString("Status_Ready");
        }
        catch (Exception)
        {
            StatusMessage = GetLocalizedString("Chat_RequestFailed");
        }
        finally
        {
            IsProcessing = IsIndexing = false;
            _embeddingCts?.Dispose();
            _embeddingCts = null;
        }
    }

    [RelayCommand]
    private void CancelEmbeddings()
    {
        _embeddingCts?.Cancel();
    }

    private static string GetLocalizedString(string key)
    {
        return Application.Current.Resources[key] as string ?? key;
    }
}
