using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using WPFLLM.Models;
using WPFLLM.Services;

namespace WPFLLM.ViewModels;

public partial class SourcesViewModel : ObservableObject
{
    private readonly SourceLookup _lookup;
    private readonly IDatabaseService _database;
    private readonly IRagService _rag;
    private readonly SampleLibrary _samples;
    private readonly ISettingsService _settings;
    private readonly ILocalizationService _language;
    private int _revision;
    private int _inspection;
    private bool _initialized;
    private CancellationTokenSource? _pending;
    private CancellationTokenSource? _checking;

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private int _location;
    [ObservableProperty] private int _budget = 896;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _notice = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _verified;
    [ObservableProperty] private string _before = "";
    [ObservableProperty] private string _after = "";
    [ObservableProperty] private string _selection = "";
    [ObservableProperty] private string _emptyHint = "";
    [ObservableProperty] private bool _needsSetup;
    [ObservableProperty] private IReadOnlyList<SourceCard> _hits = [];
    [ObservableProperty] private SourceCard? _selected;

    public bool HasSelection => Selected is not null;
    public bool IsSample => Location == 1;
    public bool IsMemory => Location == 2;
    public bool IsTemporary => ProfilePaths.IsDemo;
    public event Action<string>? Compose;
    public event Action? LibraryChanged;
    public event Action? OpenSettings;

    public SourcesViewModel(SourceLookup lookup, IDatabaseService database, IRagService rag, SampleLibrary samples,
        ISettingsService settings, ILocalizationService language)
    {
        (_lookup, _database, _rag, _samples, _settings, _language) =
            (lookup, database, rag, samples, settings, language);
        _settings.SettingsChanged += (_, _) => LeaveMemory();
        Ready = InitializeAsync();
    }

    public Task Ready { get; }
    private bool Polish => _language.CurrentLanguage == "pl-PL";
    private string ExampleQuery => Polish ? "nocne wejście 22:00" : "night arrivals 22:00";
    private string T(string key) => _language.GetString("Sources_" + key);

    private async Task InitializeAsync()
    {
        try
        {
            var profile = await _settings.GetSettingsAsync();
            Location = ProfilePaths.IsDemo || await _database.CountChunksAsync() == 0 ? 1 : 0;
            Budget = IsSample ? 896 : Math.Clamp(profile.EvidenceBudget, 256, 8192);
            Query = IsSample ? ExampleQuery : "";
            _initialized = true;
            await SearchAsync();
        }
        catch (Exception) { EmptyHint = T("ReadError"); }
        finally { _initialized = true; }
    }

    public async Task RefreshAsync()
    {
        if (!_initialized || Busy) return;
        if (IsSample && Query is "night arrivals 22:00" or "nocne wejście 22:00" && Query != ExampleQuery)
        {
            Query = ExampleQuery;
            await SearchAsync();
            return;
        }
        if (IsMemory)
        {
            Clear();
            await ShowConnectionAsync();
            return;
        }
        if (!IsSample && await _database.CountChunksAsync() == 0) Clear();
        if (Selected is { } current) await InspectAsync(current);
    }

    private int _budgetRevision;
    partial void OnBudgetChanged(int value)
    {
        if (!_initialized || string.IsNullOrWhiteSpace(Query)) return;
        if (IsMemory)
        {
            if (Hits.Count > 0) Notice = T("BudgetTip");
            return;
        }
        _ = RefreshBudgetAsync(++_budgetRevision, _revision, Query);
    }

    private async Task RefreshBudgetAsync(int ticket, int search, string terms)
    {
        await Task.Delay(180);
        if (ticket != _budgetRevision || search != _revision || Query != terms || IsMemory) return;
        await SearchAsync();
    }

    partial void OnLocationChanged(int value)
    {
        OnPropertyChanged(nameof(IsSample));
        OnPropertyChanged(nameof(IsMemory));
        if (!_initialized) return;
        Clear();
        // An existing private query must never be reused when switching to a network source.
        Query = value == 1 ? ExampleQuery : "";
        EmptyHint = IsMemory ? T("RemoteHint") : T("Empty");
        if (IsSample) _ = SearchAsync();
        if (IsMemory) _ = ShowConnectionAsync();
    }

    internal void LeaveMemory()
    {
        if (!IsMemory) return;
        Clear();
        Query = "";
        _ = ShowConnectionAsync();
    }

    private static bool Configured(AppSettings settings) =>
        settings.UseMemoryServer && ModelRouting.SafeEndpoint(settings.MemoryEndpoint) &&
        !string.IsNullOrWhiteSpace(settings.MemoryKey);

    // A tab change never contacts the server, even if a project has already been saved.
    private async Task ShowConnectionAsync()
    {
        var revision = _revision;
        try
        {
            var profile = await _settings.GetSettingsAsync();
            if (!IsMemory || revision != _revision) return;
            NeedsSetup = !Configured(profile);
            EmptyHint = T(NeedsSetup ? "SetupHint" : "RemoteHint");
        }
        catch (Exception) { if (revision == _revision) EmptyHint = T("ReadError"); }
    }

    private string Failure(Exception error)
    {
        if (!IsMemory) return T("ReadError");
        return T(error switch
        {
            HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => "AccessDenied",
            HttpRequestException { StatusCode: HttpStatusCode.NotFound } => "WrongAddress",
            HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => "RateLimit",
            InvalidDataException or JsonException => "WrongAddress",
            OperationCanceledException => "Timeout",
            _ => "ReadError"
        });
    }

    partial void OnSelectedChanged(SourceCard? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        ClearPreview();
        if (value is not null) _ = InspectAsync(value);
    }

    private void ClearPreview()
    {
        _inspection++;
        _checking?.Cancel();
        Before = After = Selection = Notice = "";
        Verified = false;
    }

    private void Clear()
    {
        _revision++;
        _pending?.Cancel();
        Busy = false;
        Selected = null;
        Hits = [];
        Summary = "";
        ClearPreview();
        NeedsSetup = false;
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        Clear();
        EmptyHint = "";
        var text = Query.Trim();
        if (text.Length == 0)
        {
            if (IsMemory) await ShowConnectionAsync();
            else EmptyHint = T("Empty");
            return;
        }
        if (IsMemory && text.Length > PassageWindow.MaxQueryLength)
        {
            EmptyHint = T("TooLong");
            return;
        }
        var generation = _revision;
        var location = Location;
        var budget = Budget;
        using var search = new CancellationTokenSource();
        _pending = search;
        Busy = true;
        try
        {
            if (location == 2)
            {
                var settings = await _settings.GetSettingsAsync();
                if (generation != _revision) return;
                if (!Configured(settings))
                {
                    NeedsSetup = true;
                    EmptyHint = T("SetupHint");
                    return;
                }
            }

            var polish = Polish;
            var results = await Task.Run(async () => location == 2
                ? await _lookup.MemoryAsync(text, budget, search.Token)
                : await _lookup.FilesAsync(text, budget, search.Token,
                    location == 1 ? await _samples.OpenAsync(polish) : null), search.Token);
            if (generation != _revision) return;

            Hits = results.Items;
            Summary = $"{Hits.Count}   ·   {results.Bytes:N0} / {budget:N0} B";
            EmptyHint = results.Status switch
            {
                "ok" => "",
                "budget_too_small" => T("TooSmall"),
                _ => T("NoMatches"),
            };
            Selected = Hits.FirstOrDefault();
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (generation != _revision) return;
            NeedsSetup = IsMemory && (error is InvalidDataException or JsonException ||
                error is HttpRequestException request && (int?)request.StatusCode is null or 401 or 403 or 404 or (>= 300 and < 400));
            EmptyHint = Failure(error);
        }
        finally
        {
            if (generation == _revision) Busy = false;
            if (_pending == search) _pending = null;
        }
    }

    private async Task<bool> InspectAsync(SourceCard item)
    {
        ClearPreview();
        var inspection = _inspection;
        var sample = IsSample;
        using var check = new CancellationTokenSource();
        _checking = check;
        try
        {
            var result = await _lookup.CheckAsync(item, check.Token, sample ? await _samples.OpenAsync(Polish) : null);
            if (inspection != _inspection || item != Selected) return false;
            switch (result)
            {
                case SourceMatch ok:
                    Before = ok.Content[..item.Start];
                    Selection = item.Text;
                    After = ok.Content[item.End..];
                    Verified = true;
                    return true;
                case SourceUnavailable:
                    Notice = T("Unavailable");
                    return false;
                case null:
                    Notice = T("ReadError");
                    return false;
            }
        }
        catch (Exception error) { if (inspection == _inspection) Notice = Failure(error); }
        finally { if (_checking == check) _checking = null; }
        return false;
    }

    [RelayCommand]
    private async Task VerifyAsync()
    {
        if (Selected is { } item && await InspectAsync(item)) Notice = T("Verified");
    }

    [RelayCommand]
    private async Task CopyAsync()
    {
        if (Selected is not { } item || !await InspectAsync(item)) return;
        try { Clipboard.SetText(item.Citation); Notice = T("Copied"); }
        catch (System.Runtime.InteropServices.COMException) { Notice = T("CopyError"); }
    }

    [RelayCommand]
    private async Task UseInChatAsync()
    {
        if (Selected is { } item && await InspectAsync(item)) Compose?.Invoke(item.Citation);
    }

    [RelayCommand]
    private void Configure() => OpenSettings?.Invoke();

    [RelayCommand]
    private async Task ImportAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = T("Add"),
            Filter = "Documents|*.txt;*.md;*.markdown;*.csv;*.json;*.xml;*.html;*.htm;*.pdf;*.docx",
            Multiselect = true,
        };
        if (dialog.ShowDialog() != true) return;
        Clear();
        Location = 0;
        Query = "";
        EmptyHint = T("Indexing");
        Busy = true;
        var count = 0;
        try
        {
            foreach (var path in dialog.FileNames)
            {
                await Task.Run(() => _rag.AddDocumentAsync(path));
                count++;
            }
            EmptyHint = T("Imported");
        }
        catch (Exception) { EmptyHint = T("ImportError"); }
        finally
        {
            Busy = false;
            if (count > 0) LibraryChanged?.Invoke();
        }
    }
}
