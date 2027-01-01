#!/usr/bin/env python3
"""Tests of site/build.py (issues #855, #853). Standard library only.

    python3 site/test_build.py

Builds the site into temporary folders, with a sample docs/OUTREACH.md and
with none, and checks that the pitch texts land in their slots, that a
missing text becomes a placeholder, and that a broken link fails the build.
"""

import os
import tempfile
import unittest

import build

SAMPLE = """# Outreach

<!-- A comment the pages must not show. -->

## One-liner

SAMPLE-ONE-LINER, a city builder at **real scale**.

## Elevator pitch

SAMPLE-PITCH, with the [roadmap](ROADMAP.md) and `code`.

## Description (50 words)

SAMPLE-FIFTY.

## Description (150 words)

SAMPLE-ONE-FIFTY.

## Description (500 words)

SAMPLE-FIVE-HUNDRED.

- SAMPLE-LIST-ITEM

## Pillars

### SAMPLE-PILLAR-TITLE
SAMPLE-PILLAR-TEXT.

## Audiences

SAMPLE-AUDIENCES.

## FAQ

### SAMPLE-QUESTION?
SAMPLE-ANSWER.

## Voice

SAMPLE-VOICE.

## Later section

SAMPLE-LATER.
"""


def read(*parts):
    with open(os.path.join(*parts), encoding="utf-8") as f:
        return f.read()


class BuildTests(unittest.TestCase):
    def setUp(self):
        build.warnings.clear()
        self.tmp = tempfile.TemporaryDirectory()
        self.out = os.path.join(self.tmp.name, "out")

    def tearDown(self):
        self.tmp.cleanup()

    def test_texts_from_outreach_land_in_their_slots(self):
        path = os.path.join(self.tmp.name, "OUTREACH.md")
        with open(path, "w", encoding="utf-8") as f:
            f.write(SAMPLE)
        build.build(self.out, path, "v0.1.0-alpha")
        index = read(self.out, "index.html")
        press = read(self.out, "presskit", "index.html")
        for text in ("SAMPLE-ONE-LINER", "SAMPLE-PITCH", "SAMPLE-PILLAR-TITLE", "SAMPLE-PILLAR-TEXT",
                     "SAMPLE-QUESTION?", "SAMPLE-ANSWER", "v0.1.0-alpha"):
            self.assertIn(text, index)
        for text in ("SAMPLE-ONE-LINER", "SAMPLE-FIFTY", "SAMPLE-ONE-FIFTY", "SAMPLE-FIVE-HUNDRED",
                     "<li>SAMPLE-LIST-ITEM</li>"):
            self.assertIn(text, press)
        for text in ("SAMPLE-VOICE", "SAMPLE-LATER", "SAMPLE-AUDIENCES", "must not show"):
            self.assertNotIn(text, index + press)
        self.assertIn("<strong>real scale</strong>", index)
        self.assertIn('href="https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/ROADMAP.md"', index)
        self.assertNotIn("Coming soon:</strong> the 50-word", press)

    def test_missing_outreach_gives_placeholders(self):
        build.build(self.out, os.path.join(self.tmp.name, "absent.md"), "")
        index = read(self.out, "index.html")
        press = read(self.out, "presskit", "index.html")
        self.assertIn("Coming soon:</strong> the ideas the game is built on", index)
        self.assertIn("Coming soon:</strong> the 500-word description", press)
        self.assertNotIn('id="faq"', index)
        self.assertTrue(any("not found: the pitch texts are placeholders" in w for w in build.warnings))

    def test_every_page_carries_the_notice_and_no_external_resources(self):
        build.build(self.out, os.path.join(self.tmp.name, "absent.md"), "")
        for page in (("index.html",), ("presskit", "index.html")):
            text = read(self.out, *page)
            self.assertIn("Not affiliated.", text)
            self.assertNotRegex(text, r'src="(?:https?:)?//')
            self.assertNotRegex(text, r'<link rel="(?:stylesheet|icon)"[^>]*href="(?:https?:)?//')
            self.assertNotIn("<script", text)

    def test_broken_link_fails(self):
        build.build(self.out, os.path.join(self.tmp.name, "absent.md"), "")
        with open(os.path.join(self.out, "index.html"), "a", encoding="utf-8") as f:
            f.write('<a href="missing.html">x</a>')
        with self.assertRaises(SystemExit):
            build.check_links(self.out)

    def test_donations_show_newest_first_with_their_total(self):
        text = build.donations_html([{"month": "2026-12", "amount": "0.00"}, {"month": "2027-01", "amount": "1234.50"},
                                     {"month": "2027-02", "amount": "0.10"}])
        places = [text.index(t) for t in ("February 2027", "January 2027", "December 2026", "Total")]
        self.assertEqual(places, sorted(places))
        self.assertIn("<td>&euro;1,234.50</td>", text)
        self.assertIn('Total</th><td>&euro;1,234.60</td>', text)
        self.assertEqual(build.donations_html([]), "")

    def test_wrong_donations_stop_the_build(self):
        good = {"month": "2026-12", "amount": "0.00"}
        for entries in ([{"month": "2026-13", "amount": "0.00"}], [{"month": "December", "amount": "0.00"}],
                        [{"month": "2026-12", "amount": "0,00"}], [{"month": "2026-12", "amount": "-1.00"}],
                        [{"month": "2026-12"}], [good, good], [good, {"month": "2027-02", "amount": "0.00"}]):
            with self.subTest(entries=entries), self.assertRaises(SystemExit):
                build.donations_html(entries)

    def test_the_page_reports_the_donations(self):
        build.build(self.out, os.path.join(self.tmp.name, "absent.md"), "")
        index = read(self.out, "index.html")
        self.assertIn('id="donations"', index)
        self.assertIn("December 2026", index)

    def test_alt_text_comes_from_alts_file_or_from_the_name(self):
        path = os.path.join(self.tmp.name, "alts.txt")
        with open(path, "w", encoding="utf-8") as f:
            f.write("# no\n01-real-place.png|A real place, from above\nbad line\n02-x.png|\n")
        alts = build.load_alts(path)
        self.assertEqual(alts, {"01-real-place.png": "A real place, from above"})
        self.assertEqual(build.load_alts(os.path.join(self.tmp.name, "absent.txt")), {})
        self.assertEqual(build.alt_from_name("09-snow.png"), "Snow")


if __name__ == "__main__":
    unittest.main()
