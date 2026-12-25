"""Run with the LLM Memory v2.0.0 disposable PostgreSQL wrapper. No model calls."""
import importlib.util
import os
import re
from pathlib import Path
import subprocess as sp
import sys

client = Path(__file__).resolve().parents[2]
server = Path(sys.argv[1]).resolve()
if not __debug__ or not Path(os.environ.get("PGHOST", "")).name.startswith("mem-pg."):
    raise SystemExit("Use the upstream with-postgres.sh wrapper.")
spec = importlib.util.spec_from_file_location("memory_setup", server / "scripts/qa/roundtrip.py")
setup = importlib.util.module_from_spec(spec)
sys.dont_write_bytecode = True
spec.loader.exec_module(setup)
setup.run("createdb", setup.DB)
setup.run("psql", "-X", "-v", "ON_ERROR_STOP=1", "-d", setup.DB, "-f", "scripts/init-db.sql")
setup.run("dotnet", setup.API, "--migrate", Storage__ConnectionString=setup.admin)
_, token = setup.seed(1)
_, second = setup.seed(2)
with setup.serve() as url:
    source = "🌙 Noc na Łysej Górze. " * 60 + "\r\nThe observatory opens at 19:45.\r\n" + "Visitor guide. " * 60
    result, _ = setup.request(url, "/api/notes/import", token, {"notes": [{"content": source}]}, 201)
    note_id, = result["importedIds"]
    result = sp.run(["dotnet", "test", "WPFLLM.Tests/WPFLLM.Tests.csproj", "-c", "Release", "--no-build",
                     "--filter", "TestCategory=LiveMemory"], cwd=client, capture_output=True,
                    env={**setup.env, "WPFLLM_TEST_MEMORY": "1", "WPFLLM_TEST_MEMORY_URL": url,
                         "WPFLLM_TEST_MEMORY_KEY": token, "WPFLLM_TEST_SECOND_KEY": second,
                         "WPFLLM_TEST_NOTE_ID": note_id}, text=True, timeout=90)
    print(result.stdout.replace(token, "[redacted]").replace(second, "[redacted]")[-1800:])
    if result.returncode or not re.search(r"Failed:\s+0, Passed:\s+1, Skipped:\s+0", result.stdout):
        raise SystemExit("LLM Memory check did not run successfully.")
    print("LLM Memory verified UTF-16 offsets, two project keys on one server, altered text and a withdrawn note.")
