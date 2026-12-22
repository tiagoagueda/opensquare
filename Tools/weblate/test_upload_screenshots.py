#!/usr/bin/env python3
"""Tests of Tools/weblate/upload_screenshots.py against a fake Weblate on this machine (issue #870).

    python3 Tools/weblate/test_upload_screenshots.py

A local HTTP server plays Weblate's API and records every call, so the whole
upload runs with no network and no key. Also checks the mapping from shown
texts to messages, and that a dry run sends nothing.
"""

import http.server
import io
import json
import os
import sys
import tempfile
import threading
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import upload_screenshots as us  # noqa: E402

TOKEN = "wlu_secret-screenshot-key-123"

POT = r'''# header
msgid ""
msgstr ""
"Content-Type: text/plain; charset=UTF-8\n"

#. a comment
#: Assets/OpenSquare/UI/A.cs:3
msgid "New game"
msgstr ""

#, csharp-format
msgid "Welcome to {0}"
msgstr ""

msgctxt "verb"
msgid "Load"
msgstr ""

msgid "Load"
msgstr ""

#, csharp-format
msgid "{0} household"
msgid_plural "{0} households"
msgstr[0] ""
msgstr[1] ""

msgid "{0}%"
msgstr ""

msgid ""
"Two lines "
"joined"
msgstr ""
'''

UNITS = [
    {"id": 11, "context": "", "source": ["New game"]},
    {"id": 12, "context": "", "source": ["Welcome to {0}"]},
    {"id": 13, "context": "verb", "source": ["Load"]},
    {"id": 14, "context": "", "source": ["Load"]},
    {"id": 15, "context": "", "source": ["{0} household", "{0} households"]},
]


class Fake:
    def __init__(self):
        self.calls = []        # (method, path, authorization)
        self.screenshots = []  # existing screenshots
        self.bodies = []

    def answer(self, method, path, body, headers):
        self.calls.append((method, path, headers.get("Authorization", "")))
        self.bodies.append(body)
        if method == "GET" and path.startswith("/api/translations/opensquare/game/en_GB/units/"):
            return 200, {"count": len(UNITS), "next": None, "results": UNITS}
        if method == "GET" and path.startswith("/api/screenshots/"):
            return 200, {"count": len(self.screenshots), "next": None, "results": self.screenshots}
        if method == "POST" and path == "/api/screenshots/":
            shot = {"name": "x", "url": "%s/api/screenshots/%d/" % (self.base, 40 + len(self.screenshots)), "units": []}
            name = body.split(b'name="name"\r\n\r\n')[1].split(b"\r\n")[0].decode("utf-8")
            shot["name"] = name
            self.screenshots.append(shot)
            return 201, shot
        if method == "POST" and path.endswith("/file/"):
            return 200, next(s for s in self.screenshots if path.startswith(s["url"].replace(self.base, "")))
        if method == "POST" and path.endswith("/units/"):
            unit = json.loads(body)["unit_id"]
            for s in self.screenshots:
                if path.startswith(s["url"].replace(self.base, "")):
                    s["units"].append("%s/api/units/%d/" % (self.base, unit))
            return 200, {}
        return 404, {"message": "no route for %s %s" % (method, path)}


def make_handler(fake):
    class Handler(http.server.BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def handle_any(self):
            length = int(self.headers.get("Content-Length") or 0)
            body = self.rfile.read(length) if length else b""
            status, payload = fake.answer(self.command, self.path, body, self.headers)
            data = json.dumps(payload).encode("utf-8")
            self.send_response(status)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

        do_GET = do_POST = handle_any

    return Handler


class MappingTests(unittest.TestCase):
    def test_parses_contexts_plurals_and_joined_lines(self):
        messages = us.parse_pot(POT)
        self.assertIn((None, "New game", None), messages)
        self.assertIn(("verb", "Load", None), messages)
        self.assertIn((None, "Load", None), messages)
        self.assertIn((None, "{0} household", "{0} households"), messages)
        self.assertIn((None, "Two lines joined", None), messages)
        self.assertNotIn((None, "", None), messages)

    def test_exact_pattern_and_unmatched(self):
        matcher = us.Matcher(us.parse_pot(POT))
        self.assertEqual(("exact", [(None, "New game")]), matcher.find("New game"))
        kind, found = matcher.find("Welcome to Lisbon")
        self.assertEqual(("pattern", [(None, "Welcome to {0}")]), (kind, found))
        self.assertEqual("pattern", matcher.find("12 households")[0])
        # The same English in two contexts links both.
        self.assertEqual([(None, "Load"), ("verb", "Load")], matcher.find("Load")[1])
        self.assertEqual((None, []), matcher.find("Zoomville Central"))
        self.assertEqual((None, []), matcher.find("42%"), "a placeholder-only message must not match everything")

    def test_sidecar_escapes(self):
        with tempfile.TemporaryDirectory() as d:
            path = os.path.join(d, "a.texts.txt")
            with open(path, "w", encoding="utf-8") as f:
                f.write("one\\ntwo\n\nback\\\\slash\none\\ntwo\nplain \\x\n")
            self.assertEqual(["one\ntwo", "back\\slash", "plain \\x"], us.read_texts(path))


class UploadTests(unittest.TestCase):
    def setUp(self):
        self.fake = Fake()
        self.server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), make_handler(self.fake))
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        self.base = self.fake.base = "http://127.0.0.1:%d" % self.server.server_address[1]
        self.dir = tempfile.TemporaryDirectory()
        self.pot = os.path.join(self.dir.name, "opensquare.pot")
        with open(self.pot, "w", encoding="utf-8") as f:
            f.write(POT)
        self.pictures = os.path.join(self.dir.name, "pictures")
        for size in ("1920x1080", "1366x768"):
            os.makedirs(os.path.join(self.pictures, size))
            with open(os.path.join(self.pictures, size, "menu.png"), "wb") as f:
                f.write(b"\x89PNG fake " * 50)
        with open(os.path.join(self.pictures, "1920x1080", "menu.texts.txt"), "w", encoding="utf-8") as f:
            f.write("New game\nWelcome to Lisbon\nLoad\nA name from a save\n")
        with open(os.path.join(self.pictures, "1920x1080", "alone.png"), "wb") as f:
            f.write(b"\x89PNG")  # no texts file: left out
        os.environ[us.TOKEN_VARIABLE] = TOKEN

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.dir.cleanup()
        os.environ.pop(us.TOKEN_VARIABLE, None)

    def run_tool(self, *extra, server=None):
        out = io.StringIO()
        args = us.argparse.Namespace(
            pictures=self.pictures, pot=self.pot, size="1920x1080", server=server or self.base, project="opensquare",
            component="game", source_language="en_GB", dry_run=False, verbose=True)
        for e in extra:
            setattr(args, e, True)
        code = us.run(args, out)
        return code, out.getvalue()

    def test_dry_run_sends_nothing_and_needs_no_token(self):
        os.environ.pop(us.TOKEN_VARIABLE)
        code, text = self.run_tool("dry_run")
        self.assertEqual(0, code)
        self.assertEqual([], self.fake.calls)
        self.assertIn("1 pictures with a texts file, 1 without one", text)
        self.assertIn("2 texts matched exactly, 1 by pattern, 1 not found", text)
        self.assertIn("A name from a save", text)

    def test_no_token_sends_nothing(self):
        os.environ.pop(us.TOKEN_VARIABLE)
        code, _ = self.run_tool()
        self.assertEqual(2, code)
        self.assertEqual([], self.fake.calls)

    def test_uploads_the_picture_and_links_its_messages(self):
        code, text = self.run_tool()
        self.assertEqual(0, code, text)
        self.assertNotIn(TOKEN, text)
        self.assertTrue(all(auth == "Token " + TOKEN for _, _, auth in self.fake.calls))
        self.assertEqual(1, len(self.fake.screenshots))
        shot = self.fake.screenshots[0]
        self.assertEqual("1920x1080/menu", shot["name"])
        linked = sorted(int(u.rstrip("/").rsplit("/", 1)[1]) for u in shot["units"])
        self.assertEqual([11, 12, 13, 14], linked)
        upload = [b for (m, p, _), b in zip(self.fake.calls, self.fake.bodies) if m == "POST" and p == "/api/screenshots/"][0]
        self.assertIn(b'name="project_slug"\r\n\r\nopensquare', upload)
        self.assertIn(b'name="component_slug"\r\n\r\ngame', upload)
        self.assertIn(b"\x89PNG fake", upload)

    def test_a_second_run_replaces_the_picture_and_links_only_new_messages(self):
        self.run_tool()
        with open(os.path.join(self.pictures, "1920x1080", "menu.texts.txt"), "a", encoding="utf-8") as f:
            f.write("3 households\n")
        self.fake.calls.clear()
        code, text = self.run_tool()
        self.assertEqual(0, code, text)
        self.assertEqual(1, len(self.fake.screenshots), "no second screenshot")
        self.assertFalse(any(m == "POST" and p == "/api/screenshots/" for m, p, _ in self.fake.calls))
        self.assertTrue(any(m == "POST" and p.endswith("/file/") for m, p, _ in self.fake.calls))
        links = [b for (m, p, _), b in zip(self.fake.calls, self.fake.bodies[-len(self.fake.calls):]) if m == "POST" and p.endswith("/units/")]
        self.assertEqual([{"unit_id": 15}], [json.loads(b) for b in links])

    def test_a_server_error_stops_with_a_message_that_has_no_token(self):
        self.fake.answer = lambda *a, **k: (500, {"message": "boom"})
        with self.assertRaises(us.UploadError) as caught:
            self.run_tool()
        self.assertNotIn(TOKEN, str(caught.exception))

    def test_refuses_a_plain_http_server_that_is_not_this_machine(self):
        with self.assertRaises(us.UploadError):
            self.run_tool(server="http://weblate.example.org")
        self.assertEqual([], self.fake.calls)

    def test_refuses_a_link_outside_the_server(self):
        weblate = us.Weblate(self.base, TOKEN, "opensquare", "game", "en_GB")
        with self.assertRaises(us.UploadError):
            weblate.request("GET", "http://127.0.0.1:1/api/screenshots/")
        with self.assertRaises(us.UploadError):
            weblate.request("GET", self.base + ".evil.example/api/")


if __name__ == "__main__":
    unittest.main()
