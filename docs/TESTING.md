# Verifying WPFLLM

[Guide](GUIDE.md) · [Architecture](ARCHITECTURE.md) · [Contribution notes](../CONTRIBUTING.md)

## Check the portable reader

Run the [passage example](PASSAGES.md) on any supported .NET 11 desktop platform. The check compares a fresh set of SQLite results to the offline page, including each original text range and the byte limits. The sample project has a separate lock file and builds outside the Windows solution.

```sh
dotnet restore tools/Passages --locked-mode
dotnet build tools/Passages -c Release --no-restore
python3 scripts/qa/check-passages.py
```

[Integration examples](../WPFLLM.Tests/Integration/EvidenceTests.cs) · [Offset and trace tests](../WPFLLM.Tests/Unit/KeywordMatchTests.cs)

## Offline checks

From the repository root, use the .NET 11 SDK. The first restore needs access to public NuGet packages. The desktop project declares `win-x64` and supports cross-compilation. Leave the core library and tests portable.

```sh
bash scripts/qa/check.sh
```

The same steps without Bash are in the [README](../README.md#build-from-source). The suite uses temporary SQLite databases. Tests that require Windows, real providers, or a running LLM Memory instance have separate entry points. Inherited simulated provider tests are disabled and identified with TODOs. They do not contribute to passed results.

The release check covered 267 passing tests on Linux and 36 Windows profile tests on Windows. The Linux suite reported 88 skips. These include the Windows checks, three separately run integrations, 13 OpenRouter tests and 36 disabled simulations. See [UpgradeTests](../WPFLLM.Tests/Integration/UpgradeTests.cs) for the previous SQLite schema, the initial index rebuild, reopening and Windows key migration.

Run `python3 scripts/qa/check-public.py` to validate the local documentation links, release assets referenced in both READMEs, matching keys in the language dictionaries and the separation of Windows and portable package locks.

## Windows desktop

On Windows x64, run the focused profile selection and the native UI check. Use a fresh output directory for each run.

```powershell
dotnet test WPFLLM.Tests/WPFLLM.Tests.csproj -c Release --no-build --filter "TestCategory=WindowsProfile"
dotnet restore tools/WPFLLM.VisualChecks --locked-mode
dotnet run --project tools/WPFLLM.VisualChecks -c Release --no-restore -- artifacts/visual
```

[VisualChecks](../tools/WPFLLM.VisualChecks/Program.cs) renders an offscreen WPF window using a temporary profile. It checks all seven views, the 11 resource dictionaries, compact and regular layouts, quote verification, connection setup, handoff to the composer and invalidation on document removal. It rejects binding errors or unexpected network requests in the offline flow. The captured images contain synthetic material.

## LLM Memory

This integration uses the [v2.0.0 server](https://github.com/DamianTarnowski/llm-memory/releases/tag/v2.0.0), PostgreSQL with pgvector and Apache AGE, Python 3 and a non-root test account on Linux. Build WPFLLM first. With both repositories side by side, run the following from the WPFLLM root.

```sh
git clone --branch v2.0.0 --depth 1 https://github.com/DamianTarnowski/llm-memory.git ../llm-memory
(cd ../llm-memory && dotnet restore LlmMemory.sln --locked-mode && dotnet build LlmMemory.sln -c Release --no-restore)
bash ../llm-memory/scripts/qa/with-postgres.sh python3 scripts/qa/check-memory.py ../llm-memory
```

[The fixture](../scripts/qa/check-memory.py) starts an isolated socket-only database and a loopback API. It creates two projects and one fictional note. [The client test](../WPFLLM.Tests/Integration/MemoryServerTests.cs) verifies a passage after non-BMP characters, changes the quote, switches projects without sending the old text, and withdraws the fixture note. Only the test fixture performs writes. No provider is called.

The optional connected Windows check uses `WPFLLM_TEST_MEMORY=1`, `WPFLLM_TEST_MEMORY_URL` and `WPFLLM_TEST_MEMORY_KEY` in the test process only. Use a disposable loopback fixture containing one synthetic note matching `observatory` and `19:45`. It verifies an active selection in the actual desktop window, then checks the draft and the five HTTP reads. Never supply production data, since the check saves a preview screenshot.

## Local and external models

The following example uses a previously downloaded local model. On Windows use `$env:RUN_LIVE_TESTS = "1"` first. On Linux, set `XDG_DATA_HOME` to a private test directory if you want to isolate model files.

```sh
RUN_LIVE_TESTS=1 dotnet run --project LocalLlmTest -c Release --no-build -- multilingual-e5-small
```

Append `--download` to acquire missing weights. The [model guide](EMBEDDINGS.md) lists sizes and IDs. Each test loads a real model. The Phi-3 test cancels generation and reuses the session.

[ProviderLiveTests](../WPFLLM.Tests/Integration/ProviderLiveTests.cs) uses a real direct OpenAI account through Ziarno. It sends a fictional shuttle notice, checks the streamed answer and title workflow, then indexes the passage and searches by vector. The test makes billable requests. Supply `RUN_LIVE_TESTS=1` and `WPFLLM_TEST_OPENAI_KEY` through a scoped test process. Set `WPFLLM_TEST_OPENAI_ORG` to select an organization. Confirm model access and budget first. Select only this test.

```sh
dotnet test WPFLLM.Tests/WPFLLM.Tests.csproj -c Release --no-build --filter TestCategory=LiveProvider
```

The separate `LiveAnalysis` category uses the same scoped provider setup. It requires a single provider receipt for a fictional document and compares the parsed summary with the displayed stream. The older `RealApi` category is an independent opt-in suite for OpenRouter. It was excluded from the 2.0 release checks.

## Kombajn

The ordinary solution is independent of this operator SDK. With a compatible `Kombajn.Testing` package containing `lib/net11.0/Kombajn.Testing.dll`, set `KOMBAJN_TESTING_PACKAGE` to the local package path and run the [wrapper](../scripts/qa/kombajn.sh).

```sh
bash scripts/qa/kombajn.sh
```

[The scenario](../tools/WPFLLM.Kombajn/Program.cs) imports a notice, searches under 320 bytes, reopens SQLite and removes the notice. Invariants check the index, row count and previous citation at every step. The runner replays the same four steps. The private SDK stays outside the application archive.

## Package

With Python 3.11 or newer, run `python scripts/package.py`. [The script](../scripts/package.py) restores in locked mode, publishes the self-contained Windows desktop app into a fresh directory, checks required native libraries and archive integrity, and writes the ZIP and SHA-256 manifest to `artifacts/release`. The ZIP is unsigned. Use the [extracted executable check](GUIDE.md#start-with-an-isolated-library) on Windows before distribution.
