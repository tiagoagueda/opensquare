"""Draws the interface's flat signs (issue #1989): one SVG path each, from the scripts in flat/.

    uv run --python 3.11 --extra signs Tools/signs/draw_signs.py
        every sign as svg/<name>.svg beside this script, and the stamp svg/signs.sha256
    ... --sheet FILE.html    instead: a page with each sign on a tile at 48, 33, 24 and 17 pixels
    ... --only lens          for the sheet: the signs whose name holds this word
    ... --rules              also lists the signs that break a drawing rule
    python Tools/signs/draw_signs.py --check
        ends with 1 when a script or an SVG changed without the other (plain Python: what CI runs)
"""
import argparse
import hashlib
import importlib
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SVG = os.path.join(HERE, "svg")
STAMP = os.path.join(SVG, "signs.sha256")
BATCHES = ("city", "lens", "tabs", "sections")


def stamp():
    """One hash of the scripts and one of the drawings; line endings do not count."""
    lines = []
    for what, folder, end in (("scripts", os.path.join(HERE, "flat"), ".py"), ("drawings", SVG, ".svg")):
        h = hashlib.sha256()
        for name in sorted(os.listdir(folder)) if os.path.isdir(folder) else []:
            if name.endswith(end):
                with open(os.path.join(folder, name), "rb") as f:
                    h.update(name.encode() + b"\0" + f.read().replace(b"\r\n", b"\n") + b"\0")
        lines.append("%s  %s\n" % (h.hexdigest(), what))
    return "".join(lines)


def check():
    """What is wrong with the files as they are, or nothing."""
    if not os.path.exists(STAMP):
        return "Tools/signs/svg/signs.sha256 is missing"
    with open(STAMP, encoding="utf-8") as f:
        old = f.read().splitlines()
    changed = [line.split()[1] for line in stamp().splitlines() if line not in old]
    return "the signs' %s changed since the last drawing" % " and ".join(changed) if changed else ""


def svg(d):
    return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="24" height="24"><path fill="#fff" d="%s"/></svg>\n' % d


def sheet(drawn):
    cells = []
    for name, (d, faults) in drawn.items():
        one = '<svg viewBox="0 0 24 24" width="%d" height="%d"><path d="' + d + '"/></svg>'
        sizes = "".join('<b class="%s" style="width:%dpx;height:%dpx">%s</b>' % ("tile" if s > 24 else "", s * 1.27, s * 1.27, one % (s, s)) for s in (48, 33, 24, 17))
        cells.append('<div><span>%s</span>%s<i>%s</i></div>' % (sizes, name.replace("flat-", ""), "; ".join(faults)))
    return ('<!DOCTYPE html><meta charset="utf-8"><style>body{background:#16222C;color:#E9EFF3;font:12px sans-serif;display:grid;'
            'grid-template-columns:repeat(6,1fr);gap:8px;margin:8px}span{display:flex;align-items:center;gap:5px;margin-bottom:3px}b{display:grid;place-items:center;border-radius:7px}'
            '.tile{background:#33566F}svg{fill:#fff}i{color:#F2B544;display:block}</style>' + "".join(cells))


def main():
    a = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    a.add_argument("--sheet", metavar="FILE", help="write a page to look at, and no SVG files")
    a.add_argument("--only", default="", metavar="WORD", help="for the sheet: only signs whose name holds this")
    a.add_argument("--rules", action="store_true", help="list the signs that break a drawing rule")
    a.add_argument("--check", action="store_true", help="compare scripts and drawings with the stamp")
    a = a.parse_args()
    if a.check:
        wrong = check()
        print(wrong + ": run Tools/signs/draw_signs.py and commit Tools/signs/svg" if wrong else "the signs match their scripts")
        return 1 if wrong else 0
    if a.only and not a.sheet:
        sys.exit("--only goes with --sheet: the SVG files are always written all together.")

    sys.path.insert(0, HERE)
    from flat import canvas  # needs skia-pathops, which --check does not
    if not canvas.check_circle():
        sys.exit("The path library bends circles: use skia-pathops 0.9.2.")
    for b in BATCHES:
        importlib.import_module("flat." + b)
    drawn = {n: canvas.draw(n) for n in canvas.SIGNS if a.only in n}
    if a.sheet:
        with open(a.sheet, "w", encoding="utf-8", newline="\n") as f:
            f.write(sheet(drawn))
    else:
        os.makedirs(SVG, exist_ok=True)
        for name in os.listdir(SVG):
            if name.endswith(".svg") and name[:-4] not in drawn:
                os.remove(os.path.join(SVG, name))
        for n, (d, _) in drawn.items():
            with open(os.path.join(SVG, n + ".svg"), "w", encoding="utf-8", newline="\n") as f:
                f.write(svg(d))
        with open(STAMP, "w", encoding="utf-8", newline="\n") as f:
            f.write(stamp())
    if a.rules:
        for n, (_, faults) in drawn.items():
            if faults:
                print("%s: %s" % (n, "; ".join(faults)))
    print("%d signs, %.1f kB" % (len(drawn), sum(len(d) for d, _ in drawn.values()) / 1000))
    return 0


if __name__ == "__main__":
    sys.exit(main())
