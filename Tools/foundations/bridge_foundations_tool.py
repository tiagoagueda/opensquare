#!/usr/bin/env python3
"""The foundations of the shipped bridges: from the research files to the packages and the docs (issue #1686).

    python3 Tools/foundations/bridge_foundations_tool.py join west.json americas.json ...
    python3 Tools/foundations/bridge_foundations_tool.py check
    python3 Tools/foundations/bridge_foundations_tool.py apply [--only ID ...] [--skip ID ...]
    python3 Tools/foundations/bridge_foundations_tool.py table

join    joins research files into Tools/assets/bridge_foundations.json (every field kept). An asset in them replaces the
        one that is there; the others stay. Run it again whenever a research file changes.
check   checks the data against the shipped bridges: every entry's solids are the asset's own, every turned foundation
        lies as its pier does, and which bridges have no entry. Exits 1 when an entry is wrong.
apply   writes the `foundations` line into the shipped asset.toml files, as the generators would, without building the
        models. --only and --skip take asset ids; one ending in * stands for all that begin so.
table   writes docs/design/BRIDGE-FOUNDATIONS.md.

An asset.toml that is not checked out (a partial checkout) is read from the last commit; apply then puts the new one
into git's index and leaves it out of the working copy, as the checkout has it.
"""

import argparse
import json
import os
import re
import subprocess
import sys
import tomllib

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
sys.path.insert(0, os.path.join(REPO, "Tools", "assets"))
import bridge_foundations as bf  # noqa: E402

PACKAGES = "Assets/StreamingAssets/Packages"
TABLE = os.path.join(REPO, "docs", "design", "BRIDGE-FOUNDATIONS.md")


def git(*args, data=None):
    return subprocess.run(["git", *args], cwd=REPO, input=data, capture_output=True, check=True).stdout


def shipped_bridges():
    """The asset.toml of every shipped asset that carries a road or a railway, by asset id: (path, text)."""
    found = {}
    paths = [p for p in git("ls-files", "-z", PACKAGES).decode("utf-8").split("\0") if re.search(r"/assets/[^/]+/asset\.toml$", p)]
    wanted = []
    for path in paths:
        full = os.path.join(REPO, path)
        if os.path.exists(full):
            with open(full, encoding="utf-8", newline="") as f:
                found[path] = f.read().replace("\r\n", "\n")
        else:
            wanted.append(path)
    if wanted:
        out = git("cat-file", "--batch", data="".join(f":{p}\n" for p in wanted).encode("utf-8"))
        at = 0
        for path in wanted:
            end = out.index(b"\n", at)
            size = int(out[at:end].split()[2])
            found[path] = out[end + 1:end + 1 + size].decode("utf-8")
            at = end + 1 + size + 1
    return {p.split("/")[-2]: (p, t) for p, t in sorted(found.items()) if bf.is_bridge(t)}


def write_data(entries):
    """One group a line, so a change to one shows as one."""
    def one(v):
        return json.dumps(v, ensure_ascii=False)

    out = []
    for e in entries:
        parts = [f'  "asset": {one(e["asset"])}', f'  "also": {one(e.get("also", []))}']
        for key in ("groups", "extra"):
            items = e.get(key, [])
            parts.append(f'  "{key}": [' + ("\n    " + ",\n    ".join(one(g) for g in items) + "\n  " if items else "") + "]")
        parts.append(f'  "not_ground": {one(e.get("not_ground", []))}')
        parts += [f'  "{k}": {one(v)}' for k, v in e.items() if k not in ("asset", "also", "groups", "extra", "not_ground")]
        out.append("{\n" + ",\n".join(parts) + "\n}")
    with open(bf.DATA, "w", encoding="utf-8", newline="\n") as f:
        f.write("[\n" + ",\n".join(out) + "\n]\n")


def wrong_figures(entry):
    """What is wrong with an entry by itself."""
    wrong = []
    for g in entry["groups"] + entry.get("extra", []):
        name = g.get("name", "extra")
        missing = [k for k in ("type", "width_m", "length_m", "depth_m", "basis") if k not in g]
        if missing:
            wrong.append(f"{name}: no {', '.join(missing)}")
            continue
        if not (0 < g["width_m"] <= 250 and 0 < g["length_m"] <= 250 and 0 < g["depth_m"] <= 150):
            wrong.append(f"{name}: {g['width_m']} x {g['length_m']} m and {g['depth_m']} m deep cannot be")
        if g["basis"] not in ("published", "derived", "estimated"):
            wrong.append(f"{name}: basis {g['basis']}")
        elif g["basis"] != "estimated" and not g.get("source"):
            wrong.append(f"{name}: {g['basis']}, but no source")
    return wrong


def join(args):
    entries = []
    if os.path.exists(bf.DATA):
        with open(bf.DATA, encoding="utf-8") as f:
            entries = json.load(f)
    for path in args.files:
        with open(path, encoding="utf-8") as f:
            new = json.load(f)
        names = {a for e in new for a in [e["asset"]] + e.get("also", [])}
        kept = []
        for e in entries:
            # What a new entry gives goes out of the old ones; an old one left with others of its kind goes on under the first.
            left = [a for a in [e["asset"]] + e.get("also", []) if a not in names]
            if left:
                kept.append({**e, "asset": left[0], "also": left[1:]})
        entries = kept + new
    wrong = [f"{e['asset']}: {w}" for e in entries for w in wrong_figures(e)]
    if wrong:
        sys.exit("\n".join(wrong))
    write_data(sorted(entries, key=lambda e: e["asset"]))
    print(f"{len(bf.load())} assets in {os.path.relpath(bf.DATA, REPO)}")
    return 0


def check(args):
    entries, shipped, wrong = bf.load(), shipped_bridges(), 0
    for asset, entry in sorted(entries.items()):
        found = [] if asset == entry["asset"] else None
        problems = wrong_figures(entry) if found is not None else []
        if asset not in shipped:
            problems.append("no shipped bridge has this id")
        else:
            solids = tomllib.loads(shipped[asset][1]).get("clearance", {}).get("solids", [])
            try:
                problems += bf.misturned(entry, solids)
            except ValueError as e:
                problems.append(str(e))
        for p in problems:
            print(f"{asset}: {p}")
        wrong += len(problems)
    without = sorted(set(shipped) - set(entries))
    print(f"{len(entries)} bridges have their foundations, {len(without)} do not" + (": " + ", ".join(without) if without else ""))
    return 1 if wrong else 0


def named(asset, patterns):
    return any(asset.startswith(p[:-1]) if p.endswith("*") else asset == p for p in patterns)


def apply(args):
    entries, changed = bf.load(), []
    for asset, (path, text) in shipped_bridges().items():
        if (args.only and not named(asset, args.only)) or named(asset, args.skip):
            continue
        new = bf.with_foundations(asset, text, entries)
        if new == text:
            continue
        changed.append(asset)
        full = os.path.join(REPO, path)
        if os.path.exists(full):
            with open(full, "w", encoding="utf-8", newline="\n") as f:
                f.write(new)
        else:
            blob = git("hash-object", "-w", "--stdin", data=new.encode("utf-8")).decode().strip()
            git("update-index", "--cacheinfo", f"100644,{blob},{path}")
            git("update-index", "--skip-worktree", path)
    print(f"{len(changed)} asset.toml files changed" + (": " + ", ".join(changed) if changed else ""))
    return 0


def table(args):
    shipped = shipped_bridges()
    names = {a: tomllib.loads(t)["name"] for a, (_, t) in shipped.items()}
    lines = ["# What stands below ground under the shipped bridges", "",
             "Written by `Tools/foundations/bridge_foundations_tool.py table` from `Tools/assets/bridge_foundations.json`: change the data,",
             "not this file (issue #1686). A player's new tunnel is refused in a foundation and may pass between two (UNDERGROUND.md).", "",
             "Sizes are in metres: across the bridge, along it, and the depth below the ground or the river or sea bed there, not below the",
             "water. *Published* figures are in the source; *derived* ones are worked out from published figures, as the data's notes say;",
             "*estimated* ones are ours, from the structure, the ground and the period.", ""]
    count = {"published": 0, "derived": 0, "estimated": 0}
    body = []
    entries = list({id(e): e for e in bf.load().values()}.values())
    for e in sorted(entries, key=lambda e: names.get(e["asset"], e["asset"])):
        ids = [e["asset"]] + e.get("also", [])
        body += [f"## {names.get(e['asset'], e['asset'])}", "", ", ".join(f"`{i}`" for i in ids), ""]
        every = e["groups"] + e.get("extra", [])
        if not every:
            body += ["Nothing is below ground: it floats.", ""]
            continue
        body += ["| Support | Number | Type | Across | Along | Depth | Basis | Source |", "|---|---:|---|---:|---:|---:|---|---|"]
        for g in every:
            n = len(bf.piers(g)) if "solids" in g else 1
            count[g["basis"]] += n * len(ids)
            body.append("| " + " | ".join(cell(v) for v in (
                g.get("name") or f"at x {g['x']:g}, z {g['z']:g}", str(n), g["type"], f"{g['width_m']:g}", f"{g['length_m']:g}", f"{g['depth_m']:g}",
                g["basis"], sources(g.get("source")))) + " |")
        body.append("")
    total = sum(count.values())
    lines += [f"{len(bf.load())} assets, {total} foundations: {count['published']} published, {count['derived']} derived, {count['estimated']} estimated.", ""]
    with open(TABLE, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines + body).rstrip("\n") + "\n")
    print(f"{len(entries)} bridges in {os.path.relpath(TABLE, REPO)}")
    return 0


def sources(source):
    """Each address as a link by its site's name, the rest as it is."""
    text = "; ".join(source) if isinstance(source, list) else source or ""
    return re.sub(r"https?://(?:www\.)?([^/\s,;|]+)[^\s,;|]*", lambda m: f"[{m.group(1)}](<{m.group(0)}>)", text)


def cell(v):
    return re.sub(r"\s+", " ", v).replace("|", "\\|").strip()


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = ap.add_subparsers(dest="what", required=True)
    sub.add_parser("join").add_argument("files", nargs="+")
    sub.add_parser("check")
    a = sub.add_parser("apply")
    a.add_argument("--only", nargs="+", default=[], metavar="ID")
    a.add_argument("--skip", nargs="+", default=[], metavar="ID")
    sub.add_parser("table")
    args = ap.parse_args()
    return {"join": join, "check": check, "apply": apply, "table": table}[args.what](args)


if __name__ == "__main__":
    sys.exit(main())
