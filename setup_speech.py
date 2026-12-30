# User-facing text must use translation keys only, including English. Edit language resources first.
"""Optional per-user speech installation. Source and model caches never enter Git."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import urllib.request
import zipfile

CORE = "chatterbox,he-pronunciation,whisper,hebrew-turbo"
EXTRA = {"espeech", "qwen", "cosyvoice", "enhance", "hebrew-full"}
HERE = Path(__file__).resolve().parent
MANIFEST = HERE / "speech_source_manifest.json"
LABELS = {}
_LANG = next((l for l in ("ru","he","ar") if "--language" in sys.argv and sys.argv[sys.argv.index("--language")+1:sys.argv.index("--language")+2]==[l]),"en")
for _line in (HERE / "languages.txt").read_text(encoding="utf-8-sig").splitlines():
    if _line and not _line.startswith("#"):
        _key, _en, _ru = _line.split("|")
        LABELS[_key] = _ru if _LANG == "ru" else _en
if _LANG in ("he","ar"):
    for _line in (HERE / f"languages.{_LANG}.txt").read_text(encoding="utf-8-sig").splitlines():
        _key, _, _own = _line.partition("|")
        if _key in LABELS and _own: LABELS[_key] = _own


def tr(key, *values):
    return LABELS[key].format(*values)



def user_root():
    return Path(os.environ["LOCALAPPDATA"]) / "HeyYak"


def read_root(explicit=None):
    pointer = user_root() / "speech-location.json"
    previous = json.loads(pointer.read_text(encoding="utf-8-sig")) if pointer.exists() else {}
    root = Path(explicit or previous.get("root") or str(user_root() / "Speech"))
    if not root.is_absolute() or str(root).startswith("\\\\"):
        raise ValueError(tr("speech.install.path_absolute"))
    root = root.resolve()
    if root == Path(root.anchor):
        raise ValueError(tr("speech.install.path_dedicated"))
    if root.is_relative_to(HERE) or any((ancestor/".git").exists() for ancestor in (root,*root.parents)):
        raise ValueError(tr("speech.install.path_git"))
    if explicit and previous.get("root") and Path(previous["root"]).resolve() != root:
        raise ValueError(tr("speech.install.path_existing"))
    return root


def atomic_json(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(mode="w", encoding="utf-8", dir=path.parent, delete=False) as f:
        json.dump(value, f, indent=2, ensure_ascii=False)
        tmp = Path(f.name)
    try:
        os.replace(tmp, path)
    finally:
        tmp.unlink(missing_ok=True)


def git_blob(data):
    return hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest()


def source(root):
    manifest = json.loads(MANIFEST.read_text(encoding="utf-8"))
    app = root / "engine"
    files = manifest["files"]
    def matches(path, entry):
        return path.is_file() and path.stat().st_size == entry["size"] and git_blob(path.read_bytes()) == entry["sha"]
    if all(matches(app / name, entry) for name, entry in files.items()):
        print(tr("speech.install.reuse"), flush=True)
        return app, manifest["commit"]
    root.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="source-", dir=root) as scratch:
        archive = Path(scratch) / "source.zip"
        url = "https://codeload.github.com/" + manifest["repository"] + "/zip/" + manifest["commit"]
        print(tr("speech.install.download"), flush=True)
        req = urllib.request.Request(url, headers={"User-Agent": "HeyYak-Speech-Setup"})
        with urllib.request.urlopen(req, timeout=90) as response, archive.open("wb") as out:
            remaining = 150 * 1024 * 1024
            while chunk := response.read(1024 * 1024):
                remaining -= len(chunk)
                if remaining < 0:
                    raise ValueError(tr("speech.install.archive_limit"))
                out.write(chunk)
        with zipfile.ZipFile(archive) as z:
            # Resolve only the exact tracked paths in the manifest, never extract arbitrary ZIP paths.
            members = {"/".join(item.filename.split("/")[1:]): item for item in z.infolist() if "/" in item.filename}
            for name, entry in files.items():
                item = members.get(name)
                if item is None or item.file_size != entry["size"]:
                    raise ValueError(tr("speech.install.source_missing", name))
                data = z.read(item)
                if git_blob(data) != entry["sha"]:
                    raise ValueError(tr("speech.install.source_hash", name))
                staged = Path(scratch) / "verified" / name
                staged.parent.mkdir(parents=True, exist_ok=True)
                staged.write_bytes(data)
            for name, entry in files.items():
                path = app / name
                if not matches(path, entry):
                    path.parent.mkdir(parents=True, exist_ok=True)
                    os.replace(Path(scratch) / "verified" / name, path)
    return app, manifest["commit"]


def main():
    p = argparse.ArgumentParser(description=tr("speech.install.description"))
    p.add_argument("--language", choices=["en","ru","he","ar"], default=_LANG)
    p.add_argument("--root", help=tr("speech.install.root_help"))
    p.add_argument("--compute", choices=["cpu","cuda"], default="cpu")
    p.add_argument("--extra", action="append", choices=sorted(EXTRA), default=[])
    p.add_argument("--public-voices", action="store_true", help=tr("speech.install.voices_help"))
    p.add_argument("--speech", action="store_true")
    p.add_argument("--dubbing", action="store_true")
    args = p.parse_args()
    if os.name != "nt" or sys.version_info[:2] != (3, 12) or not importlib.util.find_spec("venv") or not importlib.util.find_spec("ensurepip"):
        raise SystemExit(tr("speech.install.python"))
    root = read_root(args.root)
    root.mkdir(parents=True, exist_ok=True)
    # Conservative headroom for packages/staging; Ember installer checks each transfer too.
    if shutil.disk_usage(root).free < 4 * 1024**3:
        raise SystemExit(tr("speech.install.space"))
    app, commit = source(root)
    voice = app / ".tools" / "voice"
    selected = set(CORE.split(",")) if not (args.speech or args.dubbing) else set()
    if args.speech:selected.update(("chatterbox","he-pronunciation"))
    if args.dubbing:selected.update(("whisper","hebrew-turbo"))
    selected.update(args.extra)
    models = ",".join(sorted(selected))
    env = os.environ.copy()
    # Do not inherit another application's paths or credentials.
    for name in list(env):
        if name.startswith(("EMBER_", "HF_", "PIP_")) or name in ("PYTHONPATH","PYTHONHOME","TORCH_HOME","XDG_CACHE_HOME"):
            env.pop(name, None)
    command = [sys.executable, str(app / "scripts" / "online_setup.py"),
               "--components", "audio,dubbing" if args.dubbing or not args.speech else "audio", "--models", models, "--compute", args.compute,
               "--packs", "voices-he,voices-ru,voices-en" if args.public_voices else "none",
               "--resource-mode", "low"]
    print(tr("speech.install.provision", str(root)), flush=True)
    subprocess.run(command, cwd=app, env=env, check=True)
    report = json.loads((app / ".tools" / "setup" / "online-install.json").read_text(encoding="utf-8"))
    required = {"shared-audio"}
    if "chatterbox" in selected:required.add("model-chatterbox")
    if "he-pronunciation" in selected:required.add("model-he-pronunciation")
    if "whisper" in selected:required.add("model-whisper")
    if "hebrew-turbo" in selected:required.update(("dubbing","model-hebrew-turbo"))
    if not required <= set(report.get("completed", [])):
        raise SystemExit(tr("speech.install.incomplete"))
    if report.get("failed"):
        raise SystemExit(tr("speech.install.failed", ", ".join(report["failed"])))
    python = voice / "venv" / "Scripts" / "python.exe"
    turbo = voice / "models" / "ivrit-large-v3-turbo"
    if not python.is_file() or "hebrew-turbo" in selected and not (turbo / "model.bin").is_file():
        raise SystemExit(tr("speech.install.runtime_missing"))
    # Local activation references this installation, not any original Ember directory.
    if "hebrew-turbo" in selected or "hebrew-full" in selected:
        he = voice / "hebrew-asr.json"
        full = voice / "models" / "ivrit-large-v3"
        chosen, repo, revision = (full, "ivrit-ai/whisper-large-v3-ct2", "e9ed4a4a98d761b0f617d668303de2c514236c66") if "hebrew-full" in args.extra and (full/"model.bin").is_file() else (turbo, "ivrit-ai/whisper-large-v3-turbo-ct2", "72ad623a37947395efcc3933132353790e5a12f5")
        atomic_json(he, {"repository": repo, "revision": revision, "path": str(chosen)})
    atomic_json(root / "ready.json", {"schema": 1, "source_commit": commit, "models": models.split(","), "runtime_verified": False})
    atomic_json(user_root() / "speech-location.json", {"mode":"owned","root": str(root)})
    print(tr("speech.install.done"), flush=True)


if __name__ == "__main__":
    main()
