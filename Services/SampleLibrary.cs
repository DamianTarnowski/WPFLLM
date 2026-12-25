using WPFLLM.Models;

namespace WPFLLM.Services;

/// <summary>Three fictional notices for the guided example. This database never joins the user's library.</summary>
public sealed class SampleLibrary : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("WPFLLM-observatory-");
    private readonly Lazy<Task<IDatabaseService>> _sample;
    private readonly Lazy<Task<IDatabaseService>> _polish;

    public SampleLibrary()
    {
        _sample = new(() => CreateAsync(false));
        _polish = new(() => CreateAsync(true));
    }

    public Task<IDatabaseService> OpenAsync(bool polish = false) => (polish ? _polish : _sample).Value;

    private async Task<IDatabaseService> CreateAsync(bool polish)
    {
        var db = new DatabaseService(Path.Combine(_folder.FullName, polish ? "demo-pl.db" : "sample.db"));
        await db.InitializeAsync();
        foreach (var (name, text) in polish ? Polish : Notices)
        {
            var content = text.ReplaceLineEndings("\n");
            await db.ImportDocumentAsync(name, content, RagService.ChunkText(content));
        }
        return db;
    }

    public void Dispose()
    {
        if (!_folder.Exists || _folder.LinkTarget is not null) return;
        try { _folder.Delete(recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static readonly (string Name, string Text)[] Polish =
    [
        ("Przewodnik po obserwatorium.md", """
            OBSERWATORIUM NA GRANI  /  PRZEWODNIK

            Recepcję otwieramy o 18.00. Przed wyjściem do kopuły odbierz czerwoną latarkę i papierową mapę.
            Zostaw wolne przejście przy dolnym teleskopie. Parking znajduje się poniżej kamiennych schodów.

            Nocne wejście po 22:00 prowadzi przez wschodnią bramę. Główną bramę zamykamy o 22:00.
            Zadzwoń dwa razy i poczekaj na przewodnika przed wejściem na dziedziniec.

            Wschodnia ścieżka nie ma schodów. Po pokazie wróć tą samą drogą do autobusu.
            """),
        ("Rozkład autobusów.txt", """
            Autobus wyrusza z rynku o 18:30 i 21:45. Podróż trwa piętnaście minut.
            Nocne wejście wymaga wcześniejszej rezerwacji miejsca w autobusie powrotnym.
            Ostatni autobus odjeżdża spod wschodniej bramy o 01:15.
            """),
        ("Notatki terenowe.md", """
            Czerwona latarka ułatwia nocne obserwacje. Skieruj światło na żwirową ścieżkę.
            Statywy można ustawiać na południowym tarasie. Nie zastawiaj wyjścia awaryjnego.
            """),
    ];

    internal static readonly (string Name, string Text)[] Notices =
    [
        ("Observatory handbook.md", """
            RIDGE OBSERVATORY  /  VISITOR HANDBOOK

            The visitor centre opens at 18:00. Pick up a red torch and a printed map at reception before walking up to the dome.
            Keep the path beside the lower telescope clear for the instrument team. Parking is available below the stone steps.

            Night arrivals after 22:00 must use the east gate. The main gate closes at 22:00.
            Ring the brass bell twice and wait for the guide before crossing the courtyard.

            The east path is step-free. Visitors returning to the shuttle should leave by the same gate.
            Please switch off white lights once the first observing session begins.
            """),
        ("Shuttle timetable.txt", """
            RIDGE OBSERVATORY  /  SHUTTLE TIMETABLE

            The shuttle leaves the village square at 18:30 and 21:45. Allow fifteen minutes for the climb.
            Night arrivals should book the last return shuttle at reception before the tour begins.
            The final service back to the village leaves the east gate at 01:15.
            """),
        ("Field notes.md", """
            RIDGE OBSERVATORY  /  FIELD NOTES

            A red torch protects the observers' night vision. Keep the beam aimed at the gravel path.
            Tripods are welcome on the south terrace. Leave a clear route to the emergency door.
            The guide will announce the end of the session if clouds cover the ridge.
            """),
    ];
}
