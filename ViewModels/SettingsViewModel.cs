using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WPFLLM.Models;
using WPFLLM.Services;

namespace WPFLLM.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IOpenRouterService _openRouterService;
    private readonly IDatabaseService _databaseService;
    private readonly ILocalLlmService _localLlmService;
    private readonly ILocalizationService _localizationService;
    private List<OpenRouterModel> _allModels = [];
    private bool _loading = true;
    private List<SavedModel> _savedModels = [];

    [ObservableProperty]
    private string _apiKey = string.Empty;

    [ObservableProperty] private bool _generateTitles;
    [ObservableProperty] private bool _applyTitlesAutomatically;
    [ObservableProperty] private bool _useMemoryServer;
    [ObservableProperty] private string _memoryEndpoint = "";
    [ObservableProperty] private string _memoryKey = "";
    [ObservableProperty] private string _embeddingModel = "text-embedding-3-small";
    [ObservableProperty] private int _evidenceBudget = 4096;

    partial void OnMemoryEndpointChanged(string value)
    {
        if (!_loading) MemoryKey = "";
    }

    [ObservableProperty]
    private string _apiEndpoint = "https://openrouter.ai/api/v1";

    [ObservableProperty]
    private string _model = "openai/gpt-6-luna";

    [ObservableProperty]
    private double _temperature = 0.7;

    [ObservableProperty]
    private int _maxTokens = 4096;

    [ObservableProperty]
    private string _systemPrompt = "You are a helpful assistant.";

    [ObservableProperty]
    private bool _useRag;

    [ObservableProperty]
    private int _ragTopK = 3;

    [ObservableProperty]
    private double _ragMinSimilarity = 0.5;

    [ObservableProperty]
    private bool _useLocalLlm;

    [ObservableProperty]
    private string _localLlmModel = "phi-3-mini-4k-instruct";

    [ObservableProperty]
    private bool _isLocalLlmModelDownloaded;

    [ObservableProperty]
    private bool _isDownloadingModel;

    [ObservableProperty]
    private string _downloadProgress = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private ObservableCollection<OpenRouterModel> _filteredModels = [];

    [ObservableProperty]
    private OpenRouterModel? _selectedModel;

    [ObservableProperty]
    private string _modelSearchText = string.Empty;

    [ObservableProperty]
    private bool _isLoadingModels;

    [ObservableProperty]
    private ObservableCollection<string> _providers = [];

    [ObservableProperty]
    private string? _selectedProvider;

    [ObservableProperty]
    private bool _useOpenRouter = true;

    [ObservableProperty]
    private string _nativeProvider = "OpenAI";

    [ObservableProperty]
    private bool _showModelDetails;

    [ObservableProperty]
    private string _modelDetailsText = string.Empty;

    [ObservableProperty]
    private string _providerDescription = string.Empty;

    [ObservableProperty]
    private string _providerKeyUrl = string.Empty;

    [ObservableProperty]
    private ObservableCollection<SavedModel> _favoriteModels = [];

    [ObservableProperty]
    private bool _isCurrentModelFavorite;

    [ObservableProperty]
    private string _selectedLanguage = "en-US";

    [ObservableProperty]
    private ObservableCollection<LanguageInfo> _availableLanguages = [];


    public ObservableCollection<string> NativeProviderNames { get; } = new(ApiProviders.GetProviderNames());

    public SettingsViewModel(ISettingsService settingsService, IOpenRouterService openRouterService, IDatabaseService databaseService, ILocalLlmService localLlmService, ILocalizationService localizationService)
    {
        _settingsService = settingsService;
        _openRouterService = openRouterService;
        _databaseService = databaseService;
        _localLlmService = localLlmService;
        _localizationService = localizationService;
        
        AvailableLanguages = new ObservableCollection<LanguageInfo>(_localizationService.AvailableLanguages);
        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try { await LoadSettingsAsync(); } finally { _loading = false; }
        await LoadSavedModelsAsync();
        // The catalogue is fetched only by the explicit Refresh command.
        UpdateProviderInfo();
        await CheckLocalLlmModelAsync();
    }

    private async Task LoadSavedModelsAsync()
    {
        _savedModels = await _databaseService.GetSavedModelsAsync();
        FavoriteModels = new ObservableCollection<SavedModel>(_savedModels.Where(m => m.IsFavorite));
    }

    private async Task LoadSettingsAsync()
    {
        var settings = await _settingsService.GetSettingsAsync();
        UseOpenRouter = settings.UseOpenRouter;
        NativeProvider = settings.NativeProvider;
        ApiEndpoint = settings.ApiEndpoint;
        ApiKey = settings.ApiKey;
        GenerateTitles = settings.GenerateTitles;
        ApplyTitlesAutomatically = settings.TitleMode == AiAutomationMode.AutoExecute;
        UseMemoryServer = settings.UseMemoryServer;
        MemoryEndpoint = settings.MemoryEndpoint;
        MemoryKey = settings.MemoryKey;
        EmbeddingModel = settings.EmbeddingModel;
        EvidenceBudget = settings.EvidenceBudget;
        Model = settings.Model;
        Temperature = settings.Temperature;
        MaxTokens = settings.MaxTokens;
        SystemPrompt = settings.SystemPrompt;
        UseRag = settings.UseRag;
        RagTopK = settings.RagTopK;
        RagMinSimilarity = settings.RagMinSimilarity;
        UseLocalLlm = settings.UseLocalLlm;
        LocalLlmModel = settings.LocalLlmModel;
        SelectedLanguage = settings.Language;
    }

    partial void OnSelectedLanguageChanged(string value)
    {
        _localizationService.SetLanguage(value);
    }

    [RelayCommand]
    private async Task LoadModelsAsync()
    {
        IsLoadingModels = true;
        StatusMessage = "Loading models from OpenRouter...";

        try
        {
            _allModels = await _openRouterService.GetModelsAsync();
            
            var providerList = _allModels
                .Select(m => m.Provider)
                .Distinct()
                .OrderBy(p => p)
                .ToList();
            
            Providers = new ObservableCollection<string>(["All Providers", .. providerList]);
            SelectedProvider = "All Providers";
            
            FilterModels();
            
            var currentModel = _allModels.FirstOrDefault(m => m.Id == Model);
            if (currentModel != null)
            {
                SelectedModel = currentModel;
            }

            StatusMessage = $"Loaded {_allModels.Count} models from {providerList.Count} providers";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load models: {ex.Message}";
        }
        finally
        {
            IsLoadingModels = false;
            await Task.Delay(3000);
            if (StatusMessage.StartsWith("Loaded") || StatusMessage.StartsWith("Failed"))
                StatusMessage = string.Empty;
        }
    }

    partial void OnModelSearchTextChanged(string value)
    {
        FilterModels();
    }

    partial void OnSelectedProviderChanged(string? value)
    {
        FilterModels();
    }

    partial void OnApiEndpointChanged(string value)
    {
        if (!_loading) ApiKey = string.Empty;
    }

    partial void OnUseOpenRouterChanged(bool value)
    {
        if (_loading) return;
        if (value)
        {
            ApiEndpoint = ApiProviders.OpenRouterEndpoint;
        }
        else
        {
            ApiEndpoint = ApiProviders.GetEndpoint(NativeProvider);
        }
        UpdateProviderInfo();
        UpdateModelIdForCurrentMode();
    }

    partial void OnNativeProviderChanged(string value)
    {
        if (_loading) return;
        if (!UseOpenRouter)
        {
            ApiEndpoint = ApiProviders.GetEndpoint(value);
        }
        UpdateProviderInfo();
        UpdateModelIdForCurrentMode();
    }

    private void UpdateProviderInfo()
    {
        if (UseOpenRouter)
        {
            ProviderDescription = _localizationService.GetString("Settings_OpenRouterDesc");
            ProviderKeyUrl = "https://openrouter.ai/keys";
        }
        else if (ApiProviders.NativeProviders.TryGetValue(NativeProvider, out var info))
        {
            ProviderDescription = info.Description;
            ProviderKeyUrl = info.KeyUrl;
        }
    }

    private void UpdateModelIdForCurrentMode()
    {
        if (SelectedModel != null)
        {
            Model = UseOpenRouter ? SelectedModel.Id : SelectedModel.DirectApiId;
        }
        else if (!UseOpenRouter && NativeProvider == "OpenAI" && Model.StartsWith("openai/", StringComparison.Ordinal))
            Model = Model["openai/".Length..];
        else if (UseOpenRouter && !Model.Contains('/'))
            Model = "openai/gpt-6-luna";
        else if (!UseOpenRouter)
            Model = "";
    }

    partial void OnSelectedModelChanged(OpenRouterModel? value)
    {
        if (value != null)
        {
            Model = UseOpenRouter ? value.Id : value.DirectApiId;
            UpdateModelDetails(value);
            UpdateFavoriteStatus();
        }
    }

    private void UpdateModelDetails(OpenRouterModel model)
    {
        var details = $"""
            === {model.Name} ===
            
            Provider: {model.Provider}
            OpenRouter ID: {model.Id}
            Direct API ID: {model.DirectApiId}
            
            Context Length: {model.ContextLength:N0} tokens
            Pricing (OpenRouter): {model.PricingInfo}
            
            Description:
            {model.Description ?? "No description available."}
            """;
        
        ModelDetailsText = details;
    }

    [RelayCommand]
    private void ToggleModelDetails()
    {
        ShowModelDetails = !ShowModelDetails;
    }

    [RelayCommand]
    private void UseSelectedModel()
    {
        if (SelectedModel != null)
        {
            Model = UseOpenRouter ? SelectedModel.Id : SelectedModel.DirectApiId;
            StatusMessage = $"Selected: {SelectedModel.Name}";
        }
    }

    [RelayCommand]
    private void OpenKeyUrl()
    {
        if (!string.IsNullOrEmpty(ProviderKeyUrl))
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = ProviderKeyUrl,
                UseShellExecute = true
            });
        }
    }

    [RelayCommand]
    private async Task ToggleFavoriteModelAsync()
    {
        if (SelectedModel == null) return;

        var existing = _savedModels.FirstOrDefault(m => m.ModelId == SelectedModel.Id);
        if (existing != null)
        {
            await _databaseService.ToggleFavoriteModelAsync(SelectedModel.Id);
            existing.IsFavorite = !existing.IsFavorite;
        }
        else
        {
            var savedModel = new SavedModel
            {
                ModelId = SelectedModel.Id,
                DisplayName = SelectedModel.Name,
                Provider = SelectedModel.Provider,
                Description = SelectedModel.Description,
                ContextLength = SelectedModel.ContextLength,
                PricingInfo = SelectedModel.PricingInfo,
                IsFavorite = true,
                CreatedAt = DateTime.UtcNow
            };
            await _databaseService.SaveModelAsync(savedModel);
            _savedModels.Add(savedModel);
        }

        await LoadSavedModelsAsync();
        UpdateFavoriteStatus();
        StatusMessage = existing?.IsFavorite == false ? "Removed from favorites" : "Added to favorites!";
    }

    [RelayCommand]
    private async Task UseFavoriteModelAsync(SavedModel? model)
    {
        if (model == null) return;
        
        Model = UseOpenRouter ? model.ModelId : model.ModelId.Split('/').LastOrDefault() ?? model.ModelId;
        await _databaseService.UpdateModelUsageAsync(model.ModelId);
        StatusMessage = $"Using: {model.DisplayName}";
    }

    private void UpdateFavoriteStatus()
    {
        IsCurrentModelFavorite = SelectedModel != null && 
            _savedModels.Any(m => m.ModelId == SelectedModel.Id && m.IsFavorite);
    }

    private void FilterModels()
    {
        var filtered = _allModels.AsEnumerable();

        if (!string.IsNullOrEmpty(SelectedProvider) && SelectedProvider != "All Providers")
        {
            filtered = filtered.Where(m => m.Provider == SelectedProvider);
        }

        if (!string.IsNullOrWhiteSpace(ModelSearchText))
        {
            var search = ModelSearchText.ToLowerInvariant();
            filtered = filtered.Where(m => 
                m.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                m.Id.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (m.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        FilteredModels = new ObservableCollection<OpenRouterModel>(filtered);
    }

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        var current = await _settingsService.GetSettingsAsync();
        var settings = current with
        {
            ApiKey = ApiKey.Trim(),
            MemoryEndpoint = MemoryEndpoint.Trim(),
            MemoryKey = MemoryKey.Trim(),
            UseMemoryServer = UseMemoryServer,
            EmbeddingModel = EmbeddingModel?.Trim() ?? "",
            EvidenceBudget = Math.Clamp(EvidenceBudget, 256, 32768),
            ApiEndpoint = ApiEndpoint,
            Model = Model,
            UseOpenRouter = UseOpenRouter,
            NativeProvider = NativeProvider,
            Temperature = Temperature,
            MaxTokens = MaxTokens,
            SystemPrompt = SystemPrompt,
            GenerateTitles = GenerateTitles,
            TitleMode = ApplyTitlesAutomatically ? AiAutomationMode.AutoExecute : AiAutomationMode.Suggest,
            UseLocalLlm = UseLocalLlm,
            LocalLlmModel = LocalLlmModel,
            Language = SelectedLanguage
        };

        if (settings.UseMemoryServer && (!ModelRouting.SafeEndpoint(settings.MemoryEndpoint) || string.IsNullOrEmpty(settings.MemoryKey)))
        {
            StatusMessage = "LLM Memory requires a server URL and a project key.";
            return;
        }
        if (!UseLocalLlm && ModelRouting.Select(settings) is InvalidRoute problem)
        {
            StatusMessage = problem.Message;
            return;
        }
        try
        {
            await _settingsService.SaveSettingsAsync(settings);
        }
        catch (Exception)
        {
            StatusMessage = "Could not save this Windows profile. The settings were not changed.";
            return;
        }
        StatusMessage = "Settings saved.";

        await Task.Delay(2000);
        StatusMessage = string.Empty;
    }

    private async Task CheckLocalLlmModelAsync()
    {
        IsLocalLlmModelDownloaded = await _localLlmService.IsModelDownloadedAsync(LocalLlmModel);
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task DownloadLocalLlmModelAsync(CancellationToken cancellationToken)
    {
        if (IsDownloadingModel) return;
        
        IsDownloadingModel = true;
        DownloadProgress = _localizationService.GetString("Emb_Downloading");
        
        try
        {
            var progress = new Progress<(long downloaded, long total, string status)>(p =>
            {
                if (!IsDownloadingModel || cancellationToken.IsCancellationRequested) return;
                if (p.total > 0)
                {
                    var percent = (double)p.downloaded / p.total * 100;
                    var mb = p.downloaded / 1024.0 / 1024.0;
                    var totalMb = p.total / 1024.0 / 1024.0;
                    DownloadProgress = $"{p.status}: {mb:F1}/{totalMb:F1} MB ({percent:F0}%)";
                }
                else
                {
                    DownloadProgress = p.status;
                }
            });

            await _localLlmService.DownloadModelAsync(LocalLlmModel, progress, cancellationToken);
            IsLocalLlmModelDownloaded = true;
            DownloadProgress = _localizationService.GetString("Settings_Ready");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            DownloadProgress = _localizationService.GetString("Download_Paused");
        }
        catch (Exception)
        {
            DownloadProgress = _localizationService.GetString("Download_Failed");
        }
        finally
        {
            IsDownloadingModel = false;
        }
    }
}
