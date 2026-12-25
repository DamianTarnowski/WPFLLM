using System.IO;
using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using WPFLLM.Models;
using WPFLLM.Services;

namespace WPFLLM.ViewModels;

public partial class DocumentAnalysisViewModel : ObservableObject
{
    private readonly IDocumentAnalysisService _analysisService;
    private readonly ISettingsService _settingsService;
    private CancellationTokenSource? _analysisCts;

    [ObservableProperty]
    private string _inputText = string.Empty;

    [ObservableProperty]
    private bool _isAnalyzing;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    private ObservableCollection<string> _keyPoints = [];

    [ObservableProperty]
    private ObservableCollection<DetectedIntentViewModel> _detectedIntents = [];

    [ObservableProperty]
    private ObservableCollection<RedFlagViewModel> _redFlags = [];

    [ObservableProperty]
    private ObservableCollection<ComplianceItemViewModel> _complianceItems = [];

    [ObservableProperty]
    private string _suggestedResponse = string.Empty;

    [ObservableProperty]
    private string _streamingResponse = string.Empty;

    [ObservableProperty]
    private AnalysisMetrics? _metrics;

    [ObservableProperty]
    private bool _hasResults;

    [ObservableProperty]
    private string _warningMessage = string.Empty;

    [ObservableProperty]
    private bool _hasWarning;

    public DocumentAnalysisViewModel(IDocumentAnalysisService analysisService, ISettingsService settingsService)
    {
        _analysisService = analysisService;
        _settingsService = settingsService;
    }

    [RelayCommand]
    private async Task AnalyzeAsync()
    {
        if (IsAnalyzing) return;
        var submitted = InputText;
        if (string.IsNullOrWhiteSpace(submitted))
        {
            StatusText = GetLocalizedString("DA_PasteText");
            return;
        }

        using var request = new CancellationTokenSource();
        _analysisCts = request;
        IsAnalyzing = true;
        try
        {
            var settings = await _settingsService.GetSettingsAsync();
            request.Token.ThrowIfCancellationRequested();
            if (!settings.UseLocalLlm && string.IsNullOrWhiteSpace(settings.ApiKey))
            {
                WarningMessage = GetLocalizedString("Validation_NoApiKeyAnalysis");
                HasWarning = true;
                return;
            }
            HasWarning = false;
            WarningMessage = string.Empty;
            ClearResults();
            StatusText = GetLocalizedString("DA_Analyzing");
            var result = await _analysisService.AnalyzeAsync(submitted, request.Token, text => StreamingResponse = text);
            request.Token.ThrowIfCancellationRequested();
            ApplyResults(result);
            
            HasResults = true;
            StatusText = $"{GetLocalizedString("DA_Title")} · {result.Metrics.AnalysisTimeMs:N0} ms";
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            StatusText = GetLocalizedString("Status_Ready");
        }
        catch (Exception)
        {
            StatusText = GetLocalizedString("Chat_RequestFailed");
        }
        finally
        {
            if (!HasResults) StreamingResponse = string.Empty;
            IsAnalyzing = false;
            _analysisCts = null;
        }
    }

    [RelayCommand]
    private void StopAnalysis()
    {
        _analysisCts?.Cancel();
    }

    partial void OnInputTextChanged(string value)
    {
        if (IsAnalyzing) return;
        if (HasResults) ClearResults();
        HasWarning = false;
        StatusText = "";
    }

    [RelayCommand]
    private void ImportFile()
    {
        if (IsAnalyzing) return;
        var dialog = new OpenFileDialog
        {
            Filter = "Text files|*.txt;*.md;*.json;*.csv|All files|*.*",
            Title = "Import Document"
        };

        if (dialog.ShowDialog() == true)
        {
            try
            {
                InputText = File.ReadAllText(dialog.FileName);
                StatusText = $"Imported: {Path.GetFileName(dialog.FileName)}";
            }
            catch (Exception ex)
            {
                StatusText = $"Error importing file: {ex.Message}";
            }
        }
    }

    [RelayCommand]
    private void Clear()
    {
        if (IsAnalyzing) return;
        HasWarning = false;
        InputText = string.Empty;
        ClearResults();
        StatusText = string.Empty;
    }

    [RelayCommand]
    private void CopyResponse()
    {
        if (!string.IsNullOrEmpty(SuggestedResponse))
        {
            try
            {
                Clipboard.SetText(SuggestedResponse);
                StatusText = GetLocalizedString("DA_Copied");
            }
            catch (System.Runtime.InteropServices.COMException) { StatusText = GetLocalizedString("Sources_CopyError"); }
        }
    }

    private void ClearResults()
    {
        Summary = string.Empty;
        KeyPoints.Clear();
        DetectedIntents.Clear();
        RedFlags.Clear();
        ComplianceItems.Clear();
        SuggestedResponse = string.Empty;
        StreamingResponse = string.Empty;
        Metrics = null;
        HasResults = false;
    }

    private void ApplyResults(DocumentAnalysisResult result)
    {
        Summary = result.Summary;
        
        KeyPoints.Clear();
        foreach (var point in result.KeyPoints)
            KeyPoints.Add(point);

        DetectedIntents.Clear();
        foreach (var intent in result.DetectedIntents)
            DetectedIntents.Add(new DetectedIntentViewModel(intent));

        RedFlags.Clear();
        foreach (var flag in result.RedFlags)
            RedFlags.Add(new RedFlagViewModel(flag));

        ComplianceItems.Clear();
        foreach (var item in result.ComplianceChecklist)
            ComplianceItems.Add(new ComplianceItemViewModel(item));

        SuggestedResponse = result.SuggestedResponse;
        Metrics = result.Metrics;
    }

    private static string GetLocalizedString(string key)
    {
        return Application.Current.Resources[key] as string ?? key;
    }
}

public class DetectedIntentViewModel
{
    public DetectedIntent Intent { get; }
    public string Name => Intent.Intent;
    public string ConfidenceText => $"{Intent.Confidence:P0}";
    public string Evidence => Intent.Evidence;
    public double ConfidenceValue => Intent.Confidence;

    public DetectedIntentViewModel(DetectedIntent intent)
    {
        Intent = intent;
    }
}

public class RedFlagViewModel
{
    public RedFlag Flag { get; }
    public string Severity => Flag.Severity.ToString();
    public string Description => Flag.Description;
    public string Quote => Flag.Quote;
    public string Recommendation => Flag.Recommendation;
    
    public string SeverityIcon => Flag.Severity switch
    {
        RedFlagSeverity.Critical => "🔴",
        RedFlagSeverity.High => "🟠",
        RedFlagSeverity.Medium => "🟡",
        RedFlagSeverity.Low => "🟢",
        _ => ""
    };

    public RedFlagViewModel(RedFlag flag)
    {
        Flag = flag;
    }
}

public class ComplianceItemViewModel
{
    public ComplianceItem Item { get; }
    public string Requirement => Item.Requirement;
    public string Details => Item.Details;
    public bool IsMet => Item.IsMet;
    public string StatusIcon => Application.Current.TryFindResource(IsMet ? "DA_Met" : "DA_Unmet") as string ?? "";
    public string StatusColor => IsMet ? "#22C55E" : "#EF4444";

    public ComplianceItemViewModel(ComplianceItem item)
    {
        Item = item;
    }
}
