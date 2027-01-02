"""Figures by country (issue #1870): births, lifespans, households, schooling and so on.

Downloaded tables become a compact recorded table (recorded/countries.tsv), and that table plus the hand figures
(recorded/hand.tsv) become core.regions/people/*.toml. Sources and licences: docs/PEOPLE_SOURCES.md.

Usage: python Tools/people/countries.py --fetch DIR   (downloads the sources into DIR; DIR stays out of the repository)
       python Tools/people/countries.py --from DIR    (DIR -> recorded/countries.tsv, then the .toml files)
       python Tools/people/countries.py               (recorded tables -> the .toml files)
       python Tools/people/countries.py --check       (exit 1 when the files differ from the recorded tables; no network)

Standard library only. Numbers are read as decimals and rounded half up, so every machine writes the same bytes.
"""
import csv
import gzip
import hashlib
import io
import json
import os
import sys
import tomllib
import urllib.request
import zipfile
from decimal import ROUND_HALF_UP, Decimal
from xml.etree import ElementTree

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
REGIONS = os.path.join(REPO, "Assets", "StreamingAssets", "Packages", "core.regions")
PLACES = os.path.join(REGIONS, "world-regions", "places.toml")
OUT = os.path.join(REGIONS, "people")
TABLE = os.path.join(HERE, "recorded", "countries.tsv")
HAND = os.path.join(HERE, "recorded", "hand.tsv")

#: The year of the population figures. The sources' own years are recorded with each figure.
YEAR = 2025

SOURCES = {
    "wpp2024": ("United Nations, World Population Prospects 2024", "CC BY 3.0 IGO", "https://population.un.org/wpp/"),
    "unhh2026": ("United Nations, Database on Household Size and Composition 2026", "CC BY 3.0 IGO",
                 "https://population.un.org/Household/"),
    "wb": ("World Bank, World Development Indicators and Education Statistics (from UNESCO UIS)", "CC BY 4.0",
           "https://data.worldbank.org/"),
    "wb-smam": ("World Bank, Gender Statistics (from United Nations, World Marriage Data 2019)", "CC BY 4.0",
                "https://data.worldbank.org/indicator/SP.DYN.SMAM.FE"),
    "wic3": ("Wittgenstein Centre, Population and Human Capital Projections 2023, V15 (SSP2)", "CC BY 4.0",
             "https://doi.org/10.5281/zenodo.20447835"),
    "estat": ("Eurostat, yth_demo_030", "CC BY 4.0",
              "https://ec.europa.eu/eurostat/databrowser/view/yth_demo_030/default/table"),
    "hand": ("National statistics offices, ministries and laws, looked up by hand", "facts, each with its page", ""),
}

#: key -> how many numbers, in the order the files write them. docs/PEOPLE_SOURCES.md.
KEYS = {
    "life_expectancy": 2, "births": 7, "ages": 6, "natural_change": 1,
    "household_kinds": 5, "household_sizes": 4, "household_size": 1,
    "school_ages": 4, "education_25_34": 3, "education_35_54": 3, "education_55_plus": 3,
    "leaving_home": 1, "retirement": 2, "religious": 1, "homes_lived_in": 1, "holidays": 4,
}
#: Keys whose numbers are percentages of one whole.
SUM_100 = ("ages", "household_kinds", "household_sizes")

WPP_BASE = "https://population.un.org/wpp/assets/Excel%20Files/1_Indicator%20(Standard)/CSV_FILES/"
ZENODO = "https://zenodo.org/api/records/20447835/files/"
WORLD_BANK = "https://api.worldbank.org/v2/country/all/indicator/%s?format=json&per_page=20000&date=2000:2026"
DOWNLOADS = {
    "indicators.csv.gz": WPP_BASE + "WPP2024_Demographic_Indicators_Medium.csv.gz",
    "fertility.csv.gz": WPP_BASE + "WPP2024_Fertility_by_Age5.csv.gz",
    "population.csv.gz": WPP_BASE + "WPP2024_PopulationByAge5GroupSex_Medium.csv.gz",
    "households.xlsx": "https://population.un.org/Household/assets/UNDESA_PD_2026_hh-size-composition.xlsx",
    "education.csv": ZENODO + "PROJresult_AGE_SSP2_V15.csv/content",
    "leaving.json": "https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/yth_demo_030?format=JSON&lang=en&sex=T",
    "SE.PRM.AGES.json": WORLD_BANK % "SE.PRM.AGES",
    "SE.SEC.AGES.json": WORLD_BANK % "SE.SEC.AGES",
    "SE.SEC.DURS.json": WORLD_BANK % "SE.SEC.DURS",
    "SE.SEC.DURS.LO.json": WORLD_BANK % "SE.SEC.DURS.LO" + "&source=12",
    "SP.DYN.SMAM.FE.json": WORLD_BANK % "SP.DYN.SMAM.FE",
    "SP.DYN.SMAM.MA.json": WORLD_BANK % "SP.DYN.SMAM.MA",
}
#: Eurostat's notice lets data of EU, EFTA and official candidate countries be reused commercially; others (Kosovo, a
#: potential candidate, and the United Kingdom among them) only not for profit.
EUROSTAT = ("AT BE BG CY CZ DE DK EE EL ES FI FR HR HU IE IT LT LU LV MT NL PL PT RO SE SI SK "
            "IS LI NO CH AL BA ME MK RS TR MD UA GE").split()


# ---- numbers

def number(text):
    """A decimal, or None for an empty or missing cell."""
    if text is None:
        return None
    try:
        value = Decimal(str(text).strip())
    except ArithmeticError:
        return None
    return value if value.is_finite() else None


def whole(value):
    return int(value.quantize(Decimal(1), rounding=ROUND_HALF_UP))


def percents(values):
    """Whole percentages of the values' sum that add to exactly 100 (largest remainder; the first wins a tie)."""
    total = sum(values)
    if total <= 0:
        return None
    exact = [v * 100 / total for v in values]
    result = [int(e) for e in exact]
    order = sorted(range(len(values)), key=lambda i: (result[i] - exact[i], i))
    for i in order[:100 - sum(result)]:
        result[i] += 1
    return result


def mean(pairs):
    """The weighted mean of (weight, value) pairs, unrounded."""
    return sum(w * v for w, v in pairs) / sum(w for w, _ in pairs)


# ---- the sources

def places():
    """Country code -> the world region whose file holds it (the first that names it)."""
    with open(PLACES, "rb") as f:
        regions = tomllib.load(f)["countries"]
    result = {}
    for region, codes in regions.items():
        for code in codes:
            result.setdefault(code, region)
    return result


def fetch(folder):
    os.makedirs(folder, exist_ok=True)
    for name, url in DOWNLOADS.items():
        path = os.path.join(folder, name)
        if os.path.exists(path):
            continue
        part = path + ".part"
        for attempt in range(200):
            have = os.path.getsize(part) if os.path.exists(part) else 0
            headers = {"User-Agent": "data-fetch/1.0"}
            if have:
                headers["Range"] = "bytes=%d-" % have
            try:
                with urllib.request.urlopen(urllib.request.Request(url, headers=headers), timeout=120) as r:
                    resumed = r.status == 206
                    length = r.headers.get("Content-Length")
                    expected = int(length) + (have if resumed else 0) if length else None
                    with open(part, "ab" if resumed else "wb") as f:
                        while block := r.read(1 << 16):
                            f.write(block)
                if expected is None or os.path.getsize(part) >= expected:
                    break
            except Exception as error:  # the servers drop long transfers: go on from where it stopped
                print("%s: %s (try %d)" % (name, error, attempt + 1))
        else:
            sys.exit("could not download " + name)
        os.replace(part, path)
        print("got", name, os.path.getsize(path))


def gzip_rows(path):
    with gzip.open(path, "rt", encoding="utf-8-sig", newline="") as f:
        yield from csv.DictReader(f)


def world_population(folder):
    """From the indicators: {code: row of YEAR}, {code: people in thousands}, {UN location number: code}."""
    rows, people, numbers = {}, {}, {"900": "world"}
    for r in gzip_rows(os.path.join(folder, "indicators.csv.gz")):
        if r["Time"] != str(YEAR):
            continue
        if r["LocID"] == "900":
            code = "world"
        elif r["LocTypeName"] == "Country/Area" and r["ISO2_code"]:
            code = r["ISO2_code"]
        else:
            continue
        rows[code] = r
        people[code] = number(r["TPopulation1July"])
        numbers[r["LocID"]] = code
    return rows, people, numbers


def wpp(folder, table, indicators, numbers):
    for code, r in indicators.items():
        male, female = number(r["LExMale"]), number(r["LExFemale"])
        table[code, "life_expectancy"] = ([whole(male * 10), whole(female * 10)], "wpp2024", YEAR, False)
        # NatChangeRT is per 1,000; the files hold per 10,000.
        table[code, "natural_change"] = ([whole(number(r["NatChangeRT"]) * 10)], "wpp2024", YEAR, False)

    births = {}
    for r in gzip_rows(os.path.join(folder, "fertility.csv.gz")):
        code = numbers.get(r["LocID"])
        if r["Time"] != str(YEAR) or code is None or r["Variant"] != "Medium":
            continue
        # Births under 15 and over 49 join the first and last groups, so the total stays the published one.
        group = min(max((int(r["AgeGrpStart"]) - 15) // 5, 0), 6)
        births.setdefault(code, [Decimal(0)] * 7)[group] += number(r["ASFR"])
    for code, values in births.items():
        table[code, "births"] = ([whole(v) for v in values], "wpp2024", YEAR, False)

    ages = {}
    for r in gzip_rows(os.path.join(folder, "population.csv.gz")):
        code = numbers.get(r["LocID"])
        if r["Time"] != str(YEAR) or code is None or r["Variant"] != "Medium":
            continue
        start = int(r["AgeGrpStart"])
        band = 0 if start < 15 else 1 if start < 25 else 2 if start < 45 else 3 if start < 65 else 4 if start < 80 else 5
        ages.setdefault(code, [Decimal(0)] * 6)[band] += number(r["PopTotal"])
    for code, values in ages.items():
        table[code, "ages"] = (percents(values), "wpp2024", YEAR, False)


MAIN = "{http://schemas.openxmlformats.org/spreadsheetml/2006/main}"


def xlsx_rows(path, sheet_name):
    """The rows of a sheet as {column letters: text}."""
    with zipfile.ZipFile(path) as z:
        strings = []
        if "xl/sharedStrings.xml" in z.namelist():
            for item in ElementTree.fromstring(z.read("xl/sharedStrings.xml")).iter(MAIN + "si"):
                strings.append("".join(t.text or "" for t in item.iter(MAIN + "t")))
        rels = ElementTree.fromstring(z.read("xl/_rels/workbook.xml.rels"))
        targets = {r.get("Id"): r.get("Target") for r in rels}
        for sheet in ElementTree.fromstring(z.read("xl/workbook.xml")).iter(MAIN + "sheet"):
            if sheet.get("name") == sheet_name:
                rid = sheet.get("{http://schemas.openxmlformats.org/officeDocument/2006/relationships}id")
                target = targets[rid].lstrip("/")
                break
        else:
            sys.exit("no sheet %r in %s" % (sheet_name, path))
        root = ElementTree.fromstring(z.read(target if target.startswith("xl/") else "xl/" + target))
        for row in root.iter(MAIN + "row"):
            cells = {}
            for c in row.iter(MAIN + "c"):
                kind = c.get("t")
                if kind == "inlineStr":
                    text = "".join(t.text or "" for t in c.iter(MAIN + "t"))
                else:
                    v = c.find(MAIN + "v")
                    if v is None:
                        continue
                    text = strings[int(v.text)] if kind == "s" else v.text
                cells[c.get("r").rstrip("0123456789")] = text
            yield cells


def fewest_members(sizes):
    """The smallest average household, in hundredths, that shares of 1, 2-3, 4-5 and 6 or more members allow."""
    return sum(n * share for n, share in zip((1, 2, 4, 6), sizes)) * 100 / sum(sizes)


def households(folder, table, people):
    names = {}  # header text -> column letters
    best = {}  # (code, key) -> (year, order, values)
    order = 0
    for row in xlsx_rows(os.path.join(folder, "households.xlsx"), "HH size and composition 2026"):
        if not names:
            if "ISO2 Code" in row.values():
                names = {text: column for column, text in row.items()}
            continue

        def cell(name):
            return number(row.get(names[name]))

        code, year = row.get(names["ISO2 Code"]), cell("Reference year")
        if not code or year is None:
            continue
        order += 1
        found = {}
        size = cell("Average household size (number of members)")
        sizes = [cell(n) for n in ("1 member", "2-3 members", "4-5 members", "6 or more members")]
        if None not in sizes and 98 <= sum(sizes) <= 102:
            found["household_sizes"] = percents(sizes)
            # Pakistan 2017 says 0.81 members beside 55 percent of six or more: an error of the source, so an older row's.
            if size is not None and size * 100 < fewest_members(sizes) - 10:
                print("%s %d: an average of %s members contradicts the shares by size; left out" % (code, year, size))
                size = None
        if size is not None:
            found["household_size"] = [whole(size * 100)]
        kinds = [cell(n) for n in ("One-person", "Couple only", "Couple with children", "Single parent with children")]
        if None not in kinds and sum(kinds) <= 101:  # the rest: extended, other and unclassified
            rest = max(100 - sum(kinds), Decimal(0))
            found["household_kinds"] = percents(kinds + [rest])
        for key, values in found.items():
            # The newest reference year; of two in one year, the later row.
            if (code, key) not in best or (year, order) > best[code, key][:2]:
                best[code, key] = (year, order, values)
    if not best:
        sys.exit("no household figures read")
    for (code, key), (year, _, values) in best.items():
        table[code, key] = (values, "unhh2026", int(year), False)
    # The database has no world figure: the countries', weighted by their households (people by average size), so the
    # world's average size is its people by its households. Countries without an average size are left out.
    homes = {code: people[code] / best[code, "household_size"][2][0] for code in people if (code, "household_size") in best}
    for key in ("household_size", "household_sizes", "household_kinds"):
        pairs = [(homes[code], table[code, key][0]) for code, k in best if k == key and code in homes]
        values = [mean([(w, Decimal(v[i])) for w, v in pairs]) for i in range(KEYS[key])]
        values = [whole(values[0])] if key == "household_size" else percents(values)
        table["world", key] = (values, "unhh2026", YEAR, True)


def world_bank(folder, indicator):
    """{code: (value, year)}, the newest value of each country."""
    with open(os.path.join(folder, indicator + ".json"), encoding="utf-8") as f:
        pages, rows = json.load(f)
    if pages["pages"] != 1:
        sys.exit(indicator + ": more than one page")
    result = {}
    for r in rows:
        code, year = r["country"]["id"], int(r["date"])
        if r["value"] is not None and (code not in result or year > result[code][1]):
            result[code] = (Decimal(str(r["value"])), year)
    return result


def schools(folder, table, people):
    start, lower = world_bank(folder, "SE.PRM.AGES"), world_bank(folder, "SE.SEC.AGES")
    secondary, first_part = world_bank(folder, "SE.SEC.DURS"), world_bank(folder, "SE.SEC.DURS.LO")
    weight = {}
    for code in sorted(set(start) & set(lower) & set(secondary) & set(first_part)):
        if code not in people:
            continue
        upper = whole(lower[code][0] + first_part[code][0])
        end = whole(lower[code][0] + secondary[code][0])
        # A degree four years after school, as the game had it (18 and 22): no source gives one figure by country.
        ages = (whole(start[code][0]), upper, end, end + 4)
        if not ages[0] < upper <= end:
            continue
        table[code, "school_ages"] = (list(ages), "wb", max(lower[code][1], secondary[code][1]), True)
        weight[ages] = weight.get(ages, 0) + people[code]
    # Ages are not averaged: the world takes the system most people live under.
    table["world", "school_ages"] = (list(max(sorted(weight), key=weight.get)), "wb", YEAR, True)


def education(folder, table, people, numbers):
    groups = (("education_25_34", 25, 34), ("education_35_54", 35, 54), ("education_55_plus", 55, 999))
    sums = {}  # (code, key) -> [tertiary, upper secondary, basic, none]
    # None is no schooling at all, as the game means it: "some primary" counts with basic.
    level = {"e6": 0, "e5": 1, "e4": 2, "e3": 2, "e2": 2, "e1": 3}
    with open(os.path.join(folder, "education.csv"), encoding="utf-8-sig", newline="") as f:
        for r in csv.DictReader(f):
            if r["Time"] != str(YEAR):
                continue
            code = numbers.get(r["region"].removeprefix("reg"))
            age = int(r["agest"])
            if code is None or r["edu"] not in level or age < 25:
                continue
            for key, first, last in groups:
                if first <= age <= last:
                    sums.setdefault((code, key), [Decimal(0)] * 4)[level[r["edu"]]] += number(r["pop"])
    if not sums:
        sys.exit("no education figures read")
    for (code, key), values in sums.items():
        shares = percents(values)
        if shares:
            table[code, key] = ([shares[0], shares[1], shares[3]], "wic3", YEAR, False)
    for key, _, _ in groups:
        if ("world", key) not in table:
            pairs = [(people[c], table[c, k][0]) for c, k in sums if k == key and c in people]
            table["world", key] = ([whole(mean([(w, Decimal(v[i])) for w, v in pairs])) for i in range(3)],
                                   "wic3", YEAR, True)


def leaving_home(folder, table, people):
    with open(os.path.join(folder, "leaving.json"), encoding="utf-8") as f:
        data = json.load(f, parse_float=Decimal)
    geo = data["dimension"]["geo"]["category"]["index"]
    years = data["dimension"]["time"]["category"]["index"]
    for eurostat, i in geo.items():
        if eurostat not in EUROSTAT:
            continue
        values = [(int(year), data["value"].get(str(i * len(years) + j))) for year, j in years.items()]
        values = [(year, v) for year, v in values if v is not None]
        if values:
            year, v = max(values)
            table["GR" if eurostat == "EL" else eurostat, "leaving_home"] = ([whole(Decimal(v) * 10)], "estat", year, False)
    women, men = world_bank(folder, "SP.DYN.SMAM.FE"), world_bank(folder, "SP.DYN.SMAM.MA")
    for code in set(women) & set(men):
        if code in people and (code, "leaving_home") not in table:
            age = (women[code][0] + men[code][0]) / 2
            table[code, "leaving_home"] = ([whole(age * 10)], "wb-smam", min(women[code][1], men[code][1]), True)
    pairs = [(people[c], Decimal(v[0][0])) for (c, k), v in sorted(table.items()) if k == "leaving_home" and c in people]
    table["world", "leaving_home"] = ([whole(mean(pairs))], "wb-smam", YEAR, True)


def read_sources(folder):
    indicators, people, numbers = world_population(folder)
    table = {}
    wpp(folder, table, indicators, numbers)
    households(folder, table, people)
    schools(folder, table, people)
    education(folder, table, people, numbers)
    leaving_home(folder, table, people)
    codes = places()
    return {key: v for key, v in table.items() if key[0] == "world" or key[0] in codes}


# ---- the recorded tables and the files

def recorded_text(table):
    out = ["# Made by Tools/people/countries.py --from; do not edit. Units: docs/PEOPLE_SOURCES.md.",
           "# code\tkey\tnumbers\tsource\tyear\tstand_in"]
    for (code, key), (values, source, year, stand_in) in sorted(table.items(), key=order):
        out.append("\t".join((code, key, ",".join(map(str, values)), source, str(year), "1" if stand_in else "0")))
    return "\n".join(out) + "\n"


def order(item):
    (code, key), _ = item
    return code, list(KEYS).index(key)


def read_tsv(path):
    if not os.path.exists(path):
        return []
    with open(path, encoding="utf-8") as f:
        return [line.rstrip("\n").split("\t") for line in f if line.strip() and not line.startswith("#")]


def load():
    """The recorded figures with the hand figures over them."""
    table = {}
    for code, key, values, source, year, stand_in in read_tsv(TABLE):
        table[code, key] = ([int(v) for v in values.split(",")], source, int(year), stand_in == "1")
    for row in read_tsv(HAND):
        if len(row) != 6 or not row[4].startswith("http") or not row[5]:
            sys.exit("hand.tsv needs code, key, numbers, year, page and licence or note: %r" % row)
        code, key, values, year = row[:4]
        table[code, key] = ([int(v) for v in values.split(",")], "hand", int(year), False)
    return table


def problems(table):
    codes = places()
    result = []
    for (code, key), (values, source, _, _) in sorted(table.items()):
        where = "%s %s" % (code, key)
        if code != "world" and code not in codes:
            result.append(where + ": a country the game does not know")
        if key not in KEYS or source not in SOURCES:
            result.append(where + ": unknown key or source")
        elif len(values) != KEYS[key]:
            result.append("%s: %d numbers, not %d" % (where, len(values), KEYS[key]))
        elif key in SUM_100 and sum(values) != 100:
            result.append(where + ": does not add to 100")
        elif key.startswith("education") and (min(values) < 0 or sum(values) > 100):
            result.append(where + ": more than 100 percent")
        elif key != "natural_change" and min(values) < 0:
            result.append(where + ": negative")
        elif key == "household_size" and values[0] < 100:
            result.append(where + ": fewer than one member")
        elif key == "school_ages" and not values[0] < values[1] <= values[2] < values[3]:
            result.append(where + ": ages that do not rise")
    return result


def toml_file(title, codes, table):
    used = sorted({table[c, k][1] for c in codes for k in KEYS if (c, k) in table})
    out = ["# Figures by country (issue #1870): %s. Made by Tools/people/countries.py; do not edit." % title,
           "# Units and sources: docs/PEOPLE_SOURCES.md."]
    for name in used:
        text, licence, url = SOURCES[name]
        out += ["", "[[source]]", 'id = "%s"' % name, 'name = "%s"' % text, 'licence = "%s"' % licence, 'url = "%s"' % url]
    for code in codes:
        rows = [(key, table[code, key]) for key in KEYS if (code, key) in table]
        if not rows:
            continue
        out += ["", "[%s]" % code]
        for key, (values, source, year, stand_in) in rows:
            out.append('%s = { v = [%s], source = "%s", year = %d%s }'
                       % (key, ", ".join(map(str, values)), source, year, ", stand_in = true" if stand_in else ""))
    return "\n".join(out) + "\n"


def meta(relative, folder=False):
    """The Unity .meta of a file, with an id made from its path."""
    guid = hashlib.md5(("opensquare:" + relative).encode("utf-8")).hexdigest()
    lines = ["fileFormatVersion: 2", "guid: " + guid] + (["folderAsset: yes"] if folder else [])
    lines += ["DefaultImporter:", "  externalObjects: {}", "  userData: ", "  assetBundleName: ", "  assetBundleVariant: "]
    return "\n".join(lines) + "\n"


def files(table):
    """Path -> text of everything the recorded tables make."""
    codes = places()
    result = {OUT + ".meta": meta("core.regions/people", folder=True)}
    regions = dict.fromkeys(codes.values())
    for region in list(regions) + ["world"]:
        named = ["world"] if region == "world" else sorted(c for c, r in codes.items() if r == region)
        path = os.path.join(OUT, region + ".toml")
        result[path] = toml_file(region, named, table)
        result[path + ".meta"] = meta("core.regions/people/%s.toml" % region)
    return result


def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def read(path):
    try:
        with io.open(path, encoding="utf-8") as f:  # universal newlines: a checkout may hold CRLF
            return f.read()
    except OSError:
        return None


def differences(table):
    """What --check reports."""
    wanted = files(table)
    result = problems(table)
    result += [os.path.relpath(p, REPO) + " differs" for p, text in wanted.items() if read(p) != text]
    if os.path.isdir(OUT):
        result += [os.path.relpath(os.path.join(OUT, n), REPO) + " is not made by this tool"
                   for n in sorted(os.listdir(OUT)) if os.path.join(OUT, n) not in wanted]
    return result


def main(args):
    if args[:1] == ["--fetch"] and len(args) == 2:
        fetch(args[1])
        return 0
    if args == ["--check"]:
        found = differences(load())
        for line in found:
            print(line)
        if found:
            print("Run python Tools/people/countries.py and commit the files.")
            return 1
        print("core.regions/people holds what the recorded tables make.")
        return 0
    if args[:1] == ["--from"] and len(args) == 2:
        write(TABLE, recorded_text(read_sources(args[1])))
    elif args:
        print(__doc__)
        return 2
    table = load()
    found = problems(table)
    if found:
        print("\n".join(found))
        return 1
    for path, text in files(table).items():
        write(path, text)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
