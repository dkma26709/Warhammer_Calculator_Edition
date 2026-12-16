"""The WAR army books as this app's data folder: the converter and the checks it must pass.

source.py reads warhammer-armies-revamped's army books, its src/<slug>.json, into the
record builder.py maps onto the files of Warhammer/wwwroot/data/war/, and checks.py holds
those files to that record and to builder.schema.json. docs/war-faction-files.md describes
the mapping. fetch.py runs all three on every conversion.
"""
from __future__ import annotations

import hashlib
import json
from pathlib import Path

from . import builder, source
from .checks import check_layout
from .source import SourceError

HERE = Path(__file__).resolve().parent
# The scripts beside this package that also decide what reaches the data folder, and so belong
# in the fingerprint; Warhammer.csproj's WarLayoutFile items list the same files.
SCRIPTS = ("fetch.py",)


def convert(books: dict[str, dict]) -> tuple[dict[str, object], list[str], dict]:
    """The files for the army books, each src/<slug>.json parsed and keyed by its slug
    (relative path -> JSON value), the checks' failures and their report."""
    data = source.read(books)
    files = builder.layout(data)
    failures: list[str] = []
    report = check_layout(data, files, failures.append)
    return files, failures, report


def write_json(path: Path, value) -> None:
    """One file: UTF-8, LF line endings, indent=1, non-ASCII kept."""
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
