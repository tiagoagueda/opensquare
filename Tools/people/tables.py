"""Builds the life-table and fertility thresholds in Core/People/Demography.cs.

Mortality: a Gompertz-Makeham fit (A = 0.00015, c = 0.095, infant 2.8 per
thousand) tuned to Portugal's 2022 life expectancy at birth, 78.0 for men and
83.5 for women. Fertility: Portugal's 2022 births per thousand women by
five-year age group, interpolated by single year and scaled to 1.43 children
per woman. Each rate becomes a daily probability times 2^32, so the game
compares it with a random uint and gets the same answer on every machine.

Usage: python Tools/people/tables.py   (writes d_m.txt, d_f.txt and fert.txt here)
       python Tools/people/tables.py --check   (exit 1 when Demography.cs holds other numbers; CI, issue #1036)
"""
import math
import os
import re
import sys

DEMOGRAPHY = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "OpenSquare", "Core", "People", "Demography.cs")


def q_table(A, B, c, infant):
    q = []
    for x in range(111):
        if x == 0:
            v = infant
        else:
            mu = A + B * math.exp(c * x)
            v = 1 - math.exp(-mu)
        q.append(min(v, 0.6))
    return q


def e0(q):
    l = 1.0
    e = 0
    for x, v in enumerate(q):
        d = l * v
        e += (l - d) + d * 0.5
        l -= d
    return e + l * 1.5


def mortality(B, target):
    """Daily death thresholds by age, and the life table behind them, for the B that gives life expectancy `target`."""
    lo, hi = 0.00000001, 0.001
    for _ in range(100):
        mid = (lo + hi) / 2
        if e0(q_table(0.00015, mid, 0.095, 0.0028)) > target:
            lo = mid
        else:
            hi = mid
    q = q_table(0.00015, lo, 0.095, 0.0028)
    return q, [int((1 - (1 - v) ** (1 / 365.2425)) * 2 ** 32) for v in q]


def fertility():
    """(raw total fertility rate, daily birth thresholds for ages 15 to 49)."""
    groups = [(15, 7), (20, 30), (25, 63), (30, 95), (35, 70), (40, 19), (45, 1.5)]
    asfr = {}
    for a in range(15, 50):
        # interpolate between group midpoints
        mids = [(g + 2, v / 1000) for g, v in groups]
        if a <= mids[0][0]:
            v = mids[0][1] * (a - 14) / (mids[0][0] - 14)
        elif a >= mids[-1][0]:
            v = mids[-1][1] * (50 - a) / (50 - mids[-1][0])
        else:
            for (x0, y0), (x1, y1) in zip(mids, mids[1:]):
                if x0 <= a <= x1:
                    v = y0 + (y1 - y0) * (a - x0) / (x1 - x0)
        asfr[a] = v
    s = sum(asfr.values())
    scale = 1.43 / s
    return s, [int((asfr[a] * scale) / 365.2425 * 2 ** 32) for a in range(15, 50)]


def tables():
    """The three arrays of Demography.cs, by field name."""
    return {
        "s_DailyDeathMale": mortality(0.000040, 78.0)[1],
        "s_DailyDeathFemale": mortality(0.000014, 83.5)[1],
        "s_DailyBirth": fertility()[1],
    }


def in_source(path=DEMOGRAPHY):
    """The same arrays as written in Demography.cs."""
    with open(path, encoding="utf-8") as f:
        text = f.read()
    found = {}
    for name in ("s_DailyDeathMale", "s_DailyDeathFemale", "s_DailyBirth"):
        m = re.search(r"static readonly uint\[\] " + name + r"\s*=\s*\{([^}]*)\}", text)
        found[name] = [int(n) for n in re.findall(r"\d+", m.group(1))] if m else None
    return found


def check(path=DEMOGRAPHY):
    """Exit status 1 for each array of Demography.cs that is not what this script makes."""
    want, have = tables(), in_source(path)
    bad = [n for n in want if want[n] != have[n]]
    for n in bad:
        print("Demography.%s differs from what Tools/people/tables.py makes" % n)
    if bad:
        print("Run python Tools/people/tables.py and paste d_m.txt, d_f.txt and fert.txt into Core/People/Demography.cs, "
              "or change the script back.")
        return 1
    print("Demography.cs holds the tables Tools/people/tables.py makes.")
    return 0


def main():
    for name, B, target in (("m", 0.000040, 78.0), ("f", 0.000014, 83.5)):
        q, daily = mortality(B, target)
        print(name, round(e0(q), 2), [round(q[a] * 1000, 2) for a in (0, 1, 20, 40, 60, 70, 80, 90, 100)])
        with open(f"d_{name}.txt", "w") as f:
            f.write(",".join(str(d) for d in daily))
    raw, daily = fertility()
    print("tfr raw", raw)
    with open("fert.txt", "w") as f:
        f.write(",".join(str(d) for d in daily))


if __name__ == "__main__":
    if "--check" in sys.argv[1:]:
        sys.exit(check())
    main()
