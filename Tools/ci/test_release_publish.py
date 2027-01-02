#!/usr/bin/env python3
"""Tests of Tools/ci/release_publish.py against a fake GitHub and Forgejo on this machine (issue #1005).

    python3 Tools/ci/test_release_publish.py

A local HTTP server plays both APIs and records every call, so the publishing
half of a release runs end to end with no network and no token: the tag not
yet on GitHub, a draft left by an earlier run, replacing the zip, and a
server error answered again.
"""

import base64
import contextlib
import http.server
import io
import json
import os
import random
import re
import sys
import tempfile
import threading
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import release_publish as rp  # noqa: E402
import release_sign as rs  # noqa: E402

TAG, VERSION = "v0.2.0", "0.2.0"
ZIP = "OpenSquare-0.2.0-windows-x64.zip"
SUMS = "OpenSquare-0.2.0-SHA256SUMS.txt"
SHA = "a" * 40
GH_TOKEN = "gh-secret-token-123"
FJ_TOKEN = "forgejo-secret-token-456"


def probable_prime(bits, rng):
    """A probable prime, for a throw-away test key (Miller-Rabin)."""
    small = [p for p in range(3, 2000, 2) if all(p % q for q in range(3, int(p ** 0.5) + 1, 2))]
    while True:
        n = rng.getrandbits(bits) | (3 << (bits - 2)) | 1
        if any(n % p == 0 for p in small):
            continue
        d, r = n - 1, 0
        while d % 2 == 0:
            d, r = d // 2, r + 1
        for _ in range(8):
            x = pow(rng.randrange(2, n - 1), d, n)
            if x in (1, n - 1):
                continue
            for _ in range(r - 1):
                x = x * x % n
                if x == n - 1:
                    break
            else:
                break
        else:
            return n


class TestKey:
    """An RSA key made for one run of these tests, with a signer in a few lines."""

    def __init__(self, seed):
        rng = random.Random(seed)
        while True:
            p, q = probable_prime(1024, rng), probable_prime(1024, rng)
            if (p - 1) % 65537 and (q - 1) % 65537:
                break
        self.n, self.d = p * q, pow(65537, -1, (p - 1) * (q - 1))
        self.text = "rsa:AQAB:" + base64.b64encode(self.n.to_bytes(256, "big")).decode("ascii")
        self.fingerprint = rp.hashlib.sha256(self.text.encode("ascii")).hexdigest()

    def sign(self, version, platform, digest):
        tail = rp.SHA256_PREFIX + rp.hashlib.sha256(rp.signed_text(version, platform, digest).encode("utf-8")).digest()
        block = b"\x00\x01" + b"\xff" * (256 - len(tail) - 3) + b"\x00" + tail
        value = pow(int.from_bytes(block, "big"), self.d, self.n).to_bytes(256, "big")
        return "%s %s\n" % (self.fingerprint, base64.b64encode(value).decode("ascii"))


KEY, OTHER_KEY = TestKey(1), TestKey(2)
LINUX = "OpenSquare-0.2.0-linux-x64.tar.gz"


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
        self.contents = {}          # asset id -> bytes
        self.signer = KEY           # signs what is on the draft when the run looks for it; None: nobody does

    def sign(self, release):
        """What release_sign.py does, from another machine, between two looks of the run."""
        names = [a["name"] for a in release["assets"]]
        for asset in list(release["assets"]):
            if asset["name"].endswith((".zip", ".tar.gz")) and asset["name"] + ".sig" not in names:
                digest = rp.hashlib.sha256(self.contents[asset["id"]]).hexdigest()
                asset_id = 500 + len(self.contents)
                self.contents[asset_id] = self.signer.sign(VERSION, rp.platform_of(asset["name"]), digest).encode("ascii")
                release["assets"].append({"id": asset_id, "name": asset["name"] + ".sig"})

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
        if method == "GET" and path.startswith(gh + "/releases/assets/"):
            return 200, self.contents[int(path.rsplit("/", 1)[1])]
        if method == "GET" and re.fullmatch(re.escape(gh) + r"/releases/[0-9]+", path):
            release = next(r for r in self.releases if r["id"] == int(path.rsplit("/", 1)[1]))
            if self.signer:
                self.sign(release)
            return 200, release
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
                    self.contents[900 + len(self.uploads)] = body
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
            data = b"" if payload is None else payload if isinstance(payload, bytes) else json.dumps(payload).encode("utf-8")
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
        self.dir_of_source = rp.SIGNING_SOURCE
        self.dir = tempfile.TemporaryDirectory()
        self.zip = os.path.join(self.dir.name, ZIP)
        with open(self.zip, "wb") as f:
            f.write(b"PK\x03\x04 the player " * 1000)
        self.notes = os.path.join(self.dir.name, "notes.md")
        with open(self.notes, "w", encoding="utf-8") as f:
            f.write("OpenSquare 0.2.0.\n\n## Download\n\nx\n\n## Changes since v0.1.0\n\n- a fix\n")
        rp.SIGNING_SOURCE = os.path.join(self.dir.name, "ReleaseSigning.cs")
        with open(rp.SIGNING_SOURCE, "w", encoding="utf-8") as f:
            f.write('static readonly string[] s_Keys =\n{\n    "%s",\n};\n' % KEY.text)
        os.environ["GH_RELEASE_TOKEN"] = GH_TOKEN
        os.environ["FORGEJO_TOKEN"] = FJ_TOKEN

    def tearDown(self):
        rp.SIGNING_SOURCE = self.dir_of_source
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
                            "--sha", SHA, "--prerelease", "false", "--wait-minutes", "0", "--sign-minutes", "0",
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
        self.assertEqual([a["name"] for a in release["assets"]], [ZIP, SUMS, ZIP + ".sig"], "the checksum file goes up last, then it is signed")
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

    def test_notes_with_the_runners_address_publish_nothing(self):
        # Issue #2107.
        with open(self.notes, "a", encoding="utf-8") as f:
            f.write("\n[issues](http://server:3000/tiagoagueda/opensquare/issues)\n")
        code, text = self.publish()
        self.assertEqual(code, 1)
        self.assertIn("http://server:3000/tiagoagueda/opensquare/issues", text)
        self.assertEqual(self.fake.calls, [])

    def test_the_linux_archive_goes_up_beside_the_zip(self):
        linux = os.path.join(self.dir.name, "OpenSquare-0.2.0-linux-x64.tar.gz")
        with open(linux, "wb") as f:
            f.write(b"\x1f\x8b the linux player " * 500)
        code, _ = self.publish("--asset", linux)
        self.assertEqual(code, 0)
        release = self.fake.releases[0]
        self.assertEqual(sorted(a["name"] for a in release["assets"]), sorted([ZIP, LINUX, SUMS, ZIP + ".sig", LINUX + ".sig"]))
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
        self.assertEqual(sorted(a["name"] for a in release["assets"]), sorted([ZIP, "other.txt", SUMS, ZIP + ".sig"]))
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

    def digest(self):
        with open(self.zip, "rb") as f:
            return rp.hashlib.sha256(f.read()).hexdigest()

    def refuse_unsigned(self):
        with self.assertRaises(SystemExit) as stop:
            self.publish()
        self.assertIn("still a draft", str(stop.exception.code))
        self.assertTrue(self.fake.releases[0]["draft"], "nothing is published")
        self.assertIsNone(self.fake.forgejo_release)

    def test_nothing_is_published_unsigned_and_a_second_run_finishes(self):
        self.fake.signer = None
        self.refuse_unsigned()
        self.fake.signer = OTHER_KEY
        self.refuse_unsigned()
        self.fake.releases[0]["assets"] = [a for a in self.fake.releases[0]["assets"] if not a["name"].endswith(".sig")]
        self.fake.signer = KEY
        code, text = self.publish()
        self.assertEqual(code, 0)
        self.assertIn("Every archive is signed", text)
        self.assertFalse(self.fake.releases[0]["draft"])
        self.assertIsNotNone(self.fake.forgejo_release)

    def test_a_public_release_never_gets_other_archives(self):
        self.fake.fail_next[("POST", "/fj/")] = [403]
        with self.assertRaises(rp.ApiError):
            self.publish()
        release = self.fake.releases[0]
        self.assertFalse(release["draft"], "GitHub is out, Forgejo is not")
        before = json.dumps(release, sort_keys=True)
        with open(self.zip, "rb") as f:
            built = f.read()
        with open(self.zip, "wb") as f:
            f.write(built + b"another build")
        calls = len(self.fake.calls)
        with self.assertRaises(SystemExit) as stop:
            self.publish()
        self.assertIn("Nothing was changed", str(stop.exception.code))
        self.assertEqual({m for m, _, _ in self.fake.calls[calls:]}, {"GET"})
        self.assertEqual(json.dumps(release, sort_keys=True), before)
        # The same archives again: what was left is done, and nothing is uploaded twice.
        with open(self.zip, "wb") as f:
            f.write(built)
        uploads = len(self.fake.uploads)
        self.assertEqual(self.publish()[0], 0)
        self.assertEqual(len(self.fake.uploads), uploads)
        self.assertIsNotNone(self.fake.forgejo_release)

    def test_a_dropped_connection_does_not_end_the_wait(self):
        real, falls = rp.unsigned, [rp.http.client.RemoteDisconnected("gone"), rp.ApiError(404, "replaced"), TimeoutError("slow")]

        def flaky(*args):
            if falls:
                raise falls.pop(0)
            return real(*args)

        rp.unsigned = flaky
        try:
            code, text = self.publish("--sign-minutes", "5")
        finally:
            rp.unsigned = real
        self.assertEqual(code, 0)
        self.assertEqual(text.count("GitHub did not answer"), 3)

    def test_every_key_the_game_lists_must_sign(self):
        keys = rp.game_keys('"%s", "%s"' % (KEY.text, OTHER_KEY.text))
        old, new = (k.sign(VERSION, "windows-x64", "a" * 64) for k in (KEY, OTHER_KEY))
        self.assertIsNone(rp.signature_problem(old + new, VERSION, "windows-x64", "a" * 64, keys))
        self.assertIn("no line of the key", rp.signature_problem(new, VERSION, "windows-x64", "a" * 64, keys))
        one = b"# OpenSquare package signing key. PRIVATE\nformat = 1\n"
        self.assertEqual(rs.split_keys(one + one), [one, one])
        self.assertEqual(rs.split_keys(one), [one])

    def test_the_run_prints_what_to_sign(self):
        _, text = self.publish()
        self.assertIn("release_sign.py --tag %s --sha256 windows-x64=%s" % (TAG, self.digest()), text)

    def test_a_signature_of_another_file_version_or_system_is_refused(self):
        keys = rp.game_keys('"%s"' % KEY.text)
        good = KEY.sign(VERSION, "windows-x64", "a" * 64)
        self.assertIsNone(rp.signature_problem(good, VERSION, "windows-x64", "a" * 64, keys))
        self.assertIsNone(rp.signature_problem(good + OTHER_KEY.sign(VERSION, "windows-x64", "a" * 64), VERSION, "windows-x64", "a" * 64, keys))
        for version, platform, digest in (("0.2.1", "windows-x64", "a" * 64), (VERSION, "linux-x64", "a" * 64), (VERSION, "windows-x64", "b" * 64)):
            self.assertIn("does not fit", rp.signature_problem(good, version, platform, digest, keys))
        for bad in ("", "\n", "<html>", good + "x\n", good.upper(), "a" * 9000, good[:64] + " AAAA\n", OTHER_KEY.sign(VERSION, "windows-x64", "a" * 64)):
            self.assertIsNotNone(rp.signature_problem(bad, VERSION, "windows-x64", "a" * 64, keys), bad[:80])

    def test_the_game_and_the_scripts_agree(self):
        """The key in the game, and a line ossign made with its private half (ReleaseSigningTests.FixtureLine)."""
        with open(self.dir_of_source, encoding="utf-8") as f:
            keys = rp.game_keys(f.read())
        tests = os.path.join(rs.ROOT, "Assets", "OpenSquare", "Tests", "EditMode", "ReleaseSigningTests.cs")
        with open(tests, encoding="utf-8") as f:
            line = re.search(r'FixtureLine = "([^"]+)"', f.read()).group(1)
        self.assertIsNone(rp.signature_problem(line + "\n", "0.0.0-fixture", "windows-x64", "0" * 64, keys))
        self.assertIsNotNone(rp.signature_problem(line + "\n", "0.0.0-fixture", "linux-x64", "0" * 64, keys))

    def test_the_signer_checks_the_draft_first(self):
        digests = rs.wanted_digests(["linux-x64=" + "b" * 64, "windows-x64=" + "a" * 64])
        sums = "%s  %s\n%s  %s\n" % ("a" * 64, ZIP, "b" * 64, LINUX)
        draft = {"isDraft": True, "assets": [{"name": ZIP}, {"name": LINUX}, {"name": SUMS}]}
        rs.check_draft(draft, sums, VERSION, digests)
        for release, text in ((dict(draft, isDraft=False), sums), (dict(draft, assets=[{"name": ZIP}]), sums),
                              (draft, sums.replace("a", "c")), (draft, "")):
            with self.assertRaises(SystemExit):
                rs.check_draft(release, text, VERSION, digests)
        for bad in ([], ["windows-x64=" + "a" * 64], ["windows-x64=" + "A" * 64, "linux-x64=" + "b" * 64],
                    ["windows-x64=" + "a" * 64] * 2, ["mac=" + "a" * 64]):
            with self.assertRaises(SystemExit):
                rs.wanted_digests(bad)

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
