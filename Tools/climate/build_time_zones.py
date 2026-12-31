"""Builds Assets/OpenSquare/Resources/Data/time_zones.bytes: which clocks a place keeps.

The land comes from Natural Earth's 1:10m states and provinces (public domain,
https://www.naturalearthdata.com/), the clocks from the IANA time zone
database (public domain, https://www.iana.org/time-zones) through Python's
tzdata package. ZONES below joins them: a zone by country, by state, and by
box where a state keeps two.

Usage: python build_time_zones.py <ne_10m_admin_1_states_provinces.zip> <output .bytes>
Needs numpy and tzdata. Reads the zip only as data. The numbers are worked out
with exact or correctly rounded steps only, so every machine writes the same
table (the deflated bytes may differ with the zlib used).

Format (deflate-compressed, little-endian):
  "OSTZ" uint32 version=1 uint16 cells per degree uint16 zones
  per zone: uint8 length, its IANA name, int16 standard offset (minutes), uint8 summer time rule (RULES)
  per row, south first: uint16 runs, then the runs' lengths (uint16 each), then their zones (uint16; 65535: none)
"""
import datetime as dt
import pathlib
import struct
import sys
import zipfile
import zlib
import zoneinfo

import numpy as np

PER_DEGREE = 20
NONE = 65535
REACH = 10          # cells of sea beside the land that keep its clocks
YEAR = 2028         # the clocks as they stand (Cuba stayed on summer time through the winter before)

# The order of Core.Sky.DaylightSaving.
RULES = ["None", "European", "NorthAmerican", "Australian", "NewZealand", "Chilean", "Cuban", "Egyptian", "Israeli", "Lebanese"]

# Central Europe keeps one name, as the building styles read it (Core/Zoning/BuildingStyles.cs).
CET = "AT BA BE CH CZ DE HR HU LI LU ME MT NL RS SI SK XK".split()

COUNTRIES = {
    "AD": "Europe/Madrid", "MC": "Europe/Paris", "SM": "Europe/Rome", "VA": "Europe/Rome", "GG": "Europe/London", "JE": "Europe/London",
    "IM": "Europe/London", "GI": "Europe/Madrid", "AX": "Europe/Helsinki", "ES": "Europe/Madrid", "PT": "Europe/Lisbon", "NO": "Europe/Oslo",
    "RU": "Europe/Moscow", "KZ": "Asia/Almaty", "CN": "Asia/Shanghai", "MN": "Asia/Ulaanbaatar", "ID": "Asia/Jakarta", "AU": "Australia/Sydney",
    "NZ": "Pacific/Auckland", "BR": "America/Sao_Paulo", "AR": "America/Argentina/Buenos_Aires", "CL": "America/Santiago",
    "MX": "America/Mexico_City", "US": "America/New_York", "CA": "America/Toronto", "CD": "Africa/Kinshasa", "EC": "America/Guayaquil",
    "GL": "America/Nuuk", "PG": "Pacific/Port_Moresby", "PF": "Pacific/Tahiti", "KI": "Pacific/Tarawa", "FM": "Pacific/Chuuk",
    "UA": "Europe/Kyiv", "UZ": "Asia/Tashkent", "MY": "Asia/Kuala_Lumpur", "MH": "Pacific/Majuro", "CY": "Asia/Nicosia", "PS": "Asia/Gaza",
    "MA": "Africa/Casablanca", "EH": "Africa/Casablanca", "VN": "Asia/Ho_Chi_Minh",
}
for c in CET:
    COUNTRIES[c] = "CET"


def states(prefix, zone, codes):
    return {f"{prefix}-{c}": zone for c in codes.split()}


STATES = {
    "ES-GC": "Atlantic/Canary", "ES-TF": "Atlantic/Canary", "PT-20": "Atlantic/Azores", "PT-30": "Atlantic/Madeira",
    **states("RU", "Europe/Kaliningrad", "KGD"), **states("RU", "Europe/Samara", "SAM UD"), **states("RU", "Europe/Saratov", "SAR AST ULY"),
    **states("RU", "Asia/Yekaterinburg", "BA CHE KGN KHM ORE PER SVE TYU YAN"), **states("RU", "Asia/Omsk", "OMS"),
    **states("RU", "Asia/Krasnoyarsk", "KYA KK TY KEM NVS TOM AL ALT"), **states("RU", "Asia/Irkutsk", "IRK BU"),
    **states("RU", "Asia/Yakutsk", "AMU SA ZAB"), **states("RU", "Asia/Vladivostok", "PRI KHA YEV"), **states("RU", "Asia/Magadan", "MAG SAK"),
    **states("RU", "Asia/Kamchatka", "KAM CHU"),
    **states("AU", "Australia/Brisbane", "QLD"), **states("AU", "Australia/Darwin", "NT"), **states("AU", "Australia/Adelaide", "SA"),
    **states("AU", "Australia/Perth", "WA"),
    **states("BR", "America/Manaus", "AM RO RR"), **states("BR", "America/Cuiaba", "MT MS"), **states("BR", "America/Rio_Branco", "AC"),
    **states("ID", "Asia/Makassar", "BA NB NT KI KS SA SN SR SG ST GO"), **states("ID", "Asia/Jayapura", "MA MU PA PB"),
    **states("CD", "Africa/Lubumbashi", "KA KE KW MA NK OR SK"),
    **states("MN", "Asia/Hovd", "043 046 071"),
    **states("CL", "America/Punta_Arenas", "MA AI"),
    **states("MX", "America/Tijuana", "BCN"), **states("MX", "America/Hermosillo", "SON"), **states("MX", "America/Mazatlan", "BCS SIN NAY"),
    **states("MX", "America/Cancun", "ROO"),
    **states("CA", "America/Vancouver", "BC"), **states("CA", "America/Whitehorse", "YT"), **states("CA", "America/Edmonton", "AB"), "CA-NT": "America/Inuvik",
    **states("CA", "America/Regina", "SK"), **states("CA", "America/Winnipeg", "MB"), **states("CA", "America/Halifax", "NB NS PE"),
    **states("CA", "America/St_Johns", "NL"), **states("CA", "America/Iqaluit", "NU"),
    **states("US", "America/Chicago", "AL AR IL IA KS LA MN MS MO NE ND OK SD TN TX WI"),
    **states("US", "America/Denver", "CO ID MT NM UT WY"), **states("US", "America/Phoenix", "AZ"),
    **states("US", "America/Los_Angeles", "CA NV OR WA"), "US-AK": "America/Anchorage", "US-HI": "Pacific/Honolulu",
    "EC-W": "Pacific/Galapagos", "GL-UO": "America/Danmarkshavn", "PF-X05~": "Pacific/Marquesas", "FM-PNI": "Pacific/Pohnpei",
    "FM-KSA": "Pacific/Kosrae", "PG-NSB": "Pacific/Bougainville", "NZ-CIT": "Pacific/Chatham", "UA-43": "Europe/Moscow", "UA-40": "Europe/Moscow",
    # The overseas parts of France and the Netherlands that Natural Earth counts as their states; the islets of the French
    # Southern Lands round Madagascar; Navassa beside Haiti.
    "FR-GP": "America/Guadeloupe", "FR-MQ": "America/Martinique", "FR-GF": "America/Cayenne", "FR-RE": "Indian/Reunion", "FR-YT": "Indian/Mayotte",
    **states("NL", "America/Kralendijk", "BQ1 BQ2 BQ3"), "TF-X03~": "Indian/Mayotte",
    "UM-71": "Pacific/Pago_Pago", "UM-76": "America/Port-au-Prince", "UM-79": "Pacific/Wake",
    "-99-X04~": "Asia/Nicosia", "-99-X05~": "Asia/Almaty", "-99-X06~": "Asia/Kolkata", "-99-X11~": "Africa/Mogadishu",
    "-99-X13~": "America/New_York", "-99-X14~": "Indian/Christmas", "-99-X15~": "Indian/Cocos", "-99-X16~": "Asia/Nicosia", "-99-X17~": "Asia/Nicosia",
}

# Parts of a state or country with other clocks: (code or country, south, north, west, east, zone). Approximate, along
# the meridian or parallel nearest the real line; the last match counts.
PARTS = [
    ("NO", 74, 81, 10, 34, "Arctic/Longyearbyen"),
    ("US-FL", 24, 31.1, -88, -85.1, "America/Chicago"),
    ("US-TX", 30.6, 32.01, -107, -104.9, "America/Denver"),
    ("US-TN", 34.9, 36.7, -85.3, -81, "America/New_York"),
    ("US-KY", 36.4, 38.0, -90, -86.0, "America/Chicago"),
    ("US-IN", 37.7, 38.6, -88.2, -86.8, "America/Chicago"),
    ("US-IN", 41.0, 41.8, -88.2, -86.5, "America/Chicago"),
    ("US-MI", 45.1, 46.7, -90.5, -87.6, "America/Chicago"),
    ("US-ND", 45.9, 47.3, -104.1, -101.3, "America/Denver"),
    ("US-SD", 42.9, 46.0, -104.1, -100.5, "America/Denver"),
    ("US-NE", 40.9, 43.1, -104.1, -101.2, "America/Denver"),
    ("US-KS", 38.2, 39.6, -102.1, -101.5, "America/Denver"),
    ("US-ID", 45.6, 49.1, -117.3, -114, "America/Los_Angeles"),
    ("US-OR", 42.5, 44.5, -118.2, -116.8, "America/Denver"),
    ("US-AK", 51, 54, -180, -169.5, "America/Adak"),
    ("US-AK", 51, 54, 170, 180, "America/Adak"),
    ("CA-ON", 48, 57, -95.3, -90, "America/Rainy_River"),
    ("CA-QC", 50, 53, -60, -57, "America/Puerto_Rico"),
    ("CA-NL", 51.6, 61, -68, -57.2, "America/Halifax"),
    ("CA-NU", 60, 84, -102, -85, "America/Rankin_Inlet"),
    ("CA-NU", 60, 84, -141, -102, "America/Cambridge_Bay"),
    ("AU-NSW", -32.5, -31.0, 140.9, 142.0, "Australia/Broken_Hill"),
    ("AU-NSW", -32, -31, 158, 160, "Australia/Lord_Howe"),
    ("RU-SA", 60, 78, 138, 163, "Asia/Vladivostok"),
    ("RU-SAK", 43, 55, 141, 145, "Asia/Magadan"),
    ("BR-AM", -8, -4, -74, -69.9, "America/Rio_Branco"),
    ("BR-PE", -5, -2, -33.5, -32, "America/Noronha"),
    ("BR-RN", -5, -2, -34.5, -32, "America/Noronha"),
    ("ID-KB", -4, 3, 108, 115, "Asia/Jakarta"),
    ("CL-VS", -28, -26, -110, -105, "Pacific/Easter"),
    ("GL", 68, 78, -80, -65, "America/Thule"),
    ("GL", 69, 72.5, -30, -20, "America/Scoresbysund"),
    ("KI", -12, 5, -162, -149, "Pacific/Kiritimati"),
    ("KI", -6, -1, -176, -170, "Pacific/Kanton"),
    ("PF-X03~", -24, -22, -136, -134, "Pacific/Gambier"),
    # The Mexican towns that follow the United States' clocks across the border.
    ("MX-CHH", 31.0, 32, -107.5, -105.9, "America/Denver"),
    ("MX-TAM", 25.6, 27.8, -99.8, -97, "America/Chicago"),
    ("MX-COA", 28.2, 29.8, -101.6, -100.2, "America/Chicago"),
]

# Zones whose summer time no rule of the game follows, and what is used.
AS_IS = {
    # Half an hour of summer time: the game has whole hours only.
    "Australia/Lord_Howe": (630, "None"),
    # As Israel, but for a few days (tzdata only predicts them).
    "Asia/Gaza": (120, "Israeli"),
}


def nth_sunday(year, month, n):
    first = dt.date(year, month, 1)
    return first + dt.timedelta(days=(6 - first.weekday()) % 7 + 7 * (n - 1))


def last(year, month, weekday):
    day = dt.date(year, month + 1, 1) - dt.timedelta(days=1)
    return day - dt.timedelta(days=(day.weekday() - weekday) % 7)


def at(day, hour):
    return dt.datetime(day.year, day.month, day.day) + dt.timedelta(hours=hour)


def summer(rule, year, offset):
    """The start and end of summer time in local standard time, as Core/Sky/TimeZones.cs works them out."""
    if rule == "European":
        return at(last(year, 3, 6), 1 + offset / 60), at(last(year, 10, 6), 1 + offset / 60)
    if rule == "NorthAmerican":
        return at(nth_sunday(year, 3, 2), 2), at(nth_sunday(year, 11, 1), 1)
    if rule == "Cuban":
        return at(nth_sunday(year, 3, 2), 0), at(nth_sunday(year, 11, 1), 0)
    if rule == "Australian":
        return at(nth_sunday(year, 10, 1), 2), at(nth_sunday(year, 4, 1), 2)
    if rule == "NewZealand":
        return at(last(year, 9, 6), 2 + (offset - 720) / 60), at(nth_sunday(year, 4, 1), 2 + (offset - 720) / 60)
    if rule == "Chilean":  # the Sundays after the first Saturdays, at 04:00 and 03:00 UTC
        first = nth_sunday(year, 9, 1)
        end = nth_sunday(year, 4, 1)
        return (at(first if first.day > 1 else first + dt.timedelta(days=7), 4 + offset / 60),
                at(end if end.day > 1 else end + dt.timedelta(days=7), 3 + offset / 60))
    if rule == "Egyptian":
        return at(last(year, 4, 4), 0), at(last(year, 10, 3), 23)
    if rule == "Israeli":
        return at(last(year, 3, 6) - dt.timedelta(days=2), 2), at(last(year, 10, 6), 1)
    return at(last(year, 3, 6), 0), at(last(year, 10, 6), -1)  # Lebanese


def clocks(name):
    """A zone's standard offset (minutes) and summer time rule, from the IANA database."""
    if name in AS_IS:
        return AS_IS[name]
    if name == "CET":
        name = "Europe/Berlin"
    zone = zoneinfo.ZoneInfo(name)

    def offset(utc):
        return int(utc.replace(tzinfo=dt.timezone.utc).astimezone(zone).utcoffset().total_seconds()) // 60

    years = range(YEAR, YEAR + 6)
    hours = [offset(dt.datetime(y, 1, 1) + dt.timedelta(days=d)) for y in years for d in range(0, 365, 5)]
    standard = min(hours)
    if max(hours) == standard:
        return standard, "None"
    if max(hours) != standard + 60:
        raise SystemExit(f"{name}: summer time is not an hour")
    for rule in RULES[1:]:
        fits = True
        for y in years:
            for i, moment in enumerate(summer(rule, y, standard)):
                utc = moment - dt.timedelta(minutes=standard)
                before, after = offset(utc - dt.timedelta(minutes=1)), offset(utc)
                fits &= (before, after) == ((standard, standard + 60) if i == 0 else (standard + 60, standard))
        if fits:
            return standard, rule
    raise SystemExit(f"{name}: no rule of the game follows its summer time")


def first_zones():
    """The first zone the IANA database lists for each country (its zone.tab)."""
    import tzdata
    out = {}
    text = (pathlib.Path(tzdata.__file__).parent / "zoneinfo" / "zone.tab").read_text(encoding="utf-8")
    for line in text.splitlines():
        if line and not line.startswith("#"):
            fields = line.split("\t")
            out.setdefault(fields[0], fields[2])
    return out


def records(path):
    """The states of the shapefile: (country, code, [rings of (lon, lat)])."""
    z = zipfile.ZipFile(path)
    base = "ne_10m_admin_1_states_provinces"
    dbf, shp = z.read(base + ".dbf"), z.read(base + ".shp")
    count, header, size = struct.unpack("<IHH", dbf[4:12])
    fields, o = [], 32
    while dbf[o] != 13:
        fields.append((dbf[o:o + 11].split(b"\0")[0].decode(), dbf[o + 16]))
        o += 32
    p = 100
    for i in range(count):
        at_, row = header + i * size + 1, {}
        for name, length in fields:
            row[name] = dbf[at_:at_ + length].decode("utf-8", "replace").strip("\0 ")
            at_ += length
        length = struct.unpack(">i", shp[p + 4:p + 8])[0] * 2
        body = shp[p + 8:p + 8 + length]
        p += 8 + length
        rings = []
        if struct.unpack("<i", body[:4])[0] == 5:
            parts, points = struct.unpack("<ii", body[36:44])
            starts = list(struct.unpack(f"<{parts}i", body[44:44 + 4 * parts])) + [points]
            xy = np.frombuffer(body, "<f8", points * 2, 44 + 4 * parts).reshape(-1, 2)
            rings = [xy[a:b] for a, b in zip(starts, starts[1:])]
        yield row["iso_a2"], row["iso_3166_2"], rings


def rasterise(path, zone_of):
    """The zone number of every cell's centre, row 0 at 90 S."""
    height, width = 180 * PER_DEGREE, 360 * PER_DEGREE
    cells = np.full((height, width), NONE, np.uint16)
    lats = -90 + (np.arange(height) * 2 + 1) / (2 * PER_DEGREE)
    lons = -180 + (np.arange(width) * 2 + 1) / (2 * PER_DEGREE)
    for country, code, rings in records(path):
        if not rings or country in ("AQ", "HM"):   # nobody lives there
            continue
        crossings = {}
        for ring in rings:
            x0, y0, x1, y1 = ring[:-1, 0], ring[:-1, 1], ring[1:, 0], ring[1:, 1]
            lo, hi = np.minimum(y0, y1), np.maximum(y0, y1)
            a, b = np.searchsorted(lats, lo, "right"), np.searchsorted(lats, hi, "right")   # lo < lat <= hi
            for k in np.nonzero(b > a)[0]:
                for r in range(a[k], b[k]):
                    crossings.setdefault(r, []).append(x0[k] + (lats[r] - y0[k]) * (x1[k] - x0[k]) / (y1[k] - y0[k]))
        for r, xs in crossings.items():
            xs.sort()
            for w, e in zip(xs[::2], xs[1::2]):
                a, b = np.searchsorted(lons, w), np.searchsorted(lons, e)
                for c in range(a, b):
                    cells[r, c] = zone_of(country, code, lats[r], lons[c])
        for ring in rings:   # an island smaller than a cell
            r = min(height - 1, int((ring[0, 1] + 90) * PER_DEGREE))
            c = min(width - 1, int((ring[0, 0] + 180) * PER_DEGREE))
            if cells[r, c] == NONE:
                cells[r, c] = zone_of(country, code, lats[r], lons[c])
    return cells


def grow(cells):
    """Gives the sea and lakes beside the land its clocks, a cell at a time; west, east, south, then north decide a tie."""
    for _ in range(REACH):
        padded = np.pad(cells, ((1, 1), (0, 0)), constant_values=NONE)
        new = cells.copy()
        for near in (np.roll(cells, 1, 1), np.roll(cells, -1, 1), padded[:-2], padded[2:]):
            new = np.where((new == NONE) & (near != NONE), near, new)
        cells = new
    return cells


def main(source, output):
    listed = first_zones()
    names, numbers = [], {}
    parts = {}
    for p in PARTS:
        parts.setdefault(p[0], []).append(p)

    def number(name):
        if name not in numbers:
            numbers[name] = len(names)
            names.append(name)
        return numbers[name]

    cache = {}

    def zone_of(country, code, lat, lon):
        key = (country, code)
        if key not in cache:
            zone = STATES.get(code) or COUNTRIES.get(country) or listed.get(country)
            if zone is None and country == "-1":   # reefs and islets without people
                return NONE
            if zone is None:
                raise SystemExit(f"No zone for {country} {code}")
            cache[key] = zone, parts.get(code, []) + parts.get(country, [])
        zone, boxes = cache[key]
        for _, south, north, west, east, other in boxes:
            if south <= lat <= north and west <= lon <= east:
                zone = other
        return number(zone)

    cells = rasterise(source, zone_of)
    cells = grow(cells)
    # By name, so the table does not hang on the order of the shapes.
    order = sorted(range(len(names)), key=lambda i: names[i])
    remap = np.full(65536, NONE, np.uint16)
    for new, old in enumerate(order):
        remap[old] = new
    cells = remap[cells]
    out = bytearray(b"OSTZ") + struct.pack("<IHH", 1, PER_DEGREE, len(names))
    for i in order:
        offset, rule = clocks(names[i])
        name = names[i].encode()
        out += struct.pack("<B", len(name)) + name + struct.pack("<hB", offset, RULES.index(rule))
        print(names[i], offset, rule)
    for row in cells:
        starts = np.concatenate(([0], np.nonzero(row[1:] != row[:-1])[0] + 1))
        lengths = np.diff(np.concatenate((starts, [len(row)]))).astype("<u2")
        out += struct.pack("<H", len(starts)) + lengths.tobytes() + row[starts].astype("<u2").tobytes()
    data = zlib.compress(bytes(out), 9)[2:-4]  # raw deflate
    pathlib.Path(output).write_bytes(data)
    import hashlib
    print(f"{len(names)} zones, {len(out)} bytes, {len(data)} deflated, sha256 of the table {hashlib.sha256(out).hexdigest()}")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
