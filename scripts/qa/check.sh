#!/usr/bin/env bash
# No network credentials, local models or database server are needed for the default tests.
set -euo pipefail
cd "$(dirname "$0")/../.."
unset RUN_LIVE_TESTS WPFLLM_TEST_MEMORY WPFLLM_TEST_MEMORY_URL WPFLLM_TEST_MEMORY_KEY
unset WPFLLM_TEST_SECOND_KEY WPFLLM_TEST_NOTE_ID WPFLLM_TEST_OPENAI_KEY OPENROUTER_API_KEY
dotnet restore WPFLLM.sln --configfile NuGet.config --locked-mode
dotnet build WPFLLM.sln -c Release --no-restore -p:UseSharedCompilation=false -m:4 -nodeReuse:false
dotnet test WPFLLM.Tests/WPFLLM.Tests.csproj -c Release --no-build
