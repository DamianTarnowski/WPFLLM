# WPFLLM privacy and storage

Version 2.0 · 25 December 2026 · [Guide](docs/GUIDE.md) · [Code](https://github.com/DamianTarnowski/WPFLLM)

WPFLLM is a Windows desktop application by Damian Tarnowski. The normal profile belongs to the Windows user. No WPFLLM account is required. The application has no built-in analytics service. The network operations below depend on the features you choose.

## What stays on the computer

The normal unpackaged app keeps its data under `%LOCALAPPDATA%\WPFLLM`.

| Location | Contents |
| --- | --- |
| `wpfllm.db` | Conversations, titles and their change history, imported text, filenames, search index, vectors, model choices and settings. |
| `models` | Downloaded model files and partial transfers. |
| `logs` | Local diagnostic events, including startup, shutdown and export counts. The app attempts to remove logs older than seven days at startup. |

Newly saved API and project keys are protected with [Windows DPAPI](Services/ProfileCredentials.cs) for the current Windows user. Older plaintext values can be read for compatibility. Save the relevant settings again to protect the current value. Old files, SQLite free pages and existing backups can still contain previous values.

**The library and chat exports are ordinary local data.** Key protection does not encrypt the database, conversations, source text, vectors, title log, clipboard or exported files. Restrict access to your computer and backups. Any program running under the same Windows account may be able to access local data.

The example library uses separate temporary databases. `--demo` also uses a temporary application profile. The app attempts to remove these folders at normal exit. A crash or locked file can leave temporary files behind. Anything you explicitly export or copy remains outside that cleanup.

## When data leaves the computer

| Action | Destination and data |
| --- | --- |
| Import, keyword search, sample library | The app reads and searches text locally. No provider request is needed. |
| Refresh the model catalog | OpenRouter receives a request for its public model list. |
| Download a local model | Hugging Face and its download hosts receive requests for the selected package files. Model inference then runs locally. |
| Search LLM Memory | Your configured server receives your project key and query. Preview, copy and draft actions verify a quoted range and can retrieve the full note. The connector does not create, change or remove server notes. |
| Send to a remote chat provider | The selected service receives the prompt, conversation history and any included context, such as a pasted quote or retrieved passages. |
| Analyze a document remotely | The service receives the text submitted for analysis and the analysis instructions. |
| Remote embeddings | The configured embedding service receives the text you index and queries used for vector lookup. Keyword-only queries do not require embeddings. |
| Optional AI titles | The selected chat model receives the first question and the start of the first reply in a separate request. Undo restores the previous title. It cannot retract a completed provider request. |

A selected local chat model does not switch to a remote model on failure. LLM Memory, model downloads, catalog refresh and links you open remain separate network actions. The sidebar counts requests handled by the app's HTTP clients. It is not a network monitor for the whole computer.

Review your provider's terms and your server operator's retention settings before sending private material. The desktop app cannot delete a provider's records. An exported file can include private conversation text. Windows clipboard history or sync may retain copied content.

## Managing your data

Delete individual documents or conversations in the application. Deleting a conversation also removes its title history. Removing an imported document leaves your original file untouched. Remove unwanted exports and backups separately. Close the app before copying or removing an entire profile. A profile restored on another Windows account can require fresh credentials.

For private questions, contact [Damian Tarnowski](mailto:hdtdtr@gmail.com). Keep real documents, keys, private server addresses and database files out of public issues.
