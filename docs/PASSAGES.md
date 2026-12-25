# From a typed prefix to a verified quote

[Browser example](observatory.html) · [Run the C# example](../tools/Passages/Program.cs) · [Test cases](../WPFLLM.Tests/Integration/EvidenceTests.cs) · [Desktop guide](GUIDE.md)

## Try the observatory

Save the HTML file from this branch with **Download raw file** on GitHub, or open `docs/observatory.html` in your checkout. The recording works offline in a browser. It contains two searches against fictional SQLite libraries, each recorded at five byte limits.

1. Choose **EN** and lower the limit to **256**. The query `gat` is a prefix of “gate”. At 256 bytes the shorter shuttle notice fits. It tells you where to catch a bus. Can you tell which gate to use when you arrive?
2. Raise the limit to **320**. The handbook now fits and points to the east gate. The evidence packet takes 262 bytes. The highlighted source range is `[274, 355)`.
3. At **420**, the next line also fits. It tells you to ring the brass bell twice.
4. Choose **PL**. The page keeps the selected budget. Try 256, then 320 bytes. The query `wejscie` finds “wejście”. Compare the original accent and the position in the indexed text. At **640**, select each source to see which words came from that document.

**Compare with source** checks the selected text against its recorded range. The WPF application and console example read the current SQLite entry again when verifying. The HTML file can only check the snapshot it carries.

[Recorded page](observatory.html) · [How the C# reader records each result](../tools/Passages/Observations.cs)

## Run a fresh query

From the repository root with the .NET 11 SDK, run the following in one terminal. The first restore may download NuGet packages.

1. `cd tools/Passages`
2. `dotnet run -- en 320 gat`
3. `dotnet run -- pl 320 wejscie`

The program opens the same temporary sample library as the desktop demo. It uses no model, project key or personal files. Pass a whole number from 256 to 32768 and one quoted search phrase. Try `dotnet run -- pl 420 "nocne wejscie"`.

To check what happens after a source disappears, run `dotnet run -- pl 320 wejscie --withdraw`. The program checks the first quote, removes its document from the temporary demo copy and verifies that the quote is no longer current. A new run starts over. If no quote fits, the program explains why it cannot withdraw a document and returns exit code 3.

[Sample data](../Services/SampleLibrary.cs) · [Local lookup and verification](../Services/SourceLookup.cs)

## Why the range matters

A search for `przystan` can match “Przystań” in the SQLite index. Looking for the typed characters again with a case-insensitive comparison misses the accent. A large document could then be returned as a whole or rejected because it was too long, even when the matching line would fit.

The keyword query now asks SQLite FTS5 to mark the original matches. The reader checks the marked text against the indexed copy and keeps only the UTF-16 offsets. The markers never enter the stored text or citation. With several terms, a single letter or digit is matched as a word. Typing one character by itself still permits a prefix search.

The passage selector prefers a complete literal phrase. Otherwise it counts distinct matching terms on each eligible line and breaks ties in favour of complete words. Repeating the same prefix cannot outvote two different terms. A line must fit together with its metadata before it can win.

For the Polish 320-byte example, “wejście” retains the spelling in the file. The result uses 280 bytes and quotes `[232, 317)`. Positions count UTF-16 code units within the indexed chunk. The request size counts bytes in the emitted UTF-8 evidence object. The last position in the range is exclusive.

A prefix can retrieve an unrelated word. Accent handling follows the SQLite tokenizer. A match confirms the recorded words in the indexed copy, while the interpretation still needs a reader.

[SQLite query](../Services/DatabaseService.cs) · [Match positions](../Services/EvidenceText.cs) · [Budget and selection](../Services/PassageWindow.cs) · [Checks](../WPFLLM.Tests/Unit/KeywordMatchTests.cs)

## Check the recording

From the repository root, build the sample in Release and run the comparison.

```sh
dotnet restore tools/Passages --locked-mode
dotnet build tools/Passages -c Release --no-restore
python3 scripts/qa/check-passages.py
```

The check compares the embedded data to `--snapshots`, verifies each source range and tests withdrawal in both languages. It reports drift without rewriting the example.

[Back to WPFLLM](../README.md) · [All test paths](TESTING.md)
