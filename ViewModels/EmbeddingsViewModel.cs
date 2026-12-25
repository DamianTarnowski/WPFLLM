using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WPFLLM.Models;
using WPFLLM.Services;

namespace WPFLLM.ViewModels;

public partial class EmbeddingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IModelDownloadService _downloadService;
    private readonly ILocalEmbeddingService _localEmbeddingService;
    private CancellationTokenSource? _downloadCts;
    private bool _isInitializing = true;

    [ObservableProperty]
    private ObservableCollection<EmbeddingModelViewModel> _availableModels = [];

    [ObservableProperty]
    private EmbeddingModelViewModel? _selectedModel;

    [ObservableProperty]
    private bool _useLocalEmbeddings;

    [ObservableProperty]
    private bool _isDownloading;

    [ObservableProperty]
    private double _downloadProgress;

    [ObservableProperty]
    private string _downloadStatus = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private long _downloadedBytes;

    [ObservableProperty]
    private long _totalBytes;

    [ObservableProperty]
    private string _currentModelStatus = "Nie załadowano";

    public EmbeddingsViewModel(
        ISettingsService settingsService,
        IModelDownloadService downloadService,
        ILocalEmbeddingService localEmbeddingService)
    {
        _settingsService = settingsService;
        _downloadService = downloadService;
        _localEmbeddingService = localEmbeddingService;
        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            System.Diagnostics.Debug.WriteLine("[EmbeddingsVM] InitializeAsync started");
            
            var settings = await _settingsService.GetSettingsAsync();
            UseLocalEmbeddings = settings.UseLocalEmbeddings;

            System.Diagnostics.Debug.WriteLine($"[EmbeddingsVM] Loading {EmbeddingModels.Available.Count} models");
            
            foreach (var (id, info) in EmbeddingModels.Available)
            {
                System.Diagnostics.Debug.WriteLine($"[EmbeddingsVM] Processing model: {id}");
                
                var status = await _downloadService.GetDownloadStatusAsync(id);
                var downloadedSize = await _downloadService.GetDownloadedSizeAsync(id);
                
                var vm = new EmbeddingModelViewModel
                {
                    Id = info.Id,
                    DisplayName = info.DisplayName,
                    Description = info.Description,
                    Dimensions = info.Dimensions,
                    SizeBytes = info.SizeBytes,
                    Languages = string.Join(", ", info.Languages),
                    Status = status,
                    DownloadedBytes = downloadedSize,
                    IsSelected = info.Id == settings.LocalEmbeddingModel,
                    QualityRating = info.QualityRating,
                    RamRequired = info.RamRequired,
                    InferenceSpeed = info.InferenceSpeed,
                    RecommendedFor = info.RecommendedFor
                };
                
                AvailableModels.Add(vm);
                
                if (vm.IsSelected)
                    SelectedModel = vm;
            }

            await UpdateCurrentModelStatusAsync();
            _isInitializing = false;
            System.Diagnostics.Debug.WriteLine("[EmbeddingsVM] InitializeAsync completed");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[EmbeddingsVM] ERROR: {ex}");
            StatusMessage = Text("Could not read the model catalog.", "Nie udało się odczytać katalogu modeli.");
        }
    }

    private bool Polish => Application.Current.TryFindResource("Sources_Title") as string == "Przegląd źródeł";
    private string Text(string en, string pl) => Polish ? pl : en;

    private Task UpdateCurrentModelStatusAsync()
    {
        CurrentModelStatus = !UseLocalEmbeddings ? Text("Provider settings", "Ustawienia dostawcy") :
            SelectedModel is { } selected && selected.Id == _localEmbeddingService.LoadedModel
                ? Text($"Loaded · {selected.Dimensions} dimensions", $"Załadowany · {selected.Dimensions} wymiarów")
                : SelectedModel?.Status == ModelDownloadStatus.Downloaded
                    ? Text("Ready to load", "Gotowy do załadowania")
                    : Text("Download a model first", "Najpierw pobierz model");
        return Task.CompletedTask;
    }

    partial void OnUseLocalEmbeddingsChanged(bool value)
    {
        if (!_isInitializing) _ = SaveSettingsAsync();
    }

    partial void OnSelectedModelChanged(EmbeddingModelViewModel? value)
    {
        if (value is null) return;
        foreach (var m in AvailableModels) m.IsSelected = m.Id == value.Id;
        if (!_isInitializing) _ = SaveSettingsAsync();
    }

    private async Task SaveSettingsAsync()
    {
        try
        {
            var current = await _settingsService.GetSettingsAsync();
            var settings = current with
            {
                UseLocalEmbeddings = UseLocalEmbeddings,
                LocalEmbeddingModel = SelectedModel?.Id ?? current.LocalEmbeddingModel,
            };
            await _settingsService.SaveSettingsAsync(settings);
            await UpdateCurrentModelStatusAsync();
            StatusMessage = Text("Library retained. Generate embeddings to index it for this model.",
                "Dokumenty są zachowane. Wygeneruj embeddingi dla wybranego modelu.");
        }
        catch (Exception)
        {
            StatusMessage = Text("Could not save this model selection.", "Nie udało się zapisać wyboru modelu.");
        }
    }

    [RelayCommand]
    private async Task DownloadModelAsync(EmbeddingModelViewModel? model)
    {
        if (model == null || IsDownloading) return;

        IsDownloading = true;
        DownloadProgress = 0;
        DownloadedBytes = 0;
        TotalBytes = model.SizeBytes;
        DownloadStatus = Resource("Emb_Downloading");
        model.Status = ModelDownloadStatus.Downloading;

        _downloadCts = new CancellationTokenSource();
        var progress = new Progress<ModelDownloadProgress>(p =>
        {
            DownloadProgress = p.ProgressPercent;
            DownloadedBytes = p.BytesDownloaded;
            TotalBytes = p.TotalBytes > 0 ? p.TotalBytes : model.SizeBytes;
            DownloadStatus = p.Status;
            model.DownloadedBytes = p.BytesDownloaded;

            if (p.IsComplete)
            {
                model.Status = ModelDownloadStatus.Downloaded;
                StatusMessage = Resource("Settings_Ready");
            }
            else if (p.Error != null)
            {
                model.Status = ModelDownloadStatus.Error;
                StatusMessage = Resource("Download_Failed");
            }
        });

        try
        {
            await _downloadService.DownloadModelAsync(model.Id, progress, _downloadCts.Token);
            await RefreshModelStatusAsync(model);
        }
        catch (OperationCanceledException)
        {
            await RefreshModelStatusAsync(model);
            StatusMessage = Resource("Download_Paused");
        }
        catch (Exception)
        {
            model.Status = ModelDownloadStatus.Error;
            StatusMessage = Resource("Download_Failed");
        }
        finally
        {
            IsDownloading = false;
            _downloadCts?.Dispose();
            _downloadCts = null;
            await UpdateCurrentModelStatusAsync();
        }
    }

    [RelayCommand]
    private Task CancelDownloadAsync()
    {
        _downloadCts?.Cancel();
        DownloadStatus = Text("Stopping…", "Zatrzymywanie…");
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task DeleteModelAsync(EmbeddingModelViewModel? model)
    {
        if (model == null) return;

        try
        {
            await _localEmbeddingService.UnloadAsync(model.Id);
            await _downloadService.DeleteModelAsync(model.Id);
            model.Status = ModelDownloadStatus.NotDownloaded;
            model.DownloadedBytes = 0;
            StatusMessage = Text("Model removed.", "Model usunięty.");
            await UpdateCurrentModelStatusAsync();
        }
        catch (Exception)
        {
            StatusMessage = Text("Could not remove the model.", "Nie udało się usunąć modelu.");
        }
    }

    [RelayCommand]
    private async Task LoadModelAsync()
    {
        if (SelectedModel == null || SelectedModel.Status != ModelDownloadStatus.Downloaded)
        {
            StatusMessage = Text("Download the selected model first.", "Najpierw pobierz wybrany model.");
            return;
        }

        StatusMessage = Text("Loading the model…", "Ładowanie modelu…");
        try
        {
            await _localEmbeddingService.InitializeAsync(SelectedModel.Id);
            StatusMessage = Text("Model loaded.", "Model załadowany.");
            await UpdateCurrentModelStatusAsync();
        }
        catch (Exception)
        {
            StatusMessage = Text("Could not load the model. Download it again to verify all files.",
                "Nie udało się załadować modelu. Ponowne pobranie sprawdzi wszystkie pliki.");
        }
    }

    [RelayCommand]
    private async Task RefreshStatusAsync()
    {
        foreach (var model in AvailableModels)
        {
            await RefreshModelStatusAsync(model);
        }
        await UpdateCurrentModelStatusAsync();
    }

    private async Task RefreshModelStatusAsync(EmbeddingModelViewModel model)
    {
        model.Status = await _downloadService.GetDownloadStatusAsync(model.Id);
        model.DownloadedBytes = await _downloadService.GetDownloadedSizeAsync(model.Id);
    }

    // ═══════════════════════════════════════════════════════════════════════
    // EMBEDDING TEST - Polish Word Similarity
    // ═══════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    private bool _isTestRunning;

    [ObservableProperty]
    private string _testResults = string.Empty;

    [ObservableProperty]
    private bool _hasTestResults;

    [RelayCommand]
    private async Task RunEmbeddingTestAsync()
    {
        System.Diagnostics.Debug.WriteLine("[EmbeddingsVM] RunEmbeddingTestAsync called");
        
        var selected = SelectedModel?.Id;
        var isAvailable = await _localEmbeddingService.IsAvailableAsync();
        System.Diagnostics.Debug.WriteLine($"[EmbeddingsVM] Model available: {isAvailable}");
        
        if (!isAvailable || selected is null || selected != _localEmbeddingService.LoadedModel)
        {
            StatusMessage = Text("Load the selected model first.", "Najpierw załaduj wybrany model.");
            HasTestResults = true;
            TestResults = StatusMessage;
            return;
        }

        IsTestRunning = true;
        TestResults = string.Empty;
        HasTestResults = false;
        var sb = new System.Text.StringBuilder();

        try
        {
            sb.AppendLine(selected);
            sb.AppendLine(Text("Similarity of Polish words", "Podobieństwo polskich słów"));

            var testGroups = new (string Name, string[] Words)[]
            {
                ("🏠 Dom i Mieszkanie", new[] { "dom", "mieszkanie", "budynek", "chata", "willa" }),
                ("🚗 Transport", new[] { "samochód", "auto", "pojazd", "maszyna", "rower" }),
                ("🍎 Jedzenie", new[] { "jabłko", "gruszka", "owoc", "banan", "chleb" }),
                ("👨 Rodzina", new[] { "ojciec", "tata", "rodzic", "matka", "brat" }),
                ("💻 Technologia", new[] { "komputer", "laptop", "telefon", "smartfon", "tablet" }),
            };

            var embeddings = new Dictionary<string, float[]>();

            // Generate embeddings
            StatusMessage = Resource("Emb_Generating");
            foreach (var (_, words) in testGroups)
            {
                foreach (var word in words)
                {
                    if (!embeddings.ContainsKey(word))
                    {
                        embeddings[word] = await _localEmbeddingService.EmbedWithAsync(selected, word, true, default);
                    }
                }
            }

            // Show results for each group
            foreach (var (name, words) in testGroups)
            {
                sb.AppendLine($"\n{name}:");
                sb.AppendLine($"  {words[0]}\n");

                var baseEmb = embeddings[words[0]];
                var similarities = new List<(string word, double sim)>();

                foreach (var word in words.Skip(1))
                {
                    var sim = CosineSimilarity(baseEmb, embeddings[word]);
                    similarities.Add((word, sim));
                }

                foreach (var (word, sim) in similarities.OrderByDescending(x => x.sim))
                {
                    var width = Math.Clamp((int)(sim * 15), 0, 15);
                    var bar = new string('█', width);
                    var empty = new string('░', 15 - width);
                    sb.AppendLine($"  {word,-14} [{bar}{empty}] {sim:P1}");
                }
            }

            // Cross-category matrix
            sb.AppendLine();
            sb.AppendLine(Text("Across categories", "Porównanie między kategoriami"));

            var crossWords = new[] { "dom", "samochód", "jabłko", "ojciec", "komputer" };
            sb.Append("              ");
            foreach (var w in crossWords) sb.Append($"{w,-12}");
            sb.AppendLine();

            foreach (var word1 in crossWords)
            {
                sb.Append($"  {word1,-12}");
                foreach (var word2 in crossWords)
                {
                    if (word1 == word2)
                        sb.Append("   ────     ");
                    else
                    {
                        var sim = CosineSimilarity(embeddings[word1], embeddings[word2]);
                        sb.Append($"   {sim:F2}      ");
                    }
                }
                sb.AppendLine();
            }

            TestResults = sb.ToString();
            HasTestResults = true;
            StatusMessage = Text("Comparison complete.", "Porównanie zakończone.");
        }
        catch (Exception)
        {
            TestResults = Text("Could not compare the words.", "Nie udało się porównać słów.");
            HasTestResults = true;
            StatusMessage = TestResults;
        }
        finally
        {
            IsTestRunning = false;
        }
    }

    private static double CosineSimilarity(float[] a, float[] b)
    {
        double dot = 0, magA = 0, magB = 0;
        for (int i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            magA += a[i] * a[i];
            magB += b[i] * b[i];
        }
        return magA == 0 || magB == 0 ? 0 : dot / (Math.Sqrt(magA) * Math.Sqrt(magB));
    }

    private static string Resource(string key) => Application.Current.TryFindResource(key) as string ?? key;
}

public partial class EmbeddingModelViewModel : ObservableObject
{
    [ObservableProperty]
    private string _id = string.Empty;

    [ObservableProperty]
    private string _displayName = string.Empty;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private int _dimensions;

    [ObservableProperty]
    private long _sizeBytes;

    [ObservableProperty]
    private string _languages = string.Empty;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText))]
    private ModelDownloadStatus _status;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText), nameof(DownloadedText), nameof(DownloadPercent))]
    private long _downloadedBytes;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private int _qualityRating;

    [ObservableProperty]
    private string _ramRequired = string.Empty;

    [ObservableProperty]
    private string _inferenceSpeed = string.Empty;

    [ObservableProperty]
    private string _recommendedFor = string.Empty;

    public string SizeText => FormatSize(SizeBytes);
    public string DownloadedText => FormatSize(DownloadedBytes);
    public double DownloadPercent => SizeBytes > 0 ? (double)DownloadedBytes / SizeBytes * 100 : 0;

    public string QualityStars => new string('★', QualityRating) + new string('☆', 5 - QualityRating);

    public string StatusText => Status switch
    {
        ModelDownloadStatus.NotDownloaded => Label("Settings_NotDownloaded"),
        ModelDownloadStatus.Downloading => Label("Emb_Downloading"),
        ModelDownloadStatus.PartiallyDownloaded => $"{DownloadPercent:F0}%",
        ModelDownloadStatus.Downloaded => Label("Settings_Ready"),
        ModelDownloadStatus.Error => Label("Common_Error"),
        _ => ""
    };

    private static string Label(string key) => Application.Current.TryFindResource(key) as string ?? key;

    private static string FormatSize(long bytes)
    {
        string[] sizes = ["B", "KB", "MB", "GB"];
        int order = 0;
        double size = bytes;
        while (size >= 1024 && order < sizes.Length - 1)
        {
            order++;
            size /= 1024;
        }
        return $"{size:F1} {sizes[order]}";
    }
}
