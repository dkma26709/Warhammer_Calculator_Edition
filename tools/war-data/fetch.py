"""Convert the WAR army data from warhammer-armies-revamped into Warhammer/wwwroot/data/war/.

The data is not committed: this script downloads the upstream repo at the commit in
tools/war-data/pin (or at --ref) and takes its army books, src/<slug>.json, and the
rulebook's src/core-rules.json, as upstream has them, keeping them in
tools/war-data/.cache/source/<commit>/, so a re-convert needs no download. war_layout, beside
this script, reads the books, converts them into this app's files and checks them; a failed
check aborts with the data folder unchanged. core-rules.json is copied as upstream has it,
byte for byte, once it holds exactly its seven sections. The files then replace every file of
the data folder. The script records the commit and the fingerprint of the converter and of
this script in tools/war-data/.exported, which the build checks, removing that stamp before
it touches the data folder and writing it once the folder is complete, so a copy cut short
has no stamp; it does nothing when the data is already that commit's, converted by this
converter. Local builds, test.yml and the Docker image all run it.

    python tools/war-data/fetch.py                  # the pin
    python tools/war-data/fetch.py --ref <ref>      # a branch, tag or full commit SHA
    python tools/war-data/fetch.py --out DIR        # into DIR only: no stamp, no up-to-date check
    python tools/war-data/fetch.py --report         # and print what the app gets of each army
"""
from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import urllib.error
import urllib.request
from pathlib import Path, PurePosixPath

import war_layout
from war_layout.checks import print_layout_report

HERE = Path(__file__).resolve().parent
DATA_DIR = HERE.parent.parent / "Warhammer" / "wwwroot" / "data" / "war"
PIN_FILE = HERE / "pin"
STAMP_FILE = HERE / ".exported"
CACHE_DIR = HERE / ".cache"
SOURCE_CACHE = CACHE_DIR / "source"

UPSTREAM = "Anders1222/warhammer-armies-revamped"
# The rulebook's data, copied as upstream has it: src/core-rules.json there, this name here.
CORE_RULES = "core-rules.json"
# Its top level, as upstream's template.typ holds it: exactly these seven sections.
CORE_RULES_SECTIONS = {"special-rules", "magic-items", "spells", "troop-types", "weapons",
                       "rolls", "composition"}


class FetchError(Exception):
    pass


def say(message: str) -> None:
    print(f"fetch: {message}", flush=True)


def download(url: str, dest: Path) -> None:
    try:
        with urllib.request.urlopen(url, timeout=60) as response, dest.open("wb") as f:
            shutil.copyfileobj(response, f)
    except urllib.error.HTTPError as e:
        raise FetchError(f"downloading {url}: HTTP {e.code} {e.reason}") from e
    except urllib.error.URLError as e:
        raise FetchError(f"downloading {url}: {e.reason}") from e


def read_pin() -> str:
    pin = PIN_FILE.read_text(encoding="utf-8").strip()
    if not re.fullmatch(r"[0-9a-f]{40}", pin):
        raise FetchError(f"{PIN_FILE} must hold one full commit SHA, not {pin!r}")
    return pin


def resolve_ref(ref: str) -> str:
    """The commit a branch, tag or full SHA of the upstream repo names."""
    if re.fullmatch(r"[0-9a-fA-F]{40}", ref):
        return ref.lower()
    git = shutil.which("git")
    if git is None:
        raise FetchError(f"resolving --ref {ref} needs git on PATH; or pass a full commit SHA")
    url = f"https://github.com/{UPSTREAM}.git"
    # No credential prompt: a missing ref or repo must fail, not wait for input.
    result = subprocess.run([git, "ls-remote", url], capture_output=True, text=True,
                            env={**os.environ, "GIT_TERMINAL_PROMPT": "0"})
    if result.returncode != 0:
        lines = result.stderr.strip().splitlines()
        raise FetchError(f"git ls-remote {url}: {lines[-1] if lines else 'failed'}")
    refs = {}
    for line in result.stdout.splitlines():
        sha, _, name = line.partition("\t")
        refs[name] = sha
    for name in (f"refs/heads/{ref}", f"refs/tags/{ref}^{{}}", f"refs/tags/{ref}"):
        if name in refs:
            return refs[name]
    raise FetchError(f"{ref} is not a branch or tag of {UPSTREAM}; "
                     "pass a branch, a tag or a full commit SHA")


def read_stamp() -> list[str] | None:
    """The stamp's tokens, commit, source and the converter's fingerprint, if recorded."""
    if not STAMP_FILE.is_file():
        return None
    return STAMP_FILE.read_text(encoding="utf-8").split()


def is_up_to_date(commit: str, fingerprint: str) -> bool:
    """The data folder holds commit's data, converted by this converter. The data depends on
    those alone, so whether the commit was asked for as the pin or as a ref does not matter."""
    stamp = read_stamp()
    return (stamp is not None and len(stamp) == 3 and stamp[0] == commit
            and stamp[2] == fingerprint and (DATA_DIR / "manifest.json").is_file()
            and (DATA_DIR / CORE_RULES).is_file())


def write_stamp(commit: str, source: str, fingerprint: str) -> None:
    STAMP_FILE.write_text(f"{commit} {source} {fingerprint}\n", encoding="utf-8", newline="\n")


def replace_folder(target: Path, converted: Path) -> None:
    """Make target hold the converted files and nothing else."""
    target.mkdir(parents=True, exist_ok=True)
    # Deepest first, so a folder is empty by the time it is reached.
    for path in sorted(target.rglob("*"), reverse=True):
        if path.is_dir():
            if not any(path.iterdir()):
                path.rmdir()
        else:
            path.unlink()
    shutil.copytree(converted, target, dirs_exist_ok=True)


def check_core_rules(data: bytes) -> None:
    """Fail unless data is a JSON object holding exactly the rulebook's seven sections."""
    try:
        rules = json.loads(data.decode("utf-8"))
    except (UnicodeDecodeError, ValueError) as e:
        raise FetchError(f"{CORE_RULES} is not valid JSON: {e}") from e
    if not isinstance(rules, dict) or set(rules) != CORE_RULES_SECTIONS:
        found = sorted(rules) if isinstance(rules, dict) else type(rules).__name__
        raise FetchError(f"{CORE_RULES} must hold exactly the sections "
                         f"{sorted(CORE_RULES_SECTIONS)}, not {found}")


def load_books(files: dict[str, bytes]) -> dict[str, dict]:
    """The army books, parsed and keyed by slug: every src/*.json but core-rules.json."""
    books = {}
    for name, data in sorted(files.items()):
        if name == CORE_RULES:
            continue
        try:
            books[name.removesuffix(".json")] = json.loads(data.decode("utf-8"))
        except (UnicodeDecodeError, ValueError) as e:
            raise FetchError(f"src/{name} is not valid JSON: {e}") from e
    if not books:
        raise FetchError("upstream's src/ holds no army book")
    return books


def cached_source(commit: str) -> dict[str, bytes] | None:
    """The src/*.json files cached for commit, or None unless they are there and load."""
    folder = SOURCE_CACHE / commit
    if not (folder / CORE_RULES).is_file():
        return None
    try:
        files = {p.name: p.read_bytes() for p in folder.glob("*.json")}
        check_core_rules(files[CORE_RULES])
        load_books(files)
    except (OSError, FetchError) as e:
        say(f"ignoring the cache: {e}")
        return None
    say(f"using the cached src/ of {commit[:7]}")
    return files


def cache_source(commit: str, files: dict[str, bytes]) -> None:
    """Keep files as commit's src/, the only commit cached."""
    SOURCE_CACHE.mkdir(parents=True, exist_ok=True)
    partial = SOURCE_CACHE / f"{commit}.partial"
    shutil.rmtree(partial, ignore_errors=True)
    partial.mkdir()
    for name, data in files.items():
        (partial / name).write_bytes(data)
    # Renamed into place only when complete, so a broken copy is never read as the real one.
    shutil.rmtree(SOURCE_CACHE / commit, ignore_errors=True)
    os.replace(partial, SOURCE_CACHE / commit)
    for path in SOURCE_CACHE.iterdir():
        if path.name != commit:
            if path.is_dir():
                shutil.rmtree(path)
            else:
                path.unlink()


PLAIN_NAME = re.compile(r"[A-Za-z0-9][A-Za-z0-9._-]*\.json")


def download_source(commit: str) -> dict[str, bytes]:
    """commit's src/*.json, from GitHub's tarball of it, cached on the way."""
    # A temporary folder outside any git repository, removed even on failure.
    work = Path(tempfile.mkdtemp(prefix="war-data-"))
    try:
        say(f"downloading {UPSTREAM} at {commit[:7]}")
        tarball = work / "source.tar.gz"
        download(f"https://codeload.github.com/{UPSTREAM}/tar.gz/{commit}", tarball)
        files: dict[str, bytes] = {}
        tops = set()
        # Read in place, never extracted: only the files directly in src/.
        with tarfile.open(tarball, "r:gz") as tar:
            for member in tar:
                parts = PurePosixPath(member.name).parts
                if parts:
                    tops.add(parts[0])
                if (len(parts) == 3 and parts[1] == "src" and parts[2].endswith(".json")
                        and member.isfile()):
                    # The name becomes a path in the cache: a plain file name only, never a
                    # backslash, a drive or "..", which Windows would read as a way out of it.
                    if not PLAIN_NAME.fullmatch(parts[2]):
                        raise FetchError(f"the upstream tarball holds src/{parts[2]!r}, "
                                         "not a plain file name")
                    f = tar.extractfile(member)
                    if f is None:
                        raise FetchError(f"the upstream tarball cannot read {member.name}")
                    files[parts[2]] = f.read()
        if len(tops) != 1:
            raise FetchError("the upstream tarball does not hold exactly one top-level folder")
        if CORE_RULES not in files:
            raise FetchError(f"the upstream tarball has no src/{CORE_RULES}")
        check_core_rules(files[CORE_RULES])
        load_books(files)
        cache_source(commit, files)
        return files
    finally:
        shutil.rmtree(work, ignore_errors=True)


def convert(files: dict[str, bytes], target: Path, report: bool, *, stamped: bool) -> None:
    """Convert the army books into target beside core-rules.json; a failed check leaves it
    untouched, stamp and all. `stamped`: target is the data folder the stamp vouches for, so
    the stamp is removed just before the folder is replaced; the caller writes the new one."""
    rules = files[CORE_RULES]
    check_core_rules(rules)
    try:
        converted, failures, layout_report = war_layout.convert(load_books(files))
    except war_layout.SourceError as e:
        raise FetchError(f"reading the army books: {e}; {target} is unchanged") from e
    if failures:
        for failure in failures:
            print(f"fetch: check: {failure}", file=sys.stderr, flush=True)
        raise FetchError(f"the converted data failed {len(failures)} check(s); "
                         f"{target} is unchanged")
    # A temporary folder outside any git repository, removed even on failure.
    work = Path(tempfile.mkdtemp(prefix="war-data-"))
    try:
        for rel, value in converted.items():
            war_layout.write_json(work / rel, value)
        (work / CORE_RULES).write_bytes(rules)
        if stamped:
            # No stamp while the folder is replaced: a copy cut short is vouched for by none.
            STAMP_FILE.unlink(missing_ok=True)
        replace_folder(target, work)
    finally:
        shutil.rmtree(work, ignore_errors=True)
    if report:
        print_layout_report(layout_report, len(converted))
    say(f"wrote {len(converted) + 1} files into {target}, check: ok")


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__,
                                 formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--ref", help="convert this warhammer-armies-revamped branch, tag or full "
                                  "commit SHA instead of the pin")
    ap.add_argument("--force", action="store_true",
                    help="convert even when the data is already at that commit")
    ap.add_argument("--out", type=Path, metavar="DIR",
                    help="convert into DIR only, leaving the app's data folder and the stamp "
                         "alone")
    ap.add_argument("--report", action="store_true",
                    help="after a conversion, print what the app gets of each army")
    args = ap.parse_args()

    # The conversion clears the folder it writes, so --out only takes a new or empty one.
    if args.out is not None and args.out.exists() and any(args.out.iterdir()):
        raise FetchError(f"--out {args.out} is not empty; name a new or empty folder")
    commit = resolve_ref(args.ref) if args.ref else read_pin()
    source = f"ref:{args.ref}" if args.ref else "pin"
    fingerprint = war_layout.fingerprint()
    if args.out is None and not args.force and is_up_to_date(commit, fingerprint):
        # Same data; only the label of what was asked for may change (say, the pin after --ref).
        write_stamp(commit, source, fingerprint)
        say(f"WAR data up to date at {commit[:7]}")
        return

    files = cached_source(commit) or download_source(commit)
    convert(files, args.out or DATA_DIR, args.report, stamped=args.out is None)
    if args.out is None:
        # Last, once the data folder is complete: convert removed the old stamp just before
        # replacing the folder, so a copy cut short is vouched for by none.
        write_stamp(commit, source, fingerprint)


if __name__ == "__main__":
    # Names in the data are not all in the console's code page; never fail on printing one.
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(errors="backslashreplace")
    try:
        main()
    except (FetchError, OSError, tarfile.TarError) as e:
        sys.exit(f"fetch: {e}")
