#!/usr/bin/env bash
# An optional application-side scenario for operators of the Kombajn SDK.
set -euo pipefail
: "${KOMBAJN_TESTING_PACKAGE:?Set KOMBAJN_TESTING_PACKAGE to your approved Kombajn.Testing nupkg}"
cd "$(dirname "$0")/../.."
work=$(mktemp -d "${TMPDIR:-/tmp}/wpfllm-qa.XXXXXXXX")
trap 'rm -f -- "$work/Kombajn.Testing.dll"; rmdir -- "$work"' EXIT
export KOMBAJN_TESTING_DLL="$work/Kombajn.Testing.dll"
unzip -p "$KOMBAJN_TESTING_PACKAGE" lib/net11.0/Kombajn.Testing.dll > "$KOMBAJN_TESTING_DLL"
test -s "$KOMBAJN_TESTING_DLL"
dotnet restore tools/WPFLLM.Kombajn --locked-mode --configfile NuGet.config
dotnet run --project tools/WPFLLM.Kombajn -c Release --no-restore -p:UseSharedCompilation=false
