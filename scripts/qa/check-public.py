"""Check docs, release references, locale parity and project inputs without running the app."""
from pathlib import Path
import json
import re
import sys
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[2]
key_name = "{http://schemas.microsoft.com/winfx/2006/xaml}Key"
version = ET.parse(root / "Directory.Build.props").findtext(".//VersionPrefix")
manifest = ET.parse(root / "WPFLLM.Package/Package.appxmanifest").find("{*}Identity")
if manifest is None or manifest.get("Version") != version + ".0":
    sys.exit("Desktop and packaging versions differ")

docs = [*root.glob("*.md"), *(root / "docs").rglob("*.md"), *(root / ".github").rglob("*.md"),
        *(root / "scripts").rglob("*.md"), *(root / "WPFLLM.Package").glob("*.md")]
links = 0
for path in docs:
    body = path.read_text(encoding="utf-8-sig")
    if body.count("```") % 2:
        sys.exit(f"Unclosed code block in {path.name}")
    for target in re.findall(r"\]\(([^)]+)\)", body):
        if target.startswith(("https://", "http://", "mailto:")):
            continue
        name, _, fragment = target.partition("#")
        linked = (path.parent / name).resolve() if name else path
        if not linked.is_relative_to(root) or not linked.exists():
            sys.exit(f"Broken link in {path.name} to {target}")
        if fragment and linked.suffix == ".md":
            heads = re.findall(r"^#+ (.+)$", linked.read_text(encoding="utf-8-sig"), re.MULTILINE)
            if fragment not in {re.sub(r"[^\w -]", "", h.lower()).replace(" ", "-") for h in heads}:
                sys.exit(f"Missing heading in {path.name} for {target}")
        links += 1
for name in ("README.md", "README.pl.md"):
    if f"/v{version}/WPFLLM-v{version}-win-x64.zip" not in (root / name).read_text(encoding="utf-8"):
        sys.exit(f"Stale download in {name}")

def read_keys(path):
    tags = ET.parse(path).getroot()
    keys = [element.attrib[key_name] for element in tags]
    if len(set(keys)) != len(keys) or any(not (element.text or "").strip() for element in tags):
        sys.exit(f"Duplicate or empty resource in {path.name}")
    return set(keys)

catalog = root / "Resources"
reference = read_keys(catalog / "Strings.en-US.xaml")
languages = list(catalog.glob("Strings.*.xaml"))
for path in languages:
    different = reference.symmetric_difference(read_keys(path))
    if different:
        sys.exit(f"Resource mismatch in {path.name} for {sorted(different)}")
for view in (root / "Views").glob("*.xaml"):
    ET.parse(view)
    referenced = set(re.findall(r"\{DynamicResource ([A-Za-z0-9_]+)\}", view.read_text(encoding="utf-8-sig")))
    if unknown := referenced - reference:
        sys.exit(f"Unknown text resources in {view.name} for {sorted(unknown)}")
locks = [root / "packages.lock.json"] + [p / "packages.lock.json" for p in
          (root / "Core", root / "WPFLLM.Tests", root / "LocalLlmTest",
           root / "tools/WPFLLM.VisualChecks", root / "tools/WPFLLM.Kombajn", root / "tools/Passages")]
for lock in locks:
    graphs = json.loads(lock.read_text(encoding="utf-8-sig"))["dependencies"]
    desktop = lock.parent.name == "WPFLLM.VisualChecks" or lock.parent == root
    if desktop != any(g.endswith("/win-x64") for g in graphs):
        sys.exit(f"Incorrect runtime graph in {lock}")
print(f"v{version} · {len(docs)} Markdown files · {links} local links · {len(languages)} dictionaries "
      f"with {len(reference)} keys · {len(locks)} lock files")
