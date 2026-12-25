"""Build the Windows x64 release from the checked-in NuGet locks.

Run with Python 3.11+ and the .NET 11 SDK. No profile, models or credentials are read.
"""
from hashlib import file_digest
import json
from pathlib import Path
import subprocess as sp
from tempfile import TemporaryDirectory
import xml.etree.ElementTree as ET
from zipfile import ZipFile, ZIP_DEFLATED

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "artifacts" / "release"
SCRIPT = ROOT / "scripts"
VERSION = ET.parse(ROOT / "Directory.Build.props").findtext(".//VersionPrefix")
NAME = f"WPFLLM-v{VERSION}-win-x64.zip"
REQUIRED = {
    "WPFLLM.exe", "WPFLLM.dll", "WPFLLM.Core.dll", "WPFLLM.deps.json",
    "WPFLLM.runtimeconfig.json", "coreclr.dll", "hostfxr.dll", "PresentationFramework.dll",
    "e_sqlite3.dll", "tokenizers_proto.dll", "onnxruntime.dll", "onnxruntime-genai.dll",
    "Ziarno.dll", "Ziarno.OpenAI.dll", "Ziarno.Google.dll", "Ziarno.Anthropic.dll",
}


def dotnet(*arguments):
    sp.run(["dotnet", *arguments], cwd=ROOT, check=True)


def notices(directory):
    """Inventory the libraries in the published manifest, excluding the build and test toolchain."""
    deps = json.loads((directory / "WPFLLM.deps.json").read_text(encoding="utf-8-sig"))
    assets = json.loads((ROOT / "obj/project.assets.json").read_text(encoding="utf-8-sig"))
    caches = list(map(Path, assets["packageFolders"]))
    lines = ["WPFLLM dependencies", "", "NuGet packages and included runtime packs", ""]
    documents = {}
    for identity, data in sorted(deps["libraries"].items()):
        if data["type"] not in ("package", "runtimepack"):
            continue
        path = data.get("path") or identity.removeprefix("runtimepack.").lower()
        folder = next((base / path for base in caches if (base / path).is_dir()), None)
        if folder is None:
            raise RuntimeError(f"Package metadata missing for {identity}")
        metadata = ET.parse(next(folder.glob("*.nuspec"))).getroot().find("{*}metadata")
        lines.extend([identity, "https://www.nuget.org/packages/" + identity.removeprefix("runtimepack.")])
        for item in ("license", "copyright", "authors"):
            if value := metadata.findtext("{*}" + item):
                lines.append(f"{item.title()}  {value.strip()}")
        for doc in sorted(folder.iterdir()):
            if doc.is_file() and any(word in doc.name.lower() for word in ("license", "notice")):
                body = doc.read_text(encoding="utf-8-sig").strip()
                documents.setdefault(body, []).append(identity + " / " + doc.name)
        lines.append("")
    for doc in sorted((SCRIPT / "licenses").glob("*.txt")):
        documents.setdefault(doc.read_text(encoding="utf-8-sig").strip(), []).append(doc.name)
    for body, origins in documents.items():
        lines.extend(["=" * 72, *origins, "", body, ""])
    return "\n".join(lines)


def package():
    OUT.mkdir(parents=True, exist_ok=True)
    # The desktop project owns the RID. Passing -r to restore also changes the portable Core graph.
    dotnet("restore", "WPFLLM.csproj", "--locked-mode", "--configfile", "NuGet.config", "-p:SelfContained=true")
    with TemporaryDirectory(prefix="wpfllm-", dir=OUT) as work:
        stage = Path(work) / "publish"
        dotnet("publish", "WPFLLM.csproj", "-c", "Release", "--self-contained", "true", "--no-restore",
               "-p:DebugType=none", "-p:DebugSymbols=false", "-p:UseSharedCompilation=false",
               "-m:3", "-nodeReuse:false", "-o", str(stage))
        zip_path = Path(work) / NAME
        with ZipFile(zip_path, "w", ZIP_DEFLATED, compresslevel=6) as archive:
            for file in sorted(stage.rglob("*")):
                if not file.is_file() or file.suffix.lower() in {".pdb", ".lib", ".exp", ".xml"}:
                    continue
                relative = file.relative_to(stage).as_posix()
                if file.is_symlink() or file.suffix.lower() not in {".exe", ".dll", ".json", ".dat", ".txt"}:
                    raise RuntimeError(f"Unexpected publish output {relative}")
                if file.suffix.lower() == ".json" and relative not in REQUIRED:
                    raise RuntimeError(f"Unexpected configuration file {relative}")
                archive.write(file, relative)
            archive.write(ROOT / "LICENSE", "LICENSE.txt")
            archive.write(SCRIPT / "START-HERE.txt", "START-HERE.txt")
            archive.writestr("THIRD-PARTY-NOTICES.txt", notices(stage))
            archive.writestr("Open demo.cmd", '@echo off\r\nstart "" "%~dp0WPFLLM.exe" --demo\r\n')
        with ZipFile(zip_path) as archive:
            missing = REQUIRED.difference(archive.namelist())
            if missing or archive.testzip() is not None:
                raise RuntimeError(f"Archive verification failed. Missing files {sorted(missing)}")
            if len(set(s.casefold() for s in archive.namelist())) != len(archive.namelist()):
                raise RuntimeError("Duplicate archive entry")
            if archive.read("WPFLLM.exe")[:2] != b"MZ":
                raise RuntimeError("Expected Windows app host")
        with zip_path.open("rb") as stream:
            checksum = file_digest(stream, "sha256").hexdigest()
        manifest = Path(work) / "SHA256SUMS.txt"
        manifest.write_text(f"{checksum}  {NAME}\n", encoding="ascii", newline="\n")
        zip_path.replace(OUT / NAME)
        manifest.replace(OUT / manifest.name)
    print(f"{NAME}   {(OUT / NAME).stat().st_size} bytes\nSHA-256   {checksum}")


if __name__ == "__main__":
    package()
