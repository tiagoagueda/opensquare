"""The calendar of festive lights and city events each region kit names (issues #761, #785).

Used by the generators that write region kits (regions/*.toml), so every kit's
`calendar` line comes from one table; the calendars themselves are written by
hand in core.festive/calendars/*.toml (docs/MODDING.md "Region calendars").
A kit left out here keeps the world's calendar.
"""

PACK = "core.festive"

CALENDARS = {
    "islamic": ("ae", "dz", "eg", "iq", "ir", "jo", "ly", "ma", "sa", "tn",      # the Middle East and North Africa
                "bn", "id", "my", "bd", "mv", "pk", "sn"),
    "china": ("cn", "hk", "tw", "east-asia", "sg", "vn"),                        # Tet falls with the Lunar New Year
    "japan": ("jp",),
    "korea": ("kr",),
    "south-east-asia": ("kh", "la", "mm", "th"),
    "india": ("in", "np", "south-asia"),
    "latin-america": ("ar", "br", "caribbean-left", "cl", "co", "latin-america", "mx", "pe"),
}


def calendar_lines(kit_id):
    """The kit's `calendar` line, as a list of none or one."""
    return [f'calendar = "{PACK}/{name}"' for name, kits in CALENDARS.items() if kit_id in kits]
