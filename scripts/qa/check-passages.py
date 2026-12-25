"""Check the offline observatory page against a fresh run of the C# source reader."""
import json
from pathlib import Path
import re
import subprocess

root = Path(__file__).resolve().parents[2]
program = root / "tools/Passages/bin/Release/net11.0/Passages.dll"
if not program.is_file():
    raise SystemExit("Build tools/Passages in Release first.")

def run(*arguments, expected=0, diagnostic=None):
    result = subprocess.run(
        ["dotnet", str(program), *arguments], cwd=root,
        text=True, encoding="utf-8", capture_output=True, timeout=60,
    )
    if result.returncode != expected:
        detail = result.stderr.strip() or result.stdout.strip()
        raise SystemExit(f"Passages {arguments} exited with {result.returncode} instead of {expected}. {detail[:400]}")
    if diagnostic is not None and diagnostic not in result.stderr:
        raise SystemExit(f"Missing explanation on stderr for {arguments}.")
    return result.stdout

document = (root / "docs/observatory.html").read_text(encoding="utf-8")
blocks = re.findall(r'<script id="data" type="application/json">(.*?)</script>', document, re.S)
if len(blocks) != 1:
    raise SystemExit("Expected one embedded data block.")
recorded = json.loads(blocks[0])
actual = json.loads(run("--snapshots"))
if recorded != actual:
    raise SystemExit("The HTML and C# results differ. Review the change before updating the recorded data.")
if [case["language"] for case in actual] != ["en", "pl"]:
    raise SystemExit("The English and Polish examples must both be present.")

quotes = 0
for case in actual:
    if [row["limit"] for row in case["runs"]] != [256, 320, 420, 640, 1024]:
        raise SystemExit("The quick comparison requires five budgets.")
    for row in case["runs"]:
        if row["bytes"] > row["limit"] or len(row["items"]) + row["omitted"] != 2:
            raise SystemExit("The recorded payload or candidate count is inconsistent.")
        if row["status"] != ("ok" if row["items"] else "budget_too_small"):
            raise SystemExit("Incorrect result status for the sample.")
        for item in row["items"]:
            if not 0 <= item["source"] < len(case["sources"]):
                raise SystemExit("Unknown source index.")
            text = case["sources"][item["source"]]["content"].encode("utf-16-le")
            if not 0 <= item["start"] < item["end"] <= len(text) // 2:
                raise SystemExit("Source range exceeds the original text.")
            excerpt = text[2 * item["start"] : 2 * item["end"]].decode("utf-16-le")
            if not excerpt or excerpt != item["text"]:
                raise SystemExit("An excerpt has lost its original range.")
            quotes += 1
    output = run(case["language"], "320", case["query"], "--withdraw")
    wanted = "stracił potwierdzenie" if case["language"] == "pl" else "no longer verifies"
    if case["runs"][1]["items"][0]["text"] not in output or wanted not in output:
        raise SystemExit("The sample should verify the first quote and withdraw it.")

if "262/320 B" not in run() or "budget_too_small" not in run("pl", "256"):
    raise SystemExit("Check default and minimum budgets.")
if "budget_too_small" not in run("pl", "256", "wejscie", "--withdraw", expected=3, diagnostic="Brak cytatu"):
    raise SystemExit("An empty result must not claim withdrawal.")
if "no_matches" not in run("en", "320", "absentwordfortesting", "--withdraw", expected=3, diagnostic="No passage"):
    raise SystemExit("A missing word must not claim withdrawal.")
if "Shuttle timetable.txt" not in run("en", "256", "gat") or "brass bell" not in run("en", "420", "gat"):
    raise SystemExit("Check handbook selection and expansion.")
if run("-h") != run("--help") or "--withdraw" not in run("--help"):
    raise SystemExit("Help text differs between options.")
run("unknown", expected=2)
run("en", "320", "  ", expected=2)
run("en", "320", "gate", "extra", expected=2)
run("pl", "255", expected=2)
run("en", "32769", expected=2)
if "no_matches" not in run("en", "320", "absentwordfortesting"):
    raise SystemExit("Expected an empty search.")
print(f"Verified both sample libraries, ten budgets, {quotes} exact ranges and withdrawal.")
