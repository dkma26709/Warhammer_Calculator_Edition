"""The WAR bundle as this app's data folder: the converter and the checks it must pass.

builder.py maps warhammer-armies-revamped's formatVersion 2 bundle onto the files of
Warhammer/wwwroot/data/war/, and checks.py holds those files to the bundle and to
builder.schema.json. docs/war-faction-files.md describes the mapping. fetch.py runs both
on every conversion.
"""
from __future__ import annotations

import hashlib
import json
from pathlib import Path

from . import builder
from .checks import check_layout

HERE = Path(__file__).resolve().parent
# The scripts beside this package that also decide what reaches the data folder, and so belong
# in the fingerprint; Warhammer.csproj's WarLayoutFile items list the same files.
SCRIPTS = ("fetch.py", "stub_lfs_images.py")


def convert(bundle: dict) -> tuple[dict[str, object], list[str], dict]:
    """The bundle's files (relative path -> JSON value), the checks' failures and their report."""
    files = builder.layout(bundle)
    failures: list[str] = []
    report = check_layout(bundle, files, failures.append)
    return files, failures, report


def write_json(path: Path, value) -> None:
    """One file, written exactly as warhammer-armies-revamped's export.py writes it."""
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=1), encoding="utf-8",
                    newline="\n")


def fingerprint() -> str:
    """A hash of this package's files and of SCRIPTS, which the stamp records to tell when the
    conversion changed."""
    digest = hashlib.sha256()
    tools = HERE.parent
    package = [p for p in HERE.rglob("*")
               if p.is_file() and "__pycache__" not in p.parts and p.suffix != ".pyc"]
    files = sorted((p.relative_to(tools).as_posix(), p)
                   for p in package + [tools / name for name in SCRIPTS])
    for rel, path in files:
        data = path.read_bytes()
        digest.update(f"{rel}\0{len(data)}\0".encode("utf-8") + data)
    return digest.hexdigest()[:12]
