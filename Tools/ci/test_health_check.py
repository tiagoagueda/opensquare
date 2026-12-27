#!/usr/bin/env python3
"""Tests of Tools/ci/health_check.py against a fake server on this machine (issue #1020).

    python3 Tools/ci/test_health_check.py

Nothing leaves the machine: one local HTTP server plays Forgejo, GitHub, the
website, the relay and Weblate.
"""

import datetime
import http.server
import io
import json
import os
import sys
import threading
import unittest
from contextlib import redirect_stdout

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import health_check as hc  # noqa: E402

UTC = datetime.timezone.utc
NOW = datetime.datetime(2026, 12, 15, 12, 0, tzinfo=UTC)
SHA_A = "a" * 40
SHA_B = "b" * 40


class Fake:
    """What the fake server answers: path -> (status, headers, body), and the requests it got."""

    def __init__(self):
        self.routes = {}
        self.requests = []


class Handler(http.server.BaseHTTPRequestHandler):
    fake = None

    def log_message(self, *args):
        pass

    def _answer(self):
        length = int(self.headers.get("Content-Length") or 0)
        body = self.rfile.read(length) if length else b""
        self.fake.requests.append((self.command, self.path, dict(self.headers), body))
        route = self.fake.routes.get(self.path.split("?")[0], (404, {}, b"not found"))
        if self.command == "POST" and (self.command, self.path.split("?")[0]) in self.fake.routes:
            route = self.fake.routes[(self.command, self.path.split("?")[0])]
        status, headers, payload = route
        if not isinstance(payload, bytes):
            payload = json.dumps(payload).encode("utf-8")
        self.send_response(status)
        for k, v in headers.items():
            self.send_header(k, v)
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        self.wfile.write(payload)

    do_GET = _answer
    do_POST = _answer


class HealthTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.fake = Fake()
        Handler.fake = cls.fake
        cls.server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        cls.url = "http://127.0.0.1:%d" % cls.server.server_port
        threading.Thread(target=cls.server.serve_forever, daemon=True).start()

    @classmethod
    def tearDownClass(cls):
        cls.server.shutdown()

    def setUp(self):
        self.fake.routes.clear()
        self.fake.requests.clear()
        self.saved = dict(os.environ)
        for key in list(os.environ):
            if key.startswith(("FORGEJO_", "GITHUB_", "GH_", "WEBSITE_", "RELAY_", "WEBLATE_", "TEMPLATE", "MIRROR_", "TOKEN_")):
                del os.environ[key]
        os.environ.update({
            "FORGEJO_URL": self.url, "FORGEJO_REPO": "me/game", "MIRROR_API_URL": self.url + "/gh",
            "MIRROR_REPO": "me/mirror", "WEBSITE_URL": self.url + "/site/", "RELAY_URL": self.url + "/relay",
            "WEBLATE_URL": self.url + "/weblate", "GH_RELEASE_TOKEN": "secret-token-value",
        })

    def tearDown(self):
        os.environ.clear()
        os.environ.update(self.saved)

    def run_check(self, name, *args):
        out = io.StringIO()
        with redirect_stdout(out):
            code = hc.main([name, *args])
        return code, out.getvalue()

    # ---- the mirror

    def test_mirror_verdict(self):
        t = NOW - datetime.timedelta(hours=3)
        self.assertTrue(hc.mirror_verdict(SHA_A, t, SHA_A, NOW, 12)[0])
        self.assertTrue(hc.mirror_verdict(SHA_A, t, SHA_B, NOW, 12)[0])
        self.assertFalse(hc.mirror_verdict(SHA_A, NOW - datetime.timedelta(hours=30), SHA_B, NOW, 12)[0])

    def mirror_routes(self, forgejo_sha, github_sha, hours_old, mirrors=None):
        when = (NOW - datetime.timedelta(hours=hours_old)).strftime("%Y-%m-%dT%H:%M:%SZ")
        self.fake.routes["/api/v1/repos/me/game/branches/main"] = (200, {}, {"commit": {"id": forgejo_sha, "timestamp": when}})
        self.fake.routes["/gh/repos/me/mirror/commits/main"] = (200, {}, {"sha": github_sha})
        if mirrors is not None:
            self.fake.routes["/api/v1/repos/me/game/push_mirrors"] = (200, {}, mirrors)

    def test_mirror_in_step_passes(self):
        self.mirror_routes(SHA_A, SHA_A, 100)
        self.assertEqual(hc.check_mirror(NOW)[:6], "main i")

    def test_mirror_far_behind_fails(self):
        self.mirror_routes(SHA_A, SHA_B, 100)
        code, out = self.run_check("mirror")
        self.assertEqual(code, 1)
        self.assertIn("FAIL mirror", out)

    def test_mirror_reads_the_push_mirrors_last_error(self):
        os.environ["FORGEJO_TOKEN"] = "forgejo-secret"
        self.mirror_routes(SHA_A, SHA_A, 1, [{"last_error": "authentication failed\nmore"}])
        with self.assertRaises(hc.Failure) as caught:
            hc.check_mirror(NOW)
        self.assertIn("authentication failed", str(caught.exception))
        self.assertNotIn("more", str(caught.exception))

    # ---- the release token

    def test_token_verdict(self):
        self.assertFalse(hc.token_verdict(401, None, NOW, 30)[0])
        self.assertFalse(hc.token_verdict(500, None, NOW, 30)[0])
        self.assertTrue(hc.token_verdict(200, None, NOW, 30)[0])
        self.assertTrue(hc.token_verdict(200, "2027-03-01 10:00:00 UTC", NOW, 30)[0])
        ok, message = hc.token_verdict(200, "2026-12-30 10:00:00 UTC", NOW, 30)
        self.assertFalse(ok)
        self.assertIn("15 days", message)
        self.assertFalse(hc.token_verdict(200, "2026-12-01 10:00:00 UTC", NOW, 30)[0])

    def test_token_reads_the_header_and_never_prints_the_token(self):
        self.fake.routes["/gh/repos/me/mirror"] = (200, {"github-authentication-token-expiration": "2026-12-20 00:00:00 UTC"}, {})
        code, out = self.run_check("token")
        self.assertEqual(code, 1)
        self.assertNotIn("secret-token-value", out)
        auth = self.fake.requests[0][2].get("Authorization")
        self.assertEqual(auth, "Bearer secret-token-value")

    def test_token_missing_fails(self):
        del os.environ["GH_RELEASE_TOKEN"]
        code, out = self.run_check("token")
        self.assertEqual(code, 1)
        self.assertIn("GH_RELEASE_TOKEN is not set", out)

    # ---- the website

    def test_website(self):
        page = b'<a class="button" href="https://github.com/me/mirror/releases/latest">Download</a>'
        self.fake.routes["/site/"] = (200, {}, page)
        self.fake.routes["/gh/repos/me/mirror/releases/latest"] = (200, {}, {"tag_name": "v1", "assets": [{"name": "a.zip"}]})
        self.assertIn("1 file", hc.check_website())

    def test_website_before_any_release(self):
        self.fake.routes["/site/"] = (200, {}, b'<a href="x/releases/latest">d</a>')
        self.assertIn("no release", hc.check_website())

    def test_website_release_without_file_fails(self):
        self.fake.routes["/site/"] = (200, {}, b'<a href="x/releases/latest">d</a>')
        self.fake.routes["/gh/repos/me/mirror/releases/latest"] = (200, {}, {"tag_name": "v1", "assets": []})
        with self.assertRaises(hc.Failure):
            hc.check_website()

    def test_website_down_or_without_link_fails(self):
        self.assertEqual(self.run_check("website")[0], 1)
        self.fake.routes["/site/"] = (200, {}, b"<p>nothing</p>")
        self.assertEqual(self.run_check("website")[0], 1)

    # ---- the relay

    def test_relay(self):
        self.fake.routes["/relay/healthz"] = (200, {}, b"ok")
        self.fake.routes["/relay/api/challenge"] = (200, {}, {"algorithm": "SHA-256", "challenge": "abc", "salt": "s", "signature": "x"})
        self.assertEqual(self.run_check("relay")[0], 0)

    def test_relay_failures(self):
        self.fake.routes["/relay/healthz"] = (200, {}, b"not ok")
        self.assertEqual(self.run_check("relay")[0], 1)
        self.fake.routes["/relay/healthz"] = (200, {}, b"ok\n")
        self.fake.routes["/relay/api/challenge"] = (200, {}, {})
        self.assertEqual(self.run_check("relay")[0], 1)
        self.fake.routes["/relay/api/challenge"] = (502, {}, b"bad gateway")
        self.assertEqual(self.run_check("relay")[0], 1)

    # ---- Weblate

    def test_template_entries(self):
        pot = ('# header\nmsgid ""\nmsgstr ""\n"Content-Type: text/plain; charset=UTF-8\\n"\n\n'
               '#: a.cs\nmsgid "One"\nmsgstr ""\n\n'
               'msgctxt "menu"\nmsgid "One"\nmsgstr ""\n\n'
               'msgid ""\n"A long "\n"text"\nmsgstr ""\n\n'
               'msgid "Tree"\nmsgid_plural "Trees"\nmsgstr[0] ""\nmsgstr[1] ""\n\n'
               '#~ msgid "Gone"\n#~ msgstr ""\n')
        self.assertEqual(hc.template_entries(pot), 4)

    def test_weblate(self):
        template = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "StreamingAssets", "Languages", "opensquare.pot")
        with open(template, encoding="utf-8") as f:
            real = hc.template_entries(f.read())
        self.assertGreater(real, 100)
        self.fake.routes["/weblate/api/translations/opensquare/game/en_GB/"] = (200, {}, {"total": real})
        self.assertEqual(self.run_check("weblate")[0], 0)
        self.fake.routes["/weblate/api/translations/opensquare/game/en_GB/"] = (200, {}, {"total": real - 5})
        code, out = self.run_check("weblate")
        self.assertEqual(code, 1)
        self.assertIn("has not pulled", out)
        self.assertNotIn("Authorization", self.fake.requests[0][2])

    def test_weblate_sends_its_token_and_never_prints_it(self):
        path = "/weblate/api/translations/opensquare/game/en_GB/"
        os.environ["WEBLATE_TOKEN"] = "weblate-secret"
        self.fake.routes[path] = (200, {}, {"total": 1})
        code, out = self.run_check("weblate")
        self.assertEqual(code, 1)
        self.assertIn("has not pulled", out)
        self.assertNotIn("weblate-secret", out)
        self.assertEqual(self.fake.requests[0][2].get("Authorization"), "Token weblate-secret")

    def test_weblate_says_why_it_is_refused(self):
        path = "/weblate/api/translations/opensquare/game/en_GB/"
        self.fake.routes[path] = (401, {}, {})
        code, out = self.run_check("weblate")
        self.assertEqual(code, 1)
        self.assertIn("WEBLATE_TOKEN is not set", out)
        os.environ["WEBLATE_TOKEN"] = "weblate-secret"
        for status, words in ((401, "refuses WEBLATE_TOKEN"), (403, "may not view it"), (404, "may not view it"), (502, "HTTP 502")):
            self.fake.routes[path] = (status, {}, {})
            code, out = self.run_check("weblate")
            self.assertEqual(code, 1)
            self.assertIn(words, out)
            self.assertNotIn("weblate-secret", out)

    # ---- the report

    def test_report_opens_one_issue_then_comments(self):
        os.environ["FORGEJO_TOKEN"] = "forgejo-secret"
        self.fake.routes["/api/v1/repos/me/game/issues"] = (200, {}, [])
        self.fake.routes[("POST", "/api/v1/repos/me/game/issues")] = (201, {}, {"number": 9})
        self.assertEqual(self.run_check("report", "http://run")[0], 0)
        post = [r for r in self.fake.requests if r[0] == "POST"][0]
        self.assertEqual(json.loads(post[3])["title"], hc.ISSUE_TITLE)
        self.fake.requests.clear()
        self.fake.routes["/api/v1/repos/me/game/issues"] = (200, {}, [{"number": 9, "title": hc.ISSUE_TITLE}])
        self.fake.routes[("POST", "/api/v1/repos/me/game/issues/9/comments")] = (201, {}, {})
        self.assertEqual(self.run_check("report", "http://run")[0], 0)
        self.assertEqual([r[1] for r in self.fake.requests if r[0] == "POST"], ["/api/v1/repos/me/game/issues/9/comments"])

    def test_unknown_check_is_a_usage_error(self):
        self.assertEqual(self.run_check("nothing")[0], 64)


if __name__ == "__main__":
    unittest.main()
