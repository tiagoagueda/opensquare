#!/usr/bin/env python3
"""Put the HUD run's pictures on Weblate, linked to the texts they show (issue #870).

    python3 Tools/weblate/upload_screenshots.py --pictures Logs/screens/pictures --dry-run
    WEBLATE_TOKEN=... python3 Tools/weblate/upload_screenshots.py --pictures Logs/screens/pictures

The scripted HUD run (Tools/hudrun/screens.ps1) writes, beside each picture
`name.png`, a `name.texts.txt`: every text the picture shows, one per line
(a new line inside a text is written \\n, a backslash \\\\). This tool reads
the template (opensquare.pot), finds which message each shown text is, and
uploads the picture to Weblate with those messages linked. A text with no
placeholder matches its message exactly. A text with one ("Welcome to Lisbon")
is matched against the message's pattern ("Welcome to {0}"): partial and
honest, so the report counts those apart. Texts that match nothing (a name
from the saved game, a number) are listed and left out.

Dry run: reads nothing from the network and needs no token; prints the mapping.

The token is read from the environment variable WEBLATE_TOKEN and nowhere
else: never from a file or the command line, never printed. Use a key that is
limited to screenshots (docs/TRANSLATING.md, "Screenshots on Weblate"). The
server must be https (a local test server may be http on 127.0.0.1).
"""

import argparse
import json
import os
import re
import sys
import urllib.error
import urllib.parse
import urllib.request
import uuid

DEFAULT_SERVER = "https://translate.tiagoagueda.com"
TOKEN_VARIABLE = "WEBLATE_TOKEN"
CONTEXT_SEPARATOR = "\x04"

_PLACEHOLDER = re.compile(r"\{[0-9]+(?::[^}]*)?\}")
_ESCAPES = {"n": "\n", "t": "\t", "r": "\r", '"': '"', "\\": "\\"}


class UploadError(Exception):
    """A problem to tell the person running the tool, never carrying the token."""


# ---------- The template ----------

def _unquote(text):
    """A PO string literal's value (the part between the quotes)."""
    out = []
    i = 0
    while i < len(text):
        c = text[i]
        if c == "\\" and i + 1 < len(text):
            i += 1
            out.append(_ESCAPES.get(text[i], text[i]))
        else:
            out.append(c)
        i += 1
    return "".join(out)


def parse_pot(text):
    """The template's messages as (context or None, msgid, msgid_plural or None), header left out."""
    messages = []
    current = {}
    field = None

    def finish():
        if current.get("msgid"):
            messages.append((current.get("msgctxt"), current["msgid"], current.get("msgid_plural")))
        current.clear()

    for raw in text.splitlines():
        line = raw.strip()
        if not line or line.startswith("#"):
            if not line:
                finish()
                field = None
            continue
        m = re.match(r'^(msgctxt|msgid_plural|msgid|msgstr(?:\[\d+\])?)\s+"(.*)"$', line)
        if m:
            field = m.group(1)
            if field == "msgctxt" or field == "msgid":
                if field == "msgctxt" and "msgid" in current:
                    finish()
                if field == "msgid" and "msgid" in current:
                    finish()
            if not field.startswith("msgstr"):
                current[field] = _unquote(m.group(2))
            continue
        m = re.match(r'^"(.*)"$', line)
        if m and field is not None and not field.startswith("msgstr"):
            current[field] = current.get(field, "") + _unquote(m.group(1))
    finish()
    return messages


class Matcher:
    """Finds the message a shown text is: exactly, or by a message's pattern."""

    def __init__(self, messages):
        self.exact = {}      # text -> [(context, msgid)]
        self.patterns = []   # (prefix, suffix, regex, (context, msgid))
        for context, msgid, plural in messages:
            key = (context, msgid)
            for form in (msgid, plural):
                if not form:
                    continue
                if _PLACEHOLDER.search(form):
                    literal = _PLACEHOLDER.sub("", form)
                    if sum(ch.isalpha() for ch in literal) < 3:
                        continue  # "{0}%" would match everything
                    parts = _PLACEHOLDER.split(form)
                    regex = ".+?".join(re.escape(p) for p in parts)
                    self.patterns.append((parts[0], parts[-1], re.compile("^" + regex + "$", re.DOTALL), key))
                else:
                    self.exact.setdefault(form, []).append(key)

    def find(self, text):
        """(kind, [(context, msgid)]) with kind "exact", "pattern" or None."""
        if text in self.exact:
            return "exact", sorted(set(self.exact[text]), key=lambda k: (k[0] or "", k[1]))
        found = set()
        for prefix, suffix, regex, key in self.patterns:
            if text.startswith(prefix) and text.endswith(suffix) and regex.match(text):
                found.add(key)
        if found:
            return "pattern", sorted(found, key=lambda k: (k[0] or "", k[1]))
        return None, []


# ---------- The pictures ----------

def _unescape_line(line):
    """A sidecar line's text: \\n is a new line and \\\\ a backslash; anything else stays as written."""
    out = []
    i = 0
    while i < len(line):
        c = line[i]
        if c == "\\" and i + 1 < len(line) and line[i + 1] in "n\\":
            out.append("\n" if line[i + 1] == "n" else "\\")
            i += 2
        else:
            out.append(c)
            i += 1
    return "".join(out)


def read_texts(path):
    """The sidecar's texts, in order, without duplicates."""
    seen = []
    with open(path, "r", encoding="utf-8") as f:
        for raw in f:
            line = raw.rstrip("\n").rstrip("\r")
            if not line:
                continue
            text = _unescape_line(line)
            if text and text not in seen:
                seen.append(text)
    return seen


def find_pictures(folder, size=None):
    """(name, png path, texts path) for every picture with a sidecar; a picture without one is skipped."""
    found = []
    skipped = []
    for base, dirs, files in os.walk(folder):
        dirs.sort()
        for name in sorted(files):
            if not name.lower().endswith(".png"):
                continue
            png = os.path.join(base, name)
            rel = os.path.relpath(png, folder).replace(os.sep, "/")
            if size and size not in rel.split("/"):
                continue
            texts = png[:-4] + ".texts.txt"
            if os.path.isfile(texts):
                found.append((rel[:-4], png, texts))
            else:
                skipped.append(rel)
    return found, skipped


def map_picture(matcher, texts):
    """{"keys": [(context, msgid)], "exact": n, "pattern": n, "unmatched": [text]}."""
    keys = []
    result = {"exact": 0, "pattern": 0, "unmatched": []}
    for text in texts:
        kind, matches = matcher.find(text)
        if kind is None:
            result["unmatched"].append(text)
            continue
        result[kind] += 1
        for key in matches:
            if key not in keys:
                keys.append(key)
    result["keys"] = keys
    return result


# ---------- Weblate ----------

def _check_server(server):
    parts = urllib.parse.urlsplit(server)
    local = parts.hostname in ("127.0.0.1", "localhost")
    if parts.scheme != "https" and not (parts.scheme == "http" and local):
        raise UploadError("the server must be an https address: " + server)
    return server.rstrip("/")


class Weblate:
    def __init__(self, server, token, project, component, language):
        self.server = _check_server(server)
        self.token = token
        self.project = project
        self.component = component
        self.language = language

    def request(self, method, url, body=None, content_type=None):
        if not url.startswith(self.server + "/"):
            raise UploadError("refusing a link outside the server: " + url)
        req = urllib.request.Request(url, data=body, method=method)
        req.add_header("Authorization", "Token " + self.token)
        req.add_header("Accept", "application/json")
        req.add_header("User-Agent", "opensquare-screenshot-upload")
        if content_type:
            req.add_header("Content-Type", content_type)
        try:
            with urllib.request.urlopen(req, timeout=60) as response:
                data = response.read()
        except urllib.error.HTTPError as e:
            raise UploadError("%s %s: HTTP %d" % (method, url.replace(self.server, ""), e.code))
        except urllib.error.URLError as e:
            raise UploadError("%s %s: %s" % (method, url.replace(self.server, ""), e.reason))
        return json.loads(data) if data else None

    def pages(self, url):
        while url:
            page = self.request("GET", url)
            for item in page.get("results", []):
                yield item
            url = page.get("next")

    def units(self):
        """{(context or None, source): unit id} for the source language's units."""
        url = "%s/api/translations/%s/%s/%s/units/?page_size=1000" % (
            self.server, urllib.parse.quote(self.project), urllib.parse.quote(self.component), urllib.parse.quote(self.language))
        found = {}
        for unit in self.pages(url):
            source = unit.get("source") or [""]
            found[(unit.get("context") or None, source[0])] = unit["id"]
        return found

    def screenshots(self):
        """{name: screenshot} of this component's screenshots."""
        found = {}
        for shot in self.pages(self.server + "/api/screenshots/?page_size=1000"):
            if shot.get("component") and not shot["component"].rstrip("/").endswith("/%s/%s" % (self.project, self.component)):
                continue
            found[shot["name"]] = shot
        return found

    def upload(self, name, png, existing):
        fields = {}
        if existing is None:
            fields = {"name": name, "project_slug": self.project, "component_slug": self.component, "language_code": self.language}
            url = self.server + "/api/screenshots/"
        else:
            url = existing["file_url"] if existing.get("file_url") else existing["url"].rstrip("/") + "/file/"
        body, content_type = multipart(fields, "image", os.path.basename(png), png)
        return self.request("POST", url, body, content_type)

    def link(self, screenshot, unit_id):
        url = screenshot["url"].rstrip("/") + "/units/"
        self.request("POST", url, json.dumps({"unit_id": unit_id}).encode("utf-8"), "application/json")


def multipart(fields, file_field, file_name, file_path):
    boundary = uuid.uuid4().hex
    out = []
    for key, value in fields.items():
        out.append(("--%s\r\nContent-Disposition: form-data; name=\"%s\"\r\n\r\n%s\r\n" % (boundary, key, value)).encode("utf-8"))
    with open(file_path, "rb") as f:
        data = f.read()
    out.append(("--%s\r\nContent-Disposition: form-data; name=\"%s\"; filename=\"%s\"\r\nContent-Type: image/png\r\n\r\n"
                % (boundary, file_field, file_name)).encode("utf-8"))
    out.append(data)
    out.append(("\r\n--%s--\r\n" % boundary).encode("utf-8"))
    return b"".join(out), "multipart/form-data; boundary=" + boundary


def _linked_ids(screenshot):
    ids = set()
    for u in screenshot.get("units") or []:
        tail = str(u).rstrip("/").rsplit("/", 1)[-1]
        if tail.isdigit():
            ids.add(int(tail))
    return ids


# ---------- The run ----------

def run(args, out=sys.stdout):
    with open(args.pot, "r", encoding="utf-8") as f:
        matcher = Matcher(parse_pot(f.read()))
    pictures, skipped = find_pictures(args.pictures, args.size)
    out.write("%d pictures with a texts file" % len(pictures))
    if skipped:
        out.write(", %d without one (left out)" % len(skipped))
    out.write("\n")

    mapped = []
    for name, png, texts_path in pictures:
        result = map_picture(matcher, read_texts(texts_path))
        mapped.append((name, png, result))
        out.write("%s: %d texts matched exactly, %d by pattern, %d not found; %d messages linked\n" % (
            name, result["exact"], result["pattern"], len(result["unmatched"]), len(result["keys"])))
        if args.verbose:
            for text in result["unmatched"]:
                out.write("    not found: %s\n" % json.dumps(text, ensure_ascii=False))

    if args.dry_run:
        out.write("Dry run: nothing was sent.\n")
        return 0
    token = os.environ.get(TOKEN_VARIABLE, "").strip()
    if not token:
        out.write("Set %s to a Weblate key limited to screenshots (or use --dry-run).\n" % TOKEN_VARIABLE)
        return 2

    weblate = Weblate(args.server, token, args.project, args.component, args.source_language)
    units = weblate.units()
    existing = weblate.screenshots()
    uploaded = 0
    for name, png, result in mapped:
        ids = []
        for key in result["keys"]:
            unit = units.get(key)
            if unit is not None and unit not in ids:
                ids.append(unit)
        if not ids:
            out.write("%s: no message of it is on Weblate; skipped\n" % name)
            continue
        shot = weblate.upload(name, png, existing.get(name))
        have = _linked_ids(existing.get(name) or {})
        for unit in ids:
            if unit not in have:
                weblate.link(shot, unit)
        uploaded += 1
        out.write("%s: uploaded, %d messages linked\n" % (name, len(ids)))
    out.write("%d pictures uploaded.\n" % uploaded)
    return 0


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    p.add_argument("--pictures", required=True, help="the folder the HUD run wrote its pictures to")
    p.add_argument("--pot", default=os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..",
                                                 "Assets", "StreamingAssets", "Languages", "opensquare.pot"))
    p.add_argument("--size", default="1920x1080", help="only the pictures in a folder of this name ('' for all)")
    p.add_argument("--server", default=os.environ.get("WEBLATE_URL", DEFAULT_SERVER))
    p.add_argument("--project", default="opensquare")
    p.add_argument("--component", default="game")
    p.add_argument("--source-language", default="en_GB", help="the component's source language as Weblate writes it")
    p.add_argument("--dry-run", action="store_true", help="only print the mapping; no network, no token")
    p.add_argument("--verbose", action="store_true", help="list the texts that matched nothing")
    args = p.parse_args(argv)
    try:
        return run(args)
    except UploadError as e:
        print("error: %s" % e, file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
