# WPFLLM

**Find the passage. Check it in context. Take it into chat.** A Windows desktop app for searching your files and reading shared [LLM Memory](https://github.com/DamianTarnowski/llm-memory) notes. Try the built-in library offline, without an account or a model.

[![Windows x64](https://img.shields.io/badge/Windows-x64-2457A6)](https://github.com/DamianTarnowski/WPFLLM/releases/latest)
[![.NET 11](https://img.shields.io/badge/.NET-11-512BD4)](global.json)
[![Ziarno](https://img.shields.io/badge/Ziarno-0.2.0-086558)](https://github.com/DamianTarnowski/ziarno-net)
[![SQLite](https://img.shields.io/badge/SQLite-FTS5-15527B)](docs/ARCHITECTURE.md)
[![MIT](https://img.shields.io/badge/license-MIT-82651e)](LICENSE)

**[Download for Windows x64](https://github.com/DamianTarnowski/WPFLLM/releases/download/v2.0.0/WPFLLM-v2.0.0-win-x64.zip)** · [Try the reader online](https://app.aidamian.uk/portfolio/#en/reader) · [Quick guide](docs/GUIDE.md) · [Connect LLM Memory](docs/MEMORY.md) · [Privacy](PRIVACY.md) · [Po polsku](README.pl.md)

[![WPFLLM searches three observatory notices. A highlighted passage in the handbook explains which gate to use after 22:00.](docs/assets/sources.png)](docs/GUIDE.md)

## Which gate is open after 22:00?

1. Extract the **whole ZIP** to a new folder. It includes the desktop runtime. Open `Open demo.cmd` or run `.\WPFLLM.exe --demo` in PowerShell.
2. In **Sources**, search the example library for `night arrivals 22:00`. The handbook says to use the east gate. The next line tells you to ring the bell twice.
3. Lower the byte limit. Watch the highlight and the source range change. Choose **Verify again** to check the selected quote against its stored source.
4. Choose **Use in chat**. Edit the draft before sending it. This step works without a provider.

Run `WPFLLM.exe` directly for your own library. **Upgrading from 1.x?** Close the old version and make a private backup of `%LOCALAPPDATA%\WPFLLM` first. The app updates the text index on first open. [Upgrade notes](docs/GUIDE.md#upgrade-from-1x) · [Release checksum](https://github.com/DamianTarnowski/WPFLLM/releases/download/v2.0.0/SHA256SUMS.txt)

## Try the reader in a browser

[![A three-letter search returns the observatory handbook. The matching line is highlighted in its full context.](docs/assets/observatory.png)](https://app.aidamian.uk/portfolio/#en/reader)

**[Open the observatory](https://app.aidamian.uk/portfolio/#en/reader)** and change the byte limit. Expand **How it works** to see a quote in its original document.

To repeat the exercise offline, open [the HTML file](docs/observatory.html) on GitHub and choose **Download raw file**. All ten results come from the C# source reader and its sample SQLite libraries. The Windows ZIP above is the earlier 2.0.0 release.

**Try it.** At 256 bytes, `gat` returns the shuttle notice. Select 320 to find the gate instructions, then 420 to read what to do at the gate. Switch to Polish and check the original spelling of “wejście” against the query `wejscie`.

[Save the HTML](docs/observatory.html) · [Run a fresh search on the .NET 11 SDK](docs/PASSAGES.md#run-a-fresh-query) · [Verify the recording](docs/PASSAGES.md#check-the-recording)

## Choose where to search

| Source | What you can do | What leaves the device |
| --- | --- | --- |
| **Example library** | Try the observatory handbook, shuttle timetable and field notes in a separate SQLite database. | Nothing during search. |
| **My files** | Import text, Markdown, CSV, JSON, XML, HTML, text PDFs or DOCX. Press **Ctrl+K** to find a passage. | Nothing during import or text search. |
| **LLM Memory** | Search active project notes, verify the quote and open its original context. | Your chosen server receives the query, note ID and quote verification request. |

A verified badge means the displayed text matches the stored range at the time of the check. For imported files, the source is the **indexed copy**. For shared notes, WPFLLM checks the active note again before copying or drafting. [How verification works](docs/MEMORY.md)

## Add a model when you need one

- **Local CPU inference.** Download Phi-3 Mini for chat or a multilingual E5 encoder for semantic search. The app checks pinned file sizes and SHA-256 digests before loading a model. [Models and storage](docs/EMBEDDINGS.md)
- **Provider chat.** [Ziarno](https://github.com/DamianTarnowski/ziarno-net) routes streaming chat, document analysis, optional titles and embeddings. You choose the provider. A failed local request stays local.
- **Chat with your library.** Use keyword, vector or hybrid retrieval. Inspect the selected excerpts, scores and byte budget in the trace. An optional title can be suggested or applied automatically. Both modes support undo.
- **Reproducible checks.** The [DREAMS-inspired evidence window](docs/ARCHITECTURE.md#evidence-window) spends a fixed UTF-8 budget on whole lines. A separate [Kombajn scenario](docs/TESTING.md#kombajn) exercises import, recall, reopen and deletion twice.

<details>
<summary>See a verified source in the chat composer</summary>

![Chat with a handbook quote, file name, chunk locator and exact range, ready to edit.](docs/assets/chat.png)

</details>

## Build from source

Use the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). Windows x64 runs the desktop app. The core library and its portable tests also run on Linux.

These commands build the current .NET 11 source. If you have a checkout, start in its root and skip the first two commands.

1. `git clone https://github.com/DamianTarnowski/WPFLLM.git`
2. `cd WPFLLM`

```powershell
dotnet restore WPFLLM.sln --locked-mode
dotnet build WPFLLM.sln -c Release --no-restore
dotnet test WPFLLM.Tests/WPFLLM.Tests.csproj -c Release --no-build
dotnet run --project WPFLLM.csproj -c Release --no-build -- --demo
```

The default suite needs no provider credential, model weights, server or private SDK. [Test matrix](docs/TESTING.md) · [Architecture](docs/ARCHITECTURE.md) · [Contributing](CONTRIBUTING.md) · [Changelog](CHANGELOG.md)

MIT © Damian Tarnowski. [Dependency notices](scripts/licenses/README.md)
