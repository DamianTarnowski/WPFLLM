# Contributing to WPFLLM

Start with the [architecture](docs/ARCHITECTURE.md) and [test matrix](docs/TESTING.md). The default branch is `main`. A regular checkout needs the .NET 11 SDK and public NuGet packages. Use Windows x64 for the desktop shell. The core suite also runs on Linux.

## Make a focused change

1. Reproduce the behavior with a small synthetic document or a fresh demo profile. Describe what you expected and what you observed.
2. Keep storage, retrieval and model adapters in [Core](Core/WPFLLM.Core.csproj). Keep WPF-specific behavior in the shell.
3. Add a regression test that fails for the original problem. Prefer production SQLite queries against a disposable database. Put real model calls behind explicit live-test gates.
4. For a UI change, check both the regular and compact layout. Include a screenshot using fictional material. English is the resource fallback. Maintain the English and Polish dictionaries together and include any additional translations you can verify.
5. For a dependency change, regenerate the affected lock files, review the changed versions and check locked restore again. Keep the desktop runtime identifier in the desktop project. Apply no solution-wide runtime override.

## Before opening a pull request

```sh
dotnet restore WPFLLM.sln --locked-mode
dotnet build WPFLLM.sln -c Release --no-restore
dotnet test WPFLLM.Tests/WPFLLM.Tests.csproj -c Release --no-build
git diff --check
```

Describe how you tested the change and which optional checks you skipped. For retrieval, include an example query, source and expected quote. For a new network call, document the destination, trigger and payload in [PRIVACY.md](PRIVACY.md).

Keep credentials, personal conversations, database files, downloaded models, compiled packages and private SDKs out of commits. Use private channels for sensitive reports. Run builds and tests locally or on your own test infrastructure.
