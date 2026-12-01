"""Release checks for Bavi Scene Backup: nothing sensitive, only the listed files ship, the credits are there.

    python -I .github/scripts/release_checks.py [ROOT] [--private-term TEXT ...]
    python -I .github/scripts/release_checks.py ROOT --stage DEST
    python -I .github/scripts/release_checks.py ROOT --check-archive FILE [--check-archive FILE]

ROOT is the repository (default: two folders above this script). Run by the maintainer's export before every commit
(with the maintainer's own private terms, which never appear in this file) and by GitHub on every push and before
every release (.github/workflows/checks.yml, release.yml). Adapted from Rappyr/Bavi-Geometry-Tools' checks, without
the parts about its native DLL. Exit code 0: all checks passed.

| Check | Stops on |
|---|---|
| Secrets | Access tokens and keys (GitHub, OpenAI and Anthropic style, AWS, Google, Slack), private key blocks |
| Files that hold secrets | .env, *.pem, *.key, *.pfx, *.p12, id_rsa, credentials*.json, settings.local.json |
| This machine's folders | A Windows user folder or a home folder in a text file |
| E-mail addresses | Any address but GitHub's no-reply ones |
| Private terms | Each --private-term (or the BAVI_PRIVATE_TERMS environment variable, one per line), anywhere |
| What ships | Only .github/package-files.txt's "ship" items, each file with its .meta; nothing unlisted at the root |
| Credits | The licence the same in package.json, LICENSE.md and the README; the AI assistance credited |
"""
import argparse
import fnmatch
import json
import os
import re
import shutil
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
PACKAGE_FILES = os.path.join(HERE, "..", "package-files.txt")
PACKAGE_PREFIX = "Packages/com.bavi.scenebackup/"

TEXT_EXT = {".cs", ".md", ".json", ".py", ".asmdef", ".txt", ".yml", ".yaml", ".meta", ".ps1", ".html", ".js", ".css"}
SKIP_DIRS = {".git", "__pycache__"}
SELF = os.path.join(".github", "scripts", "release_checks.py")

SECRETS = [
    ("a GitHub token", re.compile(r"\b(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{40,})")),
    ("an API key (sk-...)", re.compile(r"\bsk-(?:ant-|proj-)?[A-Za-z0-9_\-]{24,}")),
    ("an AWS access key", re.compile(r"\bAKIA[0-9A-Z]{16}\b")),
    ("a Google API key", re.compile(r"\bAIza[0-9A-Za-z_\-]{35}\b")),
    ("a Slack token", re.compile(r"\bxox[abprs]-[A-Za-z0-9\-]{10,}")),
    ("a private key", re.compile(r"-----BEGIN (?:RSA |EC |OPENSSH |DSA |PGP )?PRIVATE KEY")),
]
SECRET_FILES = re.compile(r"(?i)^(?:\.env(?:\..*)?|.*\.(?:pem|key|pfx|p12|keystore)|id_rsa.*|id_ed25519.*|credentials.*\.json|settings\.local\.json)$")
LOCAL_PATHS = re.compile(r"(?i)(?:\b[A-Z]:[\\/]+Users[\\/]|/(?:c|home|Users)/[A-Za-z0-9_.\-]+/)")
EMAIL = re.compile(r"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")
EMAIL_OK = re.compile(r"(?i)(?:@users\.noreply\.github\.com$|^noreply@|^git@github\.com$|@example\.(?:com|org)$)")


def files(root):
    for base, dirs, names in os.walk(root):
        dirs[:] = [d for d in dirs if d not in SKIP_DIRS]
        for n in names:
            full = os.path.join(base, n)
            yield os.path.relpath(full, root), full


def read_text(full):
    try:
        with open(full, "r", encoding="utf-8") as f:
            return f.read()
    except (UnicodeDecodeError, OSError):
        return None


def check_files(root, private_terms):
    problems = []
    terms = [t for t in private_terms if t.strip()]
    for rel, full in files(root):
        name = os.path.basename(rel)
        ext = os.path.splitext(name)[1].lower()
        if SECRET_FILES.match(name):
            problems.append(f"{rel}: a file of a kind that holds secrets")
        if ext not in TEXT_EXT and name not in {"LICENSE", "README", ".gitattributes", ".gitignore"}:
            continue
        text = read_text(full)
        if text is None:
            continue
        lowered = text.lower()
        for t in terms:
            if t.lower() in lowered:
                problems.append(f"{rel}: contains a private term")
        for what, rx in SECRETS:
            m = rx.search(text)
            if m:
                problems.append(f"{rel}:{text.count(chr(10), 0, m.start()) + 1}: {what}")
        if rel == SELF:
            continue
        m = LOCAL_PATHS.search(text)
        if m:
            problems.append(f"{rel}:{text.count(chr(10), 0, m.start()) + 1}: names a folder on the maintainer's machine ({m.group(0)})")
        for m in EMAIL.finditer(text):
            addr = m.group(0).rstrip(".")
            if not EMAIL_OK.search(addr) and not re.match(r"^\d", addr):
                problems.append(f"{rel}:{text.count(chr(10), 0, m.start()) + 1}: an e-mail address ({addr})")
    return problems


def check_credits(root):
    problems = []
    readme = read_text(os.path.join(root, "README.md")) or ""
    licence = read_text(os.path.join(root, "LICENSE.md")) or ""
    try:
        with open(os.path.join(root, "package.json"), encoding="utf-8") as f:
            package = json.load(f)
    except (OSError, ValueError):
        return ["package.json: missing or not JSON"]
    if package.get("license") != "GPL-3.0-or-later":
        problems.append(f"package.json: license is {package.get('license')!r}, not GPL-3.0-or-later")
    if "GNU GENERAL PUBLIC LICENSE" not in licence or "Version 3" not in licence:
        problems.append("LICENSE.md: not the GNU GPL version 3")
    if "GPL-3.0" not in readme:
        problems.append("README.md: does not name the licence (GPL-3.0-or-later)")
    if not re.search(r"(?i)generated with AI", readme):
        problems.append("README.md: does not credit the AI assistance")
    return problems


def read_package_files(path=PACKAGE_FILES):
    ship, keep = {}, set()
    with open(path, encoding="utf-8") as f:
        for number, line in enumerate(f, 1):
            parts = line.split("#", 1)[0].split()
            if not parts:
                continue
            if parts[0] not in ("ship", "keep") or len(parts) < 2:
                raise SystemExit(f"package-files.txt:{number}: expected 'ship <path> [patterns]' or 'keep <path>'")
            name = parts[1].rstrip("/")
            if parts[0] == "ship":
                ship[name] = parts[2:]
            else:
                keep.add(name)
    return ship, keep


def shipped(rel, is_dir, ship):
    top, _, inner = rel.partition("/")
    if top not in ship:
        return False
    if not inner:
        return True
    patterns = ship[top]
    if not patterns:
        return False
    if is_dir:
        return True
    name = inner.rsplit("/", 1)[-1]
    return any(fnmatch.fnmatchcase(inner if "/" in p else name, p) for p in patterns)


def check_package(names, ship):
    """names: every path of the package as it ships, '/' separators, folders ending in '/'."""
    problems = []
    for n in sorted(names):
        rel = n.rstrip("/")
        is_dir = n.endswith("/")
        if rel.endswith(".meta"):
            base = rel[:-5]
            if base not in names and base + "/" not in names:
                problems.append(f"{rel}: a .meta without its file or folder")
                continue
            rel, is_dir = base, base + "/" in names
        elif rel + ".meta" not in names:
            problems.append(f"{rel}: no .meta (Unity would give it a new GUID on every install)")
        if not shipped(rel, is_dir, ship):
            problems.append(f"{n}: not on the ship list (.github/package-files.txt)")
    return problems


def stage(root, dest=None):
    ship, keep = read_package_files()
    problems, names = [], set()
    for entry in sorted(os.listdir(root)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in ship and base not in keep:
            problems.append(f"{entry}: at the repository's root, but neither 'ship' nor 'keep' in .github/package-files.txt")
    for top in ship:
        full = os.path.join(root, top)
        if not os.path.exists(full):
            problems.append(f"{top}: on the ship list, but not in the repository")
            continue
        found = [top + ("/" if os.path.isdir(full) else "")]
        if os.path.exists(full + ".meta"):
            found.append(top + ".meta")
        for d, dirs, files_ in os.walk(full):
            for x in dirs:
                found.append(os.path.relpath(os.path.join(d, x), root).replace(os.sep, "/") + "/")
            for x in files_:
                found.append(os.path.relpath(os.path.join(d, x), root).replace(os.sep, "/"))
        names.update(found)
    problems += check_package(names, ship)
    if problems or dest is None:
        return problems, names
    if os.path.exists(dest) and os.listdir(dest):
        return [f"{dest}: not empty"], names
    for n in sorted(names):
        target = os.path.join(dest, n.rstrip("/"))
        if n.endswith("/"):
            os.makedirs(target, exist_ok=True)
        else:
            os.makedirs(os.path.dirname(target), exist_ok=True)
            shutil.copy2(os.path.join(root, n), target)
    return [], names


def archive_names(path, prefix=PACKAGE_PREFIX):
    """The paths inside a built VPM zip or .unitypackage, in check_package's form."""
    if path.endswith(".unitypackage"):
        import tarfile
        names = set()
        with tarfile.open(path, "r:gz") as tar:
            members = {m.name for m in tar.getmembers()}
            for m in tar.getmembers():
                if m.name.endswith("/pathname"):
                    guid = m.name.rsplit("/", 1)[0]
                    p = tar.extractfile(m).read().decode("utf-8").splitlines()[0]
                    p = p[len(prefix):] if p.startswith(prefix) else "(outside the package) " + p
                    names.add(p if guid + "/asset" in members else p + "/")
                    names.add(p + ".meta")
        return names
    import zipfile
    with zipfile.ZipFile(path) as z:
        return {n[2:] if n.startswith("./") else n for n in z.namelist()}


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("root", nargs="?", default=DEFAULT_ROOT)
    ap.add_argument("--stage", metavar="DEST", help="copy what ships (package-files.txt) to DEST, after checking it, and stop")
    ap.add_argument("--check-archive", metavar="FILE", action="append", default=[],
                    help="check a built VPM zip or .unitypackage against package-files.txt, and stop")
    ap.add_argument("--private-term", action="append", default=[])
    a = ap.parse_args()
    if a.stage or a.check_archive:
        problems = []
        if a.stage:
            problems += stage(a.root, a.stage)[0]
        ship, _ = read_package_files()
        for f in a.check_archive:
            problems += [f"{os.path.basename(f)}: {p}" for p in check_package(archive_names(f), ship)]
        for p in problems:
            print("  " + p)
        print(f"Package: {len(problems)} problem(s)" if problems else "Package: only the files on the ship list.")
        return 1 if problems else 0
    terms = list(a.private_term) + [t for t in os.environ.get("BAVI_PRIVATE_TERMS", "").splitlines()]
    problems = check_files(a.root, terms) + check_credits(a.root) + stage(a.root)[0]
    if problems:
        print(f"Release checks: {len(problems)} problem(s)")
        for p in problems:
            print("  " + p)
        return 1
    print("Release checks: nothing sensitive found; only the listed files ship; the credits are there.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
