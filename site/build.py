#!/usr/bin/env python3
"""Builds the project website and press kit into site/_out/ (issues #855, #853).

    python3 site/build.py                      # build into site/_out/
    python3 site/build.py --out DIR            # build somewhere else
    python3 site/build.py --release-tag v0.1.0-alpha
    python3 site/build.py --strict             # fail on any placeholder or warning

Sources, each text with one home:
- site/site.toml: facts, features, links and the donations of each month;
- docs/OUTREACH.md: the pitch texts, read by their level-2 headings
  (One-liner, Elevator pitch, Description (50/150/500 words), Pillars, FAQ;
  see HEADINGS). If the file or a heading is missing, the page shows a
  marked placeholder and the build prints a warning;
- FUNDING.md and docs/images/donate-bitcoin.svg: the ways to give;
- TRADEMARKS.md, "Not affiliated": the notice in every page's footer;
- Branding/: the icon, and the wordmark and banners when the brand kit has
  them;
- site/media/: an optional hero picture (hero.png, .jpg or .webp) and
  screenshots (site/media/screenshots/*). Missing ones show as placeholders.
  Git LFS pointer files (a checkout without LFS) count as missing.

The pages use no JavaScript, no cookies and nothing from another server.
Every relative link and picture in the output is checked to exist, so a
broken page fails the build. Standard library only (Python 3.11+).
"""

import argparse
import html
import os
import posixpath
import re
import shutil
import sys
import tomllib
import zipfile
from decimal import Decimal

SITE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(SITE)
FORGEJO_SRC = "https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/"
MARKER = ".site-build"

# docs/OUTREACH.md's level-2 headings this generator reads (the contract with
# issue #854), keyed by the slot they fill.
HEADINGS = {
    "one_liner": "One-liner",
    "elevator": "Elevator pitch",
    "desc_50": "Description (50 words)",
    "desc_150": "Description (150 words)",
    "desc_500": "Description (500 words)",
    "pillars": "Pillars",
    "audiences": "Audiences",
    "faq": "FAQ",
    "voice": "Voice",
}
WORD_TARGETS = {"desc_50": 50, "desc_150": 150, "desc_500": 500}
IMAGE_EXT = (".png", ".jpg", ".jpeg", ".webp", ".svg")
MONTHS = ("January", "February", "March", "April", "May", "June", "July", "August", "September",
          "October", "November", "December")
LFS_POINTER = b"version https://git-lfs.github.com/spec/v1"

warnings = []


def warn(message):
    warnings.append(message)


def esc(text):
    return html.escape(text, quote=True)


def read(path):
    with open(path, encoding="utf-8") as f:
        return f.read().replace("\r\n", "\n")


def is_real_file(path):
    """A file that exists and is not a Git LFS pointer left by a checkout without LFS."""
    if not os.path.isfile(path):
        return False
    with open(path, "rb") as f:
        return not f.read(len(LFS_POINTER)).startswith(LFS_POINTER)


# Markdown, the small part of it the docs use ---------------------------------

def inline(text, base="docs"):
    """Inline Markdown to HTML: code, links, bold and italics. Relative links
    are made absolute on Forgejo, resolved from the source file's folder."""
    codes = []

    def keep_code(m):
        codes.append("<code>" + esc(m.group(1)) + "</code>")
        return f"\x00{len(codes) - 1}\x00"

    text = re.sub(r"`([^`]+)`", keep_code, text)
    links = []

    def keep_link(m):
        return add_link(m.group(1), m.group(2).strip())

    def add_link(label, target):
        if not re.match(r"[a-z][a-z0-9+.-]*:|#|//", target, re.I):
            target = FORGEJO_SRC + posixpath.normpath(posixpath.join(base, target))
        links.append((label, target))
        return f"\x01{len(links) - 1}\x01"

    text = re.sub(r"\[([^\]]+)\]\(([^)\s]+)\)", keep_link, text)
    text = re.sub(r"<(https?://[^>\s]+)>", lambda m: add_link(m.group(1), m.group(1)), text)
    text = esc(text)
    text = re.sub(r"\*\*(.+?)\*\*", r"<strong>\1</strong>", text)
    text = re.sub(r"(?<![\w*])\*(?!\s)(.+?)(?<!\s)\*(?![\w*])", r"<em>\1</em>", text)
    text = re.sub(r"(?<!\w)_(?!\s)(.+?)(?<!\s)_(?!\w)", r"<em>\1</em>", text)
    text = re.sub(r"\x01(\d+)\x01", lambda m: '<a href="{1}">{0}</a>'.format(
        inline(links[int(m.group(1))][0], base), esc(links[int(m.group(1))][1])), text)
    # A link's label is formatted by a nested call, which leaves the code
    # spans of this call alone for this call to put back.
    return re.sub(r"\x00(\d+)\x00",
                  lambda m: codes[int(m.group(1))] if int(m.group(1)) < len(codes) else m.group(0), text)


def blocks(text, base="docs"):
    """Block Markdown to HTML: paragraphs, lists, quotes and level-4 headings."""
    out = []
    for chunk in re.split(r"\n\s*\n", text.strip()):
        lines = [l for l in chunk.split("\n") if l.strip()]
        if not lines:
            continue
        if all(l.startswith("> ") or l == ">" for l in lines):
            inner = "\n".join(l[2:] if l.startswith("> ") else "" for l in lines)
            out.append("<blockquote>" + blocks(inner, base) + "</blockquote>")
        elif re.match(r"[-*] ", lines[0]) or re.match(r"\d+[.)] ", lines[0]):
            ordered = bool(re.match(r"\d", lines[0]))
            items = []
            for l in lines:
                m = re.match(r"(?:[-*]|\d+[.)]) (.*)", l)
                if m:
                    items.append(m.group(1).strip())
                elif items:
                    items[-1] += " " + l.strip()
            tag = "ol" if ordered else "ul"
            out.append(f"<{tag}>" + "".join(f"<li>{inline(i, base)}</li>" for i in items) + f"</{tag}>")
        elif lines[0].startswith("#"):
            m = re.match(r"#+\s*(.*)", lines[0])
            out.append(f"<h4>{inline(m.group(1), base)}</h4>")
            if lines[1:]:
                out.append(blocks("\n".join(lines[1:]), base))
        else:
            out.append("<p>" + inline(" ".join(l.strip() for l in lines), base) + "</p>")
    return "\n".join(out)


def plain(text):
    """Markdown to plain text, for meta descriptions."""
    text = re.sub(r"\[([^\]]+)\]\([^)]*\)", r"\1", text)
    text = re.sub(r"[*_`>#]", "", text)
    return " ".join(text.split())


def sections(text, level):
    """Splits Markdown by headings of one level, outside code fences:
    a list of (title, body), and the text before the first heading."""
    marker = "#" * level + " "
    found, current, lead, fence = [], None, [], False
    for line in text.split("\n"):
        if line.lstrip().startswith("```"):
            fence = not fence
        if not fence and line.startswith(marker):
            current = [line[len(marker):].strip(), []]
            found.append(current)
        elif current is None:
            lead.append(line)
        else:
            current[1].append(line)
    return [(t, "\n".join(b).strip()) for t, b in found], "\n".join(lead).strip()


def key(title):
    return " ".join(title.lower().split())


# Sources ---------------------------------------------------------------------

def load_outreach(path):
    """docs/OUTREACH.md's sections by slot; None for each one missing."""
    found = {slot: None for slot in HEADINGS}
    if not os.path.isfile(path):
        warn(f"{os.path.relpath(path, REPO).replace(os.sep, '/')} not found: the pitch texts are placeholders")
        return found
    text = re.sub(r"<!--.*?-->", "", read(path), flags=re.S)
    by_title = {key(t): b for t, b in sections(text, 2)[0]}
    for slot, heading in HEADINGS.items():
        body = by_title.get(key(heading))
        if body:
            found[slot] = body
        elif slot != "voice":
            warn(f"docs/OUTREACH.md has no text under '## {heading}'")
    for slot, target in WORD_TARGETS.items():
        if found[slot]:
            words = len(plain(found[slot]).split())
            if not 0.7 * target <= words <= 1.3 * target:
                warn(f"'## {HEADINGS[slot]}' has {words} words")
    return found


def readme_first_paragraph():
    """README.md's first paragraph after its title: the fallback one-liner."""
    found, lead = sections(read(os.path.join(REPO, "README.md")), 1)
    text = found[0][1] if found else lead
    for chunk in re.split(r"\n\s*\n", text):
        if chunk.strip() and not chunk.lstrip().startswith((">", "<", "!", "[", "#")):
            return " ".join(chunk.split())
    return "An open-source city builder."


def load_funding():
    text = read(os.path.join(REPO, "FUNDING.md"))
    coffee = re.search(r"<(https://buymeacoffee\.com/[^>\s]+)>", text)
    bitcoin = re.search(r"## Bitcoin.*?```text\n\s*(\S+)\s*\n```", text, re.S)
    if not coffee or not bitcoin:
        sys.exit("site/build.py: FUNDING.md no longer has the Buy Me a Coffee link or the Bitcoin address")
    return coffee.group(1), bitcoin.group(1)


def load_notice():
    found = dict(sections(read(os.path.join(REPO, "TRADEMARKS.md")), 2)[0])
    body = found.get("Not affiliated", "")
    first = re.split(r"\n\s*\n", body.strip())[0] if body.strip() else ""
    if not first:
        sys.exit("site/build.py: TRADEMARKS.md has no 'Not affiliated' section")
    return "<strong>Not affiliated.</strong> " + inline(" ".join(first.split()), ".")


# Pieces of pages -------------------------------------------------------------

def placeholder(what, media=False):
    cls = "placeholder media" if media else "placeholder"
    return f'<div class="{cls}"><p><strong>Coming soon:</strong> {esc(what)}.</p></div>'


def text_or_placeholder(body, what):
    return blocks(body) if body else placeholder(what)


def titled_items(body):
    """### title + paragraph items (pillars), as cards."""
    items, lead = sections(body, 3)
    out = [blocks(lead)] if lead else []
    out.append('<div class="grid">')
    for title, text in items:
        out.append(f'<div class="card"><h3>{inline(title)}</h3>{blocks(text)}</div>')
    out.append("</div>")
    return "\n".join(out)


def faq_section(body):
    if not body:
        return ""
    items, lead = sections(body, 3)
    parts = [blocks(lead)] if lead else []
    for question, answer in items:
        parts.append(f"<details><summary>{inline(question)}</summary><div>{blocks(answer)}</div></details>")
    return ('<section id="faq" aria-labelledby="faq-title">\n  <div class="wrap">\n'
            '    <h2 id="faq-title">Questions</h2>\n' + "\n".join(parts) + "\n  </div>\n</section>")


def features_html(features):
    return '<div class="grid">' + "".join(
        f'<div class="card"><h3>{esc(f["title"])}</h3><p>{esc(f["text"])}</p></div>' for f in features) + "</div>"


def donations_html(donations):
    """The donations received, newest month first, with their total (issue #2114). The entries
    are oldest first; a wrong month or amount, a repeat or a month left out stops the build."""
    if not donations:
        return ""

    def wrong(what):
        sys.exit(f"site/build.py: site.toml's donations: {what}")

    rows, total, last = [], Decimal(0), None
    for entry in donations:
        month, amount = str(entry.get("month", "")), str(entry.get("amount", ""))
        m = re.fullmatch(r"([0-9]{4})-(0[1-9]|1[0-2])", month)
        if not m:
            wrong(f"'{month}' is not a month like 2026-12")
        if not re.fullmatch(r"[0-9]+\.[0-9]{2}", amount):
            wrong(f"the amount of {month}, '{amount}', is not one like 12.50")
        number = int(m.group(1)) * 12 + int(m.group(2)) - 1
        if last is not None and number != last + 1:
            wrong(f"{month} does not follow the month before it")
        last = number
        total += Decimal(amount)
        rows.append(f'<tr><th scope="row">{MONTHS[number % 12]} {m.group(1)}</th>'
                    f'<td>&euro;{Decimal(amount):,.2f}</td></tr>')
    return ('<h3 id="donations">Donations received</h3>'
            '<p class="dim narrow">Bitcoin and Buy Me a Coffee together, in euros, after their fees. '
            'Bitcoin is counted at its rate on the day it arrived. Each month is added once it is over.</p>'
            '<table class="donations"><thead><tr><th scope="col">Month</th><th scope="col">Received</th></tr></thead>'
            f'<tbody>{"".join(reversed(rows))}</tbody>'
            f'<tfoot><tr><th scope="row">Total</th><td>&euro;{total:,.2f}</td></tr></tfoot></table>')


def alt_from_name(filename):
    stem = os.path.splitext(os.path.basename(filename))[0]
    stem = re.sub(r"^\d+[-_ ]*", "", stem)
    words = re.sub(r"[-_]+", " ", stem).strip()
    return (words[:1].upper() + words[1:]) if words else "Screenshot of OpenSquare"


def load_alts(path):
    """site/media/screenshots/alts.txt, one "file.png|what it shows" a line (Tools/showcase/shoot.ps1
    writes it with the pictures): the alt text of a screenshot, in place of one made from its name."""
    alts = {}
    if os.path.isfile(path):
        for line in read(path).splitlines():
            name, bar, alt = line.lstrip("\ufeff").partition("|")
            if bar and name.strip() and alt.strip():
                alts[name.strip()] = alt.strip()
    return alts


# Build -----------------------------------------------------------------------

class Media:
    """Copies files into out/media/ and remembers what came out."""

    def __init__(self, out):
        self.out = out
        self.dir = os.path.join(out, "media")
        os.makedirs(self.dir, exist_ok=True)

    def add(self, source, name=None):
        if not is_real_file(source):
            return None
        name = name or os.path.basename(source)
        shutil.copyfile(source, os.path.join(self.dir, name))
        return "media/" + name


def fill(template, values, label):
    def put(m):
        if m.group(1) not in values:
            sys.exit(f"site/build.py: {label} uses {{{{{m.group(1)}}}}}, which the generator does not fill")
        return values[m.group(1)]
    return re.sub(r"\{\{(\w+)\}\}", put, template)


def build(out, outreach_path, release_tag):
    config = tomllib.loads(read(os.path.join(SITE, "site.toml")))
    links = config["links"]
    name = config["name"]
    texts = load_outreach(outreach_path)
    coffee, bitcoin = load_funding()
    notice = load_notice()

    if os.path.isdir(out):
        if os.listdir(out) and not os.path.isfile(os.path.join(out, MARKER)):
            sys.exit(f"site/build.py: {out} is not empty and was not made by this script; not deleting it")
        shutil.rmtree(out)
    os.makedirs(os.path.join(out, "style"))
    os.makedirs(os.path.join(out, "presskit"))
    open(os.path.join(out, MARKER), "w").close()
    for css in ("brand.css", "site.css"):
        shutil.copyfile(os.path.join(SITE, "style", css), os.path.join(out, "style", css))

    media = Media(out)
    icon = os.path.join(REPO, "Branding", "Icon")
    icon_svg = media.add(os.path.join(icon, "icon.svg"), "icon.svg")
    icon_small = media.add(os.path.join(icon, "icon-small.svg"), "icon-small.svg")
    icon_pngs = [p for p in (media.add(os.path.join(icon, "png", f"icon-{s}.png")) for s in (512, 1024)) if p]
    qr = media.add(os.path.join(REPO, "docs", "images", "donate-bitcoin.svg"), "donate-bitcoin.svg")
    if not (icon_svg and icon_small and qr):
        sys.exit("site/build.py: Branding/Icon/icon.svg, icon-small.svg or docs/images/donate-bitcoin.svg is missing")

    def brand_files(folder):
        path = os.path.join(REPO, "Branding", folder)
        if not os.path.isdir(path):
            return []
        return [p for p in (media.add(os.path.join(path, f)) for f in sorted(os.listdir(path))
                            if f.lower().endswith(IMAGE_EXT)) if p]

    wordmarks = brand_files("Wordmark")
    banners = brand_files("Banners")
    if not wordmarks:
        warn("Branding/Wordmark/ has no pictures: the press kit shows a wordmark placeholder")

    hero_src = next((os.path.join(SITE, "media", "hero" + e) for e in (".png", ".jpg", ".jpeg", ".webp")
                     if is_real_file(os.path.join(SITE, "media", "hero" + e))), None)
    hero = media.add(hero_src, "hero" + os.path.splitext(hero_src)[1]) if hero_src else None
    if not hero:
        warn("site/media/hero.png not found: the hero shows the icon")

    shots_dir = os.path.join(SITE, "media", "screenshots")
    shots = []
    if os.path.isdir(shots_dir):
        alts = load_alts(os.path.join(shots_dir, "alts.txt"))
        for f in sorted(os.listdir(shots_dir)):
            if f.lower().endswith(IMAGE_EXT) and is_real_file(os.path.join(shots_dir, f)):
                os.makedirs(os.path.join(media.dir, "screenshots"), exist_ok=True)
                shutil.copyfile(os.path.join(shots_dir, f), os.path.join(media.dir, "screenshots", f))
                shots.append(("media/screenshots/" + f, alts.get(f) or alt_from_name(f)))
    shots_zip = None
    if shots:
        shots_zip = "media/opensquare-screenshots.zip"
        with zipfile.ZipFile(os.path.join(out, shots_zip), "w", zipfile.ZIP_STORED) as z:
            for path, _ in shots:
                z.write(os.path.join(out, path), "opensquare-screenshots/" + os.path.basename(path))
    else:
        warn("site/media/screenshots/ has no pictures: the pages show a screenshots placeholder")
    if not links.get("trailer"):
        warn("site.toml has no trailer link: the pages show a trailer placeholder")
    contact = config.get("contact", "")
    if contact and contact != "CONTACT_ADDRESS":
        contact_html = (f'<a href="mailto:{esc(contact)}">{esc(contact)}</a>' if "@" in contact
                        else f'<a href="{esc(contact)}">{esc(contact)}</a>')
    else:
        contact_html = '<span class="placeholder-inline">the address is coming soon</span>'
        warn("site.toml has no contact address yet (CONTACT_ADDRESS)")

    def page(template, root, values, title, description, canonical, press=False):
        def rel(path):
            return root + path

        def hero_html():
            if hero:
                alt = esc(config.get("hero_alt", f"A city in {name}"))
                return f'<figure class="hero-media"><img src="{rel(hero)}" alt="{alt}" width="1280" height="720"></figure>'
            return (f'<div class="hero-art"><img src="{rel(icon_svg)}" alt="The {esc(name)} icon: a block of city '
                    'cut open to show the soil, pipes and tunnels under it" width="512" height="512"></div>')

        def screenshots_html():
            if not shots:
                return placeholder("screenshots from the first alpha", media=True)
            return '<div class="shots">' + "".join(
                f'<a href="{rel(p)}"><img src="{rel(p)}" alt="{esc(a)}" loading="lazy"></a>' for p, a in shots) + "</div>"

        def trailer_html():
            if links.get("trailer"):
                return (f'<p><a class="button secondary" href="{esc(links["trailer"])}">Watch the trailer</a> '
                        '<span class="dim">(opens on the video site)</span></p>')
            return placeholder("the trailer")

        brand = f'<img src="{rel(icon_small)}" alt="" width="36" height="36"><span class="wordmark">{esc(name)}</span>'
        og = next((b for b in banners if re.search(r"social|github|og", b, re.I) and b.endswith(".png")),
                  icon_pngs[0] if icon_pngs else None)
        # The links first, so a slot of the same name (trailer) replaces its bare URL.
        common = {k: esc(v) for k, v in links.items()}
        common.update({
            "root": root, "name": esc(name), "hero": hero_html(), "screenshots": screenshots_html(),
            "trailer": trailer_html(), "features": features_html(config["features"]),
            "contact": contact_html,
            "base_url": esc(config["base_url"]),
        })
        common.update(values)
        main = fill(read(os.path.join(SITE, "templates", template)), common, template)
        whole = fill(read(os.path.join(SITE, "templates", "page.html")), {
            "title": esc(title), "description": esc(description), "canonical": esc(canonical),
            "og_image": f'<meta property="og:image" content="{esc(config["base_url"] + og)}">' if og else "",
            "root": root, "brand": brand, "main": main, "notice": notice,
            "press_current": ' aria-current="page"' if press else "",
            "source": esc(links["source"]), "licence": esc(links["licence"]),
        }, "page.html")
        return re.sub(r"\n\s*\n+", "\n", whole)

    one_liner = texts["one_liner"] or readme_first_paragraph()
    if not texts["one_liner"]:
        warn("one-liner taken from README.md's first paragraph")
    description = plain(one_liner)

    support = (
        '<div class="support">'
        f'<div class="card"><h3>Buy Me a Coffee</h3><p>Give through buymeacoffee.com, in your browser.</p>'
        f'<p><a class="button primary" href="{esc(coffee)}">Buy Me a Coffee</a></p></div>'
        f'<div class="card"><h3>Bitcoin</h3><div class="qr"><img src="{qr}" alt="QR code for the project\'s Bitcoin '
        f'address" width="246" height="246"></div><code class="address">{esc(bitcoin)}</code>'
        '<p>Before sending, check that your wallet shows this address character for character. '
        'A payment sent to another address cannot be taken back.</p></div>'
        '</div>'
        f'<p class="dim narrow">Both go to the project\'s maintainer, for the servers, translation hosting and time '
        f'to work on the game. Buy Me a Coffee and the Bitcoin network take their own fees. Nothing in the game is '
        f'behind a donation. Thank you. More in <a href="{esc(links["funding"])}">FUNDING.md</a>.</p>'
        + donations_html(config.get("donations", [])))
    good_first = (f'<p>New here? Try a <a href="{esc(links["good_first_issues"])}">good first issue</a>.</p>'
                  if links.get("good_first_issues") else "")
    release = (f'<p>The latest release is <strong>{esc(release_tag)}</strong>.</p>' if release_tag else "")

    index = page("index.html", "", {
        "one_liner": f'<p class="lead">{inline(plain_paragraph(one_liner))}</p>',
        "elevator": blocks(texts["elevator"]) if texts["elevator"] else "",
        "pillars": titled_items(texts["pillars"]) if texts["pillars"] else placeholder("the ideas the game is built on"),
        "support": support, "good_first": good_first, "release": release, "faq": faq_section(texts["faq"]),
    }, f"{name}: an open-source city builder", description, config["base_url"])

    def facts_html():
        rows = "".join(f"<dt>{esc(f['label'])}</dt><dd>{esc(f['value'])}</dd>" for f in config["facts"])
        rows += f'<dt>Website</dt><dd><a href="{esc(config["base_url"])}">{esc(config["base_url"])}</a></dd>'
        rows += f'<dt>Source code</dt><dd><a href="{esc(links["source"])}">{esc(links["source"])}</a></dd>'
        return f'<dl class="facts">{rows}</dl>'

    def download(path, title, note):
        return (f'<div class="download"><div class="thumb"><img src="../{path}" alt=""></div>'
                f'<p><a href="../{path}" download>{esc(title)}</a></p><p class="dim">{esc(note)}</p></div>')

    logos = ['<div class="downloads">',
             download(icon_svg, "Icon (SVG)", "Master drawing, any size"),
             download(icon_small, "Small icon (SVG)", "For 16 to 32 pixels")]
    for p in icon_pngs:
        size = re.search(r"(\d+)", os.path.basename(p)).group(1)
        logos.append(download(p, f"Icon ({size} px PNG)", "Transparent corners"))
    for p in wordmarks:
        logos.append(download(p, "Wordmark: " + os.path.basename(p), "From the brand kit"))
    for p in banners:
        logos.append(download(p, "Banner: " + os.path.basename(p), "From the brand kit"))
    logos.append("</div>")
    if not wordmarks:
        logos.append(placeholder("the wordmark and banners from the brand kit"))
    shots_zip_html = (f'<p><a class="button primary" href="../{shots_zip}" download>All screenshots, full size (zip)</a></p>'
                      if shots_zip else "")

    presskit = page("presskit.html", "../", {
        "one_liner": f"<p>{inline(plain_paragraph(one_liner))}</p>" if texts["one_liner"] else placeholder("the one-line description"),
        "desc_50": text_or_placeholder(texts["desc_50"], "the 50-word description"),
        "desc_150": text_or_placeholder(texts["desc_150"], "the 150-word description"),
        "desc_500": text_or_placeholder(texts["desc_500"], "the 500-word description"),
        "facts": facts_html(), "logos": "\n".join(logos), "screenshots_zip": shots_zip_html,
    }, f"{name} press kit", f"Fact sheet, descriptions, screenshots and logos of {name}.",
        config["base_url"] + "presskit/", press=True)

    write(os.path.join(out, "index.html"), index)
    write(os.path.join(out, "presskit", "index.html"), presskit)
    check_links(out)


def plain_paragraph(text):
    """The first paragraph of a Markdown text, on one line."""
    return " ".join(re.split(r"\n\s*\n", text.strip())[0].split())


def write(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def check_links(out):
    """Every relative href and src must name a file of the output, and every
    #fragment an id in that file."""
    problems = []
    pages = {}
    for folder, _, files in os.walk(out):
        for f in files:
            if f.endswith(".html"):
                pages[os.path.normpath(os.path.join(folder, f))] = read(os.path.join(folder, f))
    for page_path, text in pages.items():
        for target in re.findall(r'(?:href|src)="([^"]*)"', text):
            target = html.unescape(target)
            if re.match(r"[a-z][a-z0-9+.-]*:|//", target, re.I):
                continue
            path, _, fragment = target.partition("#")
            dest = os.path.normpath(os.path.join(os.path.dirname(page_path), path)) if path else page_path
            if not os.path.isfile(dest):
                problems.append(f"{os.path.relpath(page_path, out)}: {target} does not exist")
            elif fragment and dest in pages and f'id="{fragment}"' not in pages[dest]:
                problems.append(f"{os.path.relpath(page_path, out)}: no id '{fragment}' in {path or 'the page'}")
    if problems:
        sys.exit("site/build.py: broken links in the output:\n  " + "\n  ".join(problems))


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", default=os.path.join(SITE, "_out"), help="output folder (default site/_out)")
    parser.add_argument("--outreach", default=os.path.join(REPO, "docs", "OUTREACH.md"),
                        help="the pitch texts (default docs/OUTREACH.md)")
    parser.add_argument("--release-tag", default="", help="the latest release's tag, shown by the download button")
    parser.add_argument("--strict", action="store_true", help="fail on any placeholder or warning")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    build(out, os.path.abspath(args.outreach), args.release_tag.strip())
    for w in warnings:
        print(f"warning: {w}")
    print(f"site/build.py: wrote {os.path.relpath(out, os.getcwd())} "
          f"({len(warnings)} warning{'s' if len(warnings) != 1 else ''})")
    if args.strict and warnings:
        sys.exit(1)


if __name__ == "__main__":
    main()
