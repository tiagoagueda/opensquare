#!/usr/bin/env python3
"""Builds a package repository index (index.json, format 1) from a folder of .osmod files.

Usage:
    python Tools/modding/build_index.py <folder> [--name "My packages"] [--base-url https://host/path/] [--pin-keys]
                                        [--homepage id=https://...]
                                        [--attest KEYFILE [--game VERSION] [--ossign "dotnet run --project DotNet/OpenSquare.Sign --"]]
                                        [--verification results.json]

Every <id>-<version>.osmod in <folder> becomes a version of its package. The
fields the game needs before downloading (game range, api, kind, category,
dependencies, conflicts) are copied from each file's manifest.toml; the
SHA-256 and size are computed here. Package name, description and author come
from the newest version, with the name and description in other languages
("translations", #821) from its languages/<code>.po files. Without --base-url the download addresses are the
file names, relative to wherever index.json is served, so the folder can be
uploaded as it is. --pin-keys records the fingerprint of each signed
package's key (signature.toml), so the game refuses a file signed otherwise.

Verification results (#409): --attest KEYFILE runs the game's own check on
every file (`ossign attest FILE KEYFILE`, the .NET verification of this
build) and puts the result, signed with the repository's key, in that
version's "verified" object. --game VERSION makes the results for that game
version (`ossign attest ... --game VERSION`) instead of the one ossign was
built as; the checks are still that build's. The game shows "Verified by <repository>" only to
players who trust that key. --verification FILE instead takes results made
earlier: a JSON object mapping each file name to the "verified" object
`ossign attest` printed for it. Results are checked for shape and size here
too; the game checks the signature.

Packages come from anyone, so nothing in them is trusted (#1072): manifest.toml
and signature.toml are read only up to 1 MB and .po files up to 2 MB however
the archive describes them; the fields copied into the index must have the
types the game reads, with names and authors clipped to 200 characters,
descriptions to 4000, and at most 256 dependencies or conflicts, as the game
clips them. A file that breaks any of this, or fails in any other way, is
skipped with a message and the rest are indexed. An index larger than the
16 MB the game downloads is not written, and the run fails.

The format is described in docs/MODDING.md ("Repositories"). Writes
<folder>/index.json. Python 3.11 or later (tomllib).
"""

import argparse
import hashlib
import json
import pathlib
import re
import shlex
import subprocess
import sys
import tomllib
import zipfile


def po_entries(text):
    """The translated, non-fuzzy msgid -> msgstr pairs of a gettext file (singular entries without context)."""
    entries, cur, field = {}, {}, None

    def finish():
        if "fuzzy" not in cur.get("flags", "") and cur.get("msgid") and cur.get("msgstr") and "msgctxt" not in cur and "msgid_plural" not in cur:
            entries[cur["msgid"]] = cur["msgstr"]

    def unquote(s):
        s = s.strip()
        if len(s) < 2 or s[0] != '"' or s[-1] != '"':
            return ""
        out, i, body = [], 0, s[1:-1]
        while i < len(body):
            c = body[i]
            if c == "\\" and i + 1 < len(body):
                i += 1
                out.append({"n": "\n", "t": "\t"}.get(body[i], body[i]))
            else:
                out.append(c)
            i += 1
        return "".join(out)

    for raw in text.splitlines():
        line = raw.strip()
        word, _, rest = line.partition(" ")
        if line.startswith("#,") or word in ("msgctxt", "msgid"):
            if "msgstr" in cur:
                finish()
                cur = {}
            if line.startswith("#,"):
                cur["flags"] = cur.get("flags", "") + line
                field = None
                continue
        if not line or line.startswith("#"):
            continue
        if word in ("msgctxt", "msgid", "msgid_plural", "msgstr", "msgstr[0]"):
            field = "msgstr" if word == "msgstr[0]" else word
            cur[field] = unquote(rest)
        elif line.startswith('"') and field:
            cur[field] = cur.get(field, "") + unquote(line)
    finish()
    return entries


LANGUAGE_CODE = re.compile(r"^[A-Za-z]{2,3}([-_][A-Za-z0-9]{2,8})*$")


def read_translations(z, manifest):
    """The manifest's name and description in each languages/<code>.po of the package (#821), English left out."""
    out = {}
    for name in sorted(z.namelist()):
        if not (name.startswith("languages/") and name.endswith(".po")) or name.count("/") != 1:
            continue
        code = name[len("languages/"):-3].replace("_", "-")
        if not LANGUAGE_CODE.match(code) or code.split("-")[0].lower() == "en" or len(out) >= 64:
            continue
        try:
            data = read_bounded(z, name, MAX_PO_BYTES)
        except ValueError:
            continue
        entries = po_entries(data.decode("utf-8-sig", errors="replace"))
        shown = {}
        if manifest.get("name") in entries:
            shown["name"] = entries[manifest["name"]][:200]
        if manifest.get("description") in entries:
            shown["description"] = entries[manifest["description"]][:4000]
        if shown:
            out[code] = shown
    return out


# Bounds (#1072). The game reads names, authors and descriptions clipped to
# these lengths (ModRepository.Parse), at most ModManifest.MaxRelations
# dependencies or conflicts, and refuses an index over RepositoryIndex.MaxBytes.
MAX_TOML_BYTES = 1 << 20
MAX_PO_BYTES = 2 << 20
MAX_INDEX_BYTES = 16 << 20
MAX_NAME = 200
MAX_DESCRIPTION = 4000
MAX_AUTHOR = 200
MAX_RANGE = 200
MAX_RELATIONS = 256
MAX_LIST = 32
MAX_LIST_ITEM = 64
ID_PATTERN = re.compile(r"^[a-z0-9][a-z0-9_-]*(\.[a-z0-9][a-z0-9_-]*)+$")


def read_bounded(z, name, limit):
    """An archive entry's bytes, refused (ValueError) past limit, whatever its header says."""
    info = z.getinfo(name)
    if info.file_size > limit:
        raise ValueError(f"{name} is larger than {limit // (1 << 20)} MB")
    with z.open(info) as f:
        data = f.read(limit + 1)
    if len(data) > limit:
        raise ValueError(f"{name} is larger than {limit // (1 << 20)} MB")
    return data


def _text(manifest, field, limit, clip):
    value = manifest.get(field)
    if value is None:
        return None
    if not isinstance(value, str):
        raise ValueError(f"{field} must be text")
    if len(value) > limit:
        if not clip:
            raise ValueError(f"{field} is longer than {limit} characters")
        value = value[:limit]
    return value


def _strings(manifest, field):
    value = manifest.get(field)
    if value is None:
        return None
    items = [value] if isinstance(value, str) else value
    if (not isinstance(items, list) or len(items) > MAX_LIST
            or not all(isinstance(i, str) and len(i) <= MAX_LIST_ITEM for i in items)):
        raise ValueError(f"{field} must be text or a list of at most {MAX_LIST} short texts")
    return list(items)


def _relations(manifest, table):
    value = manifest.get(table)
    if value is None:
        return None
    if not isinstance(value, dict) or len(value) > MAX_RELATIONS:
        raise ValueError(f"[{table}] must be a table of at most {MAX_RELATIONS} packages")
    for key, rng in value.items():
        if not (isinstance(key, str) and len(key) <= 128 and isinstance(rng, str) and len(rng) <= MAX_RANGE):
            raise ValueError(f"[{table}] must map package ids to version ranges")
    return dict(value)


def clean_manifest(manifest):
    """The manifest fields the index copies, with the types the game reads and its bounds; ValueError if not."""
    if not isinstance(manifest, dict):
        raise ValueError("manifest.toml is not a table")
    pid = manifest.get("id")
    if not isinstance(pid, str) or len(pid) > 128 or not ID_PATTERN.match(pid):
        raise ValueError("id must be a package id such as someone.pack")
    version = manifest.get("version")
    if not isinstance(version, str) or len(version) > 100:
        raise ValueError("version must be text")
    out = {"id": pid, "version": version}
    for field, limit, clip in (("name", MAX_NAME, True), ("description", MAX_DESCRIPTION, True),
                               ("author", MAX_AUTHOR, True), ("game", MAX_RANGE, False), ("api", MAX_RANGE, False)):
        value = _text(manifest, field, limit, clip)
        if value is not None:
            out[field] = value
    for field in ("kind", "category"):
        value = _strings(manifest, field)
        if value is not None:
            out[field] = value
    for table in ("dependencies", "conflicts"):
        value = _relations(manifest, table)
        if value is not None:
            out[table] = value
    return out


def file_digest(path):
    h, size = hashlib.sha256(), 0
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
            size += len(block)
    return h.hexdigest(), size


def read_package(path):
    with zipfile.ZipFile(path) as z:
        manifest = tomllib.loads(read_bounded(z, "manifest.toml", MAX_TOML_BYTES).decode("utf-8-sig"))
        manifest = clean_manifest(manifest)
        manifest["__translations"] = read_translations(z, manifest)
        key = None
        if "signature.toml" in z.namelist():
            signature = tomllib.loads(read_bounded(z, "signature.toml", MAX_TOML_BYTES).decode("utf-8-sig"))
            if isinstance(signature.get("key"), str):
                # The fingerprint is the SHA-256 of the key's text form (ModPublicKey.Fingerprint).
                key = hashlib.sha256(signature["key"].encode("utf-8")).hexdigest()
    sha, size = file_digest(path)
    return manifest, sha, size, key


INT_MAX = 2**31 - 1


def _number(text):
    """An int the way the game reads one (int.TryParse, NumberStyles.None): ASCII digits only, 32-bit."""
    if not text or not all("0" <= ch <= "9" for ch in text):
        return None
    value = int(text)
    return value if value <= INT_MAX else None


def version_key(text):
    """The sort key of a version, ordered as the game's SemVersion.CompareTo
    orders them; None when the game would not read it as a version.
    Build metadata after '+' is ignored, "1.2" reads as 1.2.0, and pre-release
    identifiers compare one by one: numbers by value and before words, words
    by their characters, and a shorter list first (so beta.2 < beta.10 < beta.10.1)."""
    if not isinstance(text, str) or not text.strip():
        return None
    core = text.strip().split("+", 1)[0]
    core, dash, pre = core.partition("-")
    if dash and not pre:
        return None
    # ASCII letters, digits, dots and hyphens only, as the game reads it (#1045, #1067):
    # a line break in a version would make a signed verification text ambiguous.
    if not all(("0" <= ch <= "9") or ("a" <= ch <= "z") or ("A" <= ch <= "Z") or ch in ".-" for ch in pre):
        return None
    parts = core.split(".")
    numbers = [_number(p) for p in parts]
    if not 1 <= len(parts) <= 3 or None in numbers:
        return None
    numbers += [0] * (3 - len(numbers))
    identifiers = tuple((0, n, "") if n is not None else (1, 0, p)
                        for p, n in ((p, _number(p)) for p in pre.split("."))) if pre else ()
    # A release sorts after its pre-releases.
    return (numbers[0], numbers[1], numbers[2], not pre, identifiers)


# The bounds the game reads a "verified" object with (Core/Modding/RepositoryVerification.cs).
MAX_FAILURES = 20
MAX_FAILURE_LENGTH = 300
MAX_KEY_LENGTH = 4096
MAX_SIGNATURE_LENGTH = 2048
MAX_ATTEST_OUTPUT = 64 * 1024
ATTEST_TIMEOUT_S = 600


def _one_line(text):
    """True for text with no control character (a line break would make the signed text ambiguous, #1067)."""
    return isinstance(text, str) and not any(ord(ch) < 0x20 or 0x7F <= ord(ch) < 0xA0 for ch in text)


def check_verified(value):
    """The "verified" object if it is one the game would read, else None."""
    if not isinstance(value, dict):
        return None
    fields = {"game", "passed", "checked", "failures", "signer", "key", "signature"}
    if set(value) - fields or not fields - {"failures"} <= set(value):
        return None
    failures = value.get("failures", [])
    ok = (version_key(value["game"]) is not None and len(value["game"]) <= 100
          and isinstance(value["passed"], bool)
          and isinstance(value["checked"], str) and len(value["checked"]) == 20
          and isinstance(failures, list) and len(failures) <= MAX_FAILURES
          and all(_one_line(f) and len(f) <= MAX_FAILURE_LENGTH for f in failures)
          and _one_line(value["signer"]) and 0 < len(value["signer"]) <= 100
          and isinstance(value["key"], str) and value["key"].startswith("rsa:") and len(value["key"]) <= MAX_KEY_LENGTH
          and isinstance(value["signature"], str) and 0 < len(value["signature"]) <= MAX_SIGNATURE_LENGTH)
    return value if ok else None


def attest(ossign, path, key_file, game=None):
    """Runs `ossign attest` on one file; its "verified" object, or None (with a message)."""
    command = ossign + ["attest", str(path), str(key_file)] + (["--game", game] if game else [])
    try:
        run = subprocess.run(command, capture_output=True,
                             timeout=ATTEST_TIMEOUT_S, check=False)
    except (OSError, subprocess.TimeoutExpired) as e:
        print(f"not verified {path.name}: {e}", file=sys.stderr)
        return None
    out = run.stdout[:MAX_ATTEST_OUTPUT].decode("utf-8", "replace").strip().splitlines()
    if run.returncode != 0 or not out:
        print(f"not verified {path.name}: ossign attest failed: {run.stderr.decode('utf-8', 'replace')[-2000:]}", file=sys.stderr)
        return None
    try:
        value = check_verified(json.loads(out[-1]))
    except json.JSONDecodeError:
        value = None
    if value is None:
        print(f"not verified {path.name}: ossign attest printed something that is not a result", file=sys.stderr)
    return value


def as_list(value):
    if value is None:
        return []
    return [value] if isinstance(value, str) else list(value)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("folder", type=pathlib.Path)
    parser.add_argument("--name", default="OpenSquare packages")
    parser.add_argument("--base-url", default="")
    parser.add_argument("--pin-keys", action="store_true")
    parser.add_argument("--homepage", action="append", default=[], help="id=https://... (repeatable)")
    parser.add_argument("--attest", type=pathlib.Path, metavar="KEYFILE",
                        help="run the game's check on every file and sign the results with this .oskey")
    parser.add_argument("--game", metavar="VERSION",
                        help="the game version the results are made for (for --attest; default: the one ossign was built as)")
    parser.add_argument("--ossign", default="dotnet run --project DotNet/OpenSquare.Sign --",
                        help="how to run ossign (for --attest)")
    parser.add_argument("--verification", type=pathlib.Path, metavar="FILE",
                        help="JSON object: file name -> \"verified\" object made earlier by ossign attest")
    args = parser.parse_args(argv)
    if args.attest and args.verification:
        parser.error("use --attest or --verification, not both")
    if args.game and not args.attest:
        parser.error("--game goes with --attest")

    results = {}
    if args.verification:
        if args.verification.stat().st_size > 16 * 1024 * 1024:
            parser.error(f"{args.verification} is larger than 16 MB")
        loaded = json.loads(args.verification.read_text(encoding="utf-8"))
        if not isinstance(loaded, dict):
            parser.error(f"{args.verification} is not a JSON object of file name -> result")
        results = loaded
    ossign = shlex.split(args.ossign, posix=True) if args.attest else None

    homepages = dict(h.split("=", 1) for h in args.homepage)
    packages = {}
    for path in sorted(args.folder.glob("*.osmod")):
        try:
            manifest, sha, size, key = read_package(path)
        except Exception as e:  # noqa: BLE001 - one bad file must not stop the whole index (#1072)
            # MemoryError, a bad encoding, an encrypted or corrupt entry: all skip the file.
            print(f"skipped {path.name}: {type(e).__name__}: {str(e)[:300]}", file=sys.stderr)
            continue
        pid, version = manifest.get("id"), manifest.get("version")
        if not pid or not version or path.name != f"{pid}-{version}.osmod":
            print(f"skipped {path.name}: name it <id>-<version>.osmod after its manifest", file=sys.stderr)
            continue
        if version_key(version) is None:
            # One bad file must not stop the whole index.
            print(f"skipped {path.name}: version {version!r} is not major.minor.patch[-pre][+build]", file=sys.stderr)
            continue
        entry = {"version": version, "url": args.base_url + path.name, "sha256": sha, "size": size}
        for field in ("game", "api"):
            if field in manifest:
                entry[field] = manifest[field]
        if "kind" in manifest:
            entry["kind"] = as_list(manifest["kind"])
        for table in ("dependencies", "conflicts"):
            if manifest.get(table):
                entry[table] = manifest[table]
        if key and args.pin_keys:
            entry["key"] = key
        verified = attest(ossign, path, args.attest, args.game) if args.attest else None
        if args.verification and path.name in results:
            verified = check_verified(results[path.name])
            if verified is None:
                print(f"not verified {path.name}: its result in {args.verification} is not well formed", file=sys.stderr)
        if verified is not None:
            entry["verified"] = verified
        packages.setdefault(pid, []).append((manifest, entry))

    out = []
    for pid in sorted(packages):
        versions = sorted(packages[pid], key=lambda v: version_key(v[1]["version"]), reverse=True)
        newest = versions[0][0]
        package = {"id": pid, "name": newest.get("name", pid)}
        for field in ("description", "author"):
            if newest.get(field):
                package[field] = newest[field]
        if newest.get("category"):
            package["category"] = as_list(newest["category"])
        if newest.get("__translations"):
            package["translations"] = newest["__translations"]
        if pid in homepages:
            package["homepage"] = homepages[pid]
        package["versions"] = [v[1] for v in versions]
        out.append(package)

    index = {"format": 1, "name": args.name, "packages": out}
    target = args.folder / "index.json"
    text = json.dumps(index, indent=2, ensure_ascii=False) + "\n"
    size = len(text.encode("utf-8"))
    if size > MAX_INDEX_BYTES:
        print(f"not written: index.json would be {size // (1 << 20)} MB, over the {MAX_INDEX_BYTES >> 20} MB "
              f"the game downloads; the largest packages: "
              + ", ".join(f"{p['id']} ({len(json.dumps(p, ensure_ascii=False)) // 1024} KB)"
                          for p in sorted(out, key=lambda p: -len(json.dumps(p, ensure_ascii=False)))[:5]),
              file=sys.stderr)
        return 1
    target.write_text(text, encoding="utf-8")
    print(f"wrote {target} with {len(out)} packages")
    return 0


if __name__ == "__main__":
    sys.exit(main())
