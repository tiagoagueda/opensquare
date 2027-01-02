"""Builds the life-table and fertility thresholds in Core/People/Demography.cs.

Mortality: a Gompertz-Makeham fit (A = 0.00015, c = 0.095, infant 2.8 per
thousand) tuned to Portugal's 2022 life expectancy at birth, 78.0 for men and
83.5 for women. Fertility: Portugal's 2022 births per thousand women by
five-year age group, interpolated by single year and scaled to 1.43 children
per woman. Each rate becomes a daily probability times 2^32, so the game
compares it with a random uint and gets the same answer on every machine.

Standard life tables (issue #1870): daily death thresholds by age for life
expectancies of 35 to 95 years, in steps of five, in Core/People/LifeTables.cs.
The game blends the two around a country's life expectancy. Each is again
Gompertz-Makeham, with higher rates for infants and small children: LEVELS
holds what countries at that life expectancy had (medians over
the country years 1970 to 2023 within a year of it, World Bank indicators
SP.DYN.IMRT.IN, SH.DYN.MORT and SP.DYN.AMRT.MA/FE, CC BY 4.0, rounded and
smoothed; 90 and 95 continue the trend, no country is there), and the ageing
term is then fitted to the life expectancy. In the game a person's health
changes their chance of dying, so the thresholds are set for the spread of
health people of each age have there (health_spread), not for average health.

Usage: python Tools/people/tables.py   (writes d_m.txt, d_f.txt, fert.txt and levels.txt here)
       python Tools/people/tables.py --check   (exit 1 when Demography.cs or LifeTables.cs holds other numbers; CI, issue #1036)
"""
import math
import os
import re
import sys

DEMOGRAPHY = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "OpenSquare", "Core", "People", "Demography.cs")

LIFE_TABLES = os.path.join(os.path.dirname(DEMOGRAPHY), "LifeTables.cs")

DAYS = 365.2425

# The standard life tables: life expectancy, deaths in the first year and from 1 to 4, each per 1,000 alive at the start
# of it, and the yearly risk per 100,000 that does not change with age, which with the ageing term gives the deaths from
# 15 to 59 these countries had.
LEVELS = [
    (35, 180, 170, 1000), (40, 152, 140, 750), (45, 125, 110, 550), (50, 104, 82, 400), (55, 83, 52, 300),
    (60, 61, 30, 220), (65, 42, 14, 160), (70, 24, 5, 110), (75, 11.5, 2.1, 60), (80, 4.6, 0.9, 30),
    (85, 2.6, 0.45, 15), (90, 1.6, 0.3, 10), (95, 1.0, 0.2, 5),
]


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


def expected_health(age):
    """Demography.ExpectedHealth."""
    return 90 if age < 50 else max(30, 90 - (age - 50) * 3 // 2)


def health_percent(health, age):
    """Demography.HealthMortalityPercent."""
    return min(400, max(40, 100 + (expected_health(age) - health) * 4))


def standard_q(life, infant, child, steady):
    """Yearly chances of dying by age, 0 to 110, of the standard table for a life expectancy."""
    def table(B):
        q = [infant / 1000]
        # A child's risk falls fast: these shares of the deaths from 1 to 4.
        q += [child / 1000 * share for share in (0.48, 0.26, 0.15, 0.11)]
        for x in range(5, 111):
            q.append(min(1 - math.exp(-(steady / 100000 + B * math.exp(0.095 * x))), 0.6))
        return q

    lo, hi = 1e-9, 1e-2
    for _ in range(80):
        mid = (lo + hi) / 2
        if e0(table(mid)) > life:
            lo = mid
        else:
            hi = mid
    return table(lo)


def health_spread(q):
    """
    The daily rates that give the yearly chances q to people whose health spreads as it does in the game
    (LifeCycle.Birthday, HouseholdMonthSystem.Health with the care of an ordinary place, 60): a birthday moves it a
    quarter of the way to what is normal for the age, give or take 3, and a month by one, one time in three.
    """
    alive = {h: 1 / 21 for h in range(80, 101)}
    rates = []
    for age, want in enumerate(q):
        if age > 0:
            moved = {}
            normal = expected_health(age)
            for h, n in alive.items():
                gap = normal - h
                step = gap // 4 if gap >= 0 else -(-gap // 4)
                for draw in range(-3, 4):
                    to = min(100, max(1, h + step + draw))
                    moved[to] = moved.get(to, 0.0) + n / 7
            alive = moved
        target = min(100, expected_health(age) + 2)
        before = sum(alive.values())

        def year(rate):
            now = alive
            for _ in range(12):
                after = {}
                for h, n in now.items():
                    n *= math.exp(-rate * health_percent(h, age) / 100 * DAYS / 12)
                    to = h + (1 if h < target else -1 if h > target else 0)
                    if to == h:
                        after[h] = after.get(h, 0.0) + n
                    else:
                        after[h] = after.get(h, 0.0) + n * 2 / 3
                        after[to] = after.get(to, 0.0) + n / 3
                now = after
            return now

        rate = -math.log(1 - want) / DAYS
        for _ in range(4):
            left = sum(year(rate).values()) / before
            rate *= math.log(1 - want) / math.log(left)
        rates.append(rate)
        alive = year(rate)
        scale = 1 / sum(alive.values())
        alive = {h: n * scale for h, n in alive.items()}
    return rates


def standard_tables():
    """The standard life tables one after the other: daily death thresholds, ages 0 to 110."""
    return [int((1 - math.exp(-r)) * 2 ** 32) for level in LEVELS for r in health_spread(standard_q(*level))]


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


def in_source(path=DEMOGRAPHY, names=("s_DailyDeathMale", "s_DailyDeathFemale", "s_DailyBirth")):
    """The same arrays as written in Demography.cs."""
    with open(path, encoding="utf-8") as f:
        text = f.read()
    found = {}
    for name in names:
        m = re.search(r"static readonly uint\[\] " + name + r"\s*=\s*\{([^}]*)\}", text)
        found[name] = [int(n) for n in re.findall(r"\d+", re.sub(r"//.*", "", m.group(1)))] if m else None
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
    levels = in_source(LIFE_TABLES, ("s_Daily",))["s_Daily"]
    if levels != standard_tables():
        print("LifeTables.s_Daily differs from what Tools/people/tables.py makes")
        print("Run python Tools/people/tables.py and paste levels.txt into Core/People/LifeTables.cs, or change the script back.")
        return 1
    print("Demography.cs and LifeTables.cs hold the tables Tools/people/tables.py makes.")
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
    levels = standard_tables()
    with open("levels.txt", "w") as f:
        for i, level in enumerate(LEVELS):
            row = levels[i * 111:(i + 1) * 111]
            f.write("            // %d years\n" % level[0])
            for k in range(0, 111, 16):
                f.write("            " + ", ".join(str(d) for d in row[k:k + 16]) + ",\n")


if __name__ == "__main__":
    if "--check" in sys.argv[1:]:
        sys.exit(check())
    main()
