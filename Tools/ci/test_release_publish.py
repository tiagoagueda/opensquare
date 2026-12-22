#!/usr/bin/env python3
"""Tests of Tools/ci/release_publish.py against a fake GitHub and Forgejo on this machine (issue #1005).

    python3 Tools/ci/test_release_publish.py

A local HTTP server plays both APIs and records every call, so the publishing
half of a release runs end to end with no network and no token: the tag not
yet on GitHub, a draft left by an earlier run, replacing the zip, and a
server error answered again.
"""

import contextlib
import http.server
import io
import json
import os
import sys
import tempfile
import threading
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import release_publish as rp  # noqa: E402

TAG, VERSION = "v0.2.0", "0.2.0"
ZIP = "OpenSquare-0.2.0-windows-x64.zip"
SUMS = "OpenSquare-0.2.0-SHA256SUMS.txt"
SHA = "a" * 40
GH_TOKEN = "gh-secret-token-123"
FJ_TOKEN = "forgejo-secret-token-456"


class Fake:
    """The state of both servers and the calls made to them."""

    def __init__(self):
        self.calls = []
        self.tag_on_github = True
        self.commit_on_github = True
        self.releases = []          # GitHub releases (drafts included)
        self.forgejo_release = None
        self.fail_next = {}         # (method, path start) -> statuses to answer first
        self.uploads = []           # bodies of asset uploads

    def answer(self, method, path, body, headers):
        self.calls.append((method, path, headers.get("Authorization", "")))
        for (m, start), statuses in list(self.fail_next.items()):
            if m == method and path.startswith(start) and statuses:
                return statuses.pop(0), {"message": "try again"}
        gh = "/gh/repos/tiagoagueda/opensquare"
        fj = "/fj/api/v1/repos/tiagoagueda/opensquare"
        if method == "GET" and path == gh:
            return 200, {"full_name": "tiagoagueda/opensquare", "permissions": {"push": True}}
        if method == "GET" and path == fj:
            return 200, {"full_name": "tiagoagueda/opensquare"}
        if method == "GET" and path == gh + "/git/ref/tags/" + TAG:
            return (200, {"ref": "refs/tags/" + TAG}) if self.tag_on_github else (404, {"message": "Not Found"})
        if method == "GET" and path == gh + "/commits/" + SHA:
            return (200, {"sha": SHA}) if self.commit_on_github else (422, {"message": "No commit"})
        if method == "GET" and path.startswith(gh + "/releases?"):
            return 200, self.releases
        if method == "POST" and path == gh + "/releases":
            release = dict(json.loads(body), id=100 + len(self.releases), assets=[])
            self.releases.append(release)
            return 201, release
        if method == "DELETE" and path.startswith(gh + "/releases/assets/"):
            asset_id = int(path.rsplit("/", 1)[1])
            for r in self.releases:
                r["assets"] = [a for a in r["assets"] if a["id"] != asset_id]
            return 204, None
        if method == "POST" and path.startswith("/up/repos/tiagoagueda/opensquare/releases/"):
            release_id = int(path.split("/releases/")[1].split("/")[0])
            name = path.split("name=")[1]
            self.uploads.append(body)
            for r in self.releases:
                if r["id"] == release_id:
                    r["assets"].append({"id": 900 + len(self.uploads), "name": name})
            return 201, {"name": name}
        if method == "PATCH" and path.startswith(gh + "/releases/"):
            release_id = int(path.rsplit("/", 1)[1])
            for r in self.releases:
                if r["id"] == release_id:
                    r.update(json.loads(body))
                    r["html_url"] = "https://github.example/releases/" + TAG
                    return 200, r
            return 404, {"message": "Not Found"}
        if method == "GET" and path == fj + "/releases/tags/" + TAG:
            return (200, self.forgejo_release) if self.forgejo_release else (404, {"message": "Not Found"})
        if method == "POST" and path == fj + "/releases":
            self.forgejo_release = dict(json.loads(body), id=7, html_url="https://forgejo.example/releases/7")
            return 201, self.forgejo_release
        if method == "PATCH" and path == fj + "/releases/7":
            self.forgejo_release.update(json.loads(body))
            return 200, self.forgejo_release
        return 404, {"message": "no route for %s %s" % (method, path)}


def make_handler(fake):
    class Handler(http.server.BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def handle_any(self):
            length = int(self.headers.get("Content-Length") or 0)
            body = self.rfile.read(length) if length else b""
            status, payload = fake.answer(self.command, self.path, body, self.headers)
            data = b"" if payload is None else json.dumps(payload).encode("utf-8")
            self.send_response(status)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

        do_GET = do_POST = do_PATCH = do_DELETE = handle_any

    return Handler


class PublishTests(unittest.TestCase):
    def setUp(self):
        self.fake = Fake()
        self.server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), make_handler(self.fake))
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        base = "http://127.0.0.1:%d" % self.server.server_address[1]
        self.base = base
        self.saved = (rp.GITHUB_API, rp.GITHUB_UPLOADS, rp.time.sleep)
        rp.GITHUB_API, rp.GITHUB_UPLOADS = base + "/gh", base + "/up"
        rp.time.sleep = lambda seconds: None
        self.dir = tempfile.TemporaryDirectory()
        self.zip = os.path.join(self.dir.name, ZIP)
        with open(self.zip, "wb") as f:
            f.write(b"PK\x03\x04 the player " * 1000)
        self.notes = os.path.join(self.dir.name, "notes.md")
        with open(self.notes, "w", encoding="utf-8") as f:
            f.write("OpenSquare 0.2.0.\n\n## Download\n\nx\n\n## Changes since v0.1.0\n\n- a fix\n")
        os.environ["GH_RELEASE_TOKEN"] = GH_TOKEN
        os.environ["FORGEJO_TOKEN"] = FJ_TOKEN

    def tearDown(self):
        rp.GITHUB_API, rp.GITHUB_UPLOADS, rp.time.sleep = self.saved
        self.server.shutdown()
        self.server.server_close()
        self.dir.cleanup()
        os.environ.pop("GH_RELEASE_TOKEN", None)
        os.environ.pop("FORGEJO_TOKEN", None)

    def publish(self, *extra):
        out = io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(out):
            code = rp.main(["--tag", TAG, "--version", VERSION, "--zip", self.zip, "--notes", self.notes,
                            "--sha", SHA, "--prerelease", "false", "--wait-minutes", "0",
                            "--server", self.base + "/fj"] + list(extra))
        text = out.getvalue()
        self.assertNotIn(GH_TOKEN, text)
        self.assertNotIn(FJ_TOKEN, text)
        return code, text

    def test_a_first_publish(self):
        code, _ = self.publish()
        self.assertEqual(code, 0)
        release = self.fake.releases[0]
        self.assertFalse(release["draft"], "published once the zip is up")
        self.assertEqual(release["make_latest"], "true")
        self.assertNotIn("target_commitish", release)
        self.assertEqual([a["name"] for a in release["assets"]], [ZIP, SUMS], "the checksum file goes up last")
        with open(self.zip, "rb") as f:
            zip_bytes = f.read()
        self.assertEqual(self.fake.uploads[0], zip_bytes)
        # sha256sum's format, which the game's self-upgrade reads (issue #869).
        digest = rp.hashlib.sha256(zip_bytes).hexdigest()
        self.assertEqual(self.fake.uploads[1], ("%s  %s\n" % (digest, ZIP)).encode("ascii"))
        self.assertIn(digest, release["body"], "the notes carry the same value")
        self.assertIn("SHA-256 of %s" % ZIP, release["body"])
        self.assertEqual(self.fake.forgejo_release["body"], release["body"])
        # Each server got its own token, and only its own.
        for method, path, auth in self.fake.calls:
            want = "token " + FJ_TOKEN if path.startswith("/fj") else "Bearer " + GH_TOKEN
            self.assertEqual(auth, want, path)
        # The draft is made before the upload, and published after it.
        order = [(m, p.split("?")[0].rsplit("/", 1)[-1]) for m, p, _ in self.fake.calls if m != "GET"]
        self.assertEqual(order[0], ("POST", "releases"))
        self.assertEqual(order[1][0], "POST")
        self.assertEqual(order[2][0], "POST")
        self.assertEqual(order[3][0], "PATCH")

    def test_the_linux_archive_goes_up_beside_the_zip(self):
        linux = os.path.join(self.dir.name, "OpenSquare-0.2.0-linux-x64.tar.gz")
        with open(linux, "wb") as f:
            f.write(b"\x1f\x8b the linux player " * 500)
        code, _ = self.publish("--asset", linux)
        self.assertEqual(code, 0)
        release = self.fake.releases[0]
        self.assertEqual(sorted(a["name"] for a in release["assets"]), sorted([ZIP, "OpenSquare-0.2.0-linux-x64.tar.gz", SUMS]))
        self.assertEqual(len(self.fake.uploads), 3)
        sums = self.fake.uploads[2].decode("ascii").splitlines()
        self.assertEqual([line.split("  ")[1] for line in sums], [ZIP, "OpenSquare-0.2.0-linux-x64.tar.gz"])
        with open(linux, "rb") as f:
            self.assertEqual(sums[1].split("  ")[0], rp.hashlib.sha256(f.read()).hexdigest())
        self.assertIn("SHA-256 of OpenSquare-0.2.0-linux-x64.tar.gz", release["body"])
        self.assertIn("SHA-256 of %s" % ZIP, release["body"])

    def test_another_file_is_refused(self):
        other = os.path.join(self.dir.name, "other.tar.gz")
        with open(other, "wb") as f:
            f.write(b"x")
        code, _ = self.publish("--asset", other)
        self.assertEqual(code, 1)
        self.assertEqual(self.fake.calls, [], "nothing was sent")

    def test_the_tag_not_yet_on_github(self):
        self.fake.tag_on_github = False
        code, text = self.publish()
        self.assertEqual(code, 0)
        self.assertEqual(self.fake.releases[0]["target_commitish"], SHA)
        self.assertIn("making it there", text)

    def test_neither_tag_nor_commit_on_github(self):
        self.fake.tag_on_github = self.fake.commit_on_github = False
        with self.assertRaises(SystemExit) as stop:
            self.publish()
        self.assertIn("Synchronise now", str(stop.exception.code))
        self.assertEqual(self.fake.releases, [])
        self.assertIsNone(self.fake.forgejo_release)

    def test_a_draft_left_by_an_earlier_run_is_finished_and_its_zip_replaced(self):
        self.fake.releases.append({"id": 55, "tag_name": TAG, "draft": True, "name": "old", "body": "old",
                                   "assets": [{"id": 5, "name": ZIP}, {"id": 6, "name": "other.txt"}]})
        self.fake.forgejo_release = {"id": 7, "tag_name": TAG, "body": "old", "html_url": "x"}
        code, _ = self.publish()
        self.assertEqual(code, 0)
        self.assertEqual(len(self.fake.releases), 1, "no second release")
        release = self.fake.releases[0]
        self.assertFalse(release["draft"])
        self.assertEqual(sorted(a["name"] for a in release["assets"]), sorted([ZIP, "other.txt", SUMS]))
        self.assertTrue(any(m == "DELETE" and p.endswith("/assets/5") for m, p, _ in self.fake.calls))
        self.assertNotEqual(self.fake.forgejo_release["body"], "old", "the Forgejo release is updated")
        self.assertFalse(any(m == "POST" and p.startswith("/fj") for m, p, _ in self.fake.calls))

    def test_a_server_error_is_answered_again(self):
        self.fake.fail_next[("POST", "/up/")] = [502, 503]
        self.fake.fail_next[("POST", "/fj/")] = [500]
        code, text = self.publish()
        self.assertEqual(code, 0)
        self.assertEqual(text.count("trying again"), 3)
        with open(self.zip, "rb") as f:
            self.assertEqual(self.fake.uploads[0], f.read(), "the whole zip is sent again, from its start")
        self.assertEqual(len(self.fake.uploads), 2, "the zip and the checksum file")
        self.assertIsNotNone(self.fake.forgejo_release)

    def test_a_server_error_three_times_stops(self):
        self.fake.fail_next[("POST", "/gh/repos/tiagoagueda/opensquare/releases")] = [500, 500, 500]
        with self.assertRaises(rp.ApiError) as error:
            self.publish()
        self.assertEqual(error.exception.status, 500)

    def rehearse(self):
        out = io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(out):
            code = rp.main(["--tag", TAG, "--version", VERSION, "--sha", SHA, "--prerelease", "true",
                            "--rehearse", "--server", self.base + "/fj"])
        text = out.getvalue()
        self.assertNotIn(GH_TOKEN, text)
        self.assertNotIn(FJ_TOKEN, text)
        return code, text

    def test_a_rehearsal_only_reads(self):
        self.fake.releases.append({"id": 55, "tag_name": TAG, "draft": True, "assets": []})
        code, text = self.rehearse()
        self.assertEqual(code, 0)
        self.assertIn("nothing was published", text)
        self.assertIn("would update it", text)
        self.assertEqual({m for m, _, _ in self.fake.calls}, {"GET"}, "no write of any kind")
        self.assertEqual(len(self.fake.releases), 1)
        self.assertIsNone(self.fake.forgejo_release)

    def test_a_rehearsal_names_a_missing_mirror_tag(self):
        self.fake.tag_on_github = self.fake.commit_on_github = False
        code, text = self.rehearse()
        self.assertEqual(code, 1)
        self.assertIn("sync the push mirror", text)

    def test_a_rehearsal_needs_both_tokens(self):
        os.environ["FORGEJO_TOKEN"] = ""
        code, text = self.rehearse()
        self.assertEqual(code, 1)
        self.assertIn("FORGEJO_TOKEN is empty", text)
        os.environ["GH_RELEASE_TOKEN"] = ""
        calls = len(self.fake.calls)
        self.assertEqual(self.rehearse()[0], 1)
        self.assertEqual(len(self.fake.calls), calls, "no call without the GitHub token")

    def test_refusals_before_any_call(self):
        code, _ = self.publish("--github-repo", "tiagoagueda/opensquare")
        self.assertEqual(code, 0)
        calls = len(self.fake.calls)
        bad_zip = os.path.join(self.dir.name, "other.zip")
        with open(bad_zip, "wb") as f:
            f.write(b"x")
        out = io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(out):
            self.assertEqual(rp.main(["--tag", "v0.3.0", "--version", VERSION, "--zip", self.zip, "--notes", self.notes,
                                      "--sha", SHA, "--prerelease", "false"]), 1)
            self.assertEqual(rp.main(["--tag", TAG, "--version", VERSION, "--zip", bad_zip, "--notes", self.notes,
                                      "--sha", SHA, "--prerelease", "false"]), 1)
            os.environ["GH_RELEASE_TOKEN"] = ""
            self.assertEqual(rp.main(["--tag", TAG, "--version", VERSION, "--zip", self.zip, "--notes", self.notes,
                                      "--sha", SHA, "--prerelease", "false"]), 1)
        self.assertEqual(len(self.fake.calls), calls, "nothing was sent")


if __name__ == "__main__":
    unittest.main()
