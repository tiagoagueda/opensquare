#!/usr/bin/env python3
"""Tests of Tools/ci/release_notes.py and release_publish.py with no network and no git (issue #846).

    python3 Tools/ci/test_release_notes.py
"""

import contextlib
import datetime
import io
import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import release_notes as rn  # noqa: E402
import release_publish as rp  # noqa: E402

UTC = datetime.timezone.utc


def issue(number, title, labels=(), closed="2026-12-09T10:00:00Z", pull=False):
    return {
        "number": number,
        "title": title,
        "labels": [{"name": name} for name in labels],
        "closed_at": closed,
        "html_url": "https://source.tiagoagueda.com/tiagoagueda/opensquare/issues/%d" % number,
        "pull_request": {"merged": True} if pull else None,
    }


class VersionTests(unittest.TestCase):
    def test_versions(self):
        self.assertEqual(rn.parse_version("0.1.0"), (0, 1, 0, None))
        self.assertEqual(rn.parse_version("0.1.0-alpha.2"), (0, 1, 0, "alpha.2"))
        for bad in ("", "1.0", "01.0.0", "0.1.0-", "0.1.0+build", "v0.1.0", "0.1.0 -alpha", "0.1.0-al$pha"):
            self.assertIsNone(rn.parse_version(bad), bad)

    def test_tag_push_publishes(self):
        # A suffix is still a normal release, so GitHub's releases/latest finds it.
        plan = rn.release_plan("push", "refs/tags/v0.1.0-alpha")
        self.assertEqual(plan, {"version": "0.1.0-alpha", "tag": "v0.1.0-alpha", "prerelease": "false",
                                "publish": "true", "zip": "OpenSquare-0.1.0-alpha-windows-x64.zip"})
        self.assertEqual(rn.release_plan("push", "refs/tags/v1.2.3")["prerelease"], "false")

    def test_known_problems_come_from_the_versions_file(self):
        with tempfile.TemporaryDirectory() as folder:
            with open(os.path.join(folder, "0.2.0.md"), "w", encoding="utf-8") as f:
                f.write("- It breaks (#1).\n")
            self.assertEqual(rn.known_problems("0.2.0", folder), "- It breaks (#1).\n")
            self.assertEqual(rn.known_problems("0.2.1", folder), "")
            self.assertEqual(rn.known_problems("../0.2.0", folder), "")
        text = rn.format_notes("0.2.0", "v0.2.0", [], "v0.1.0", None, [], known_problems="- It breaks (#1).\n")
        self.assertIn("## Known problems\n\n- It breaks (#1).\n\nMore of them:", text)
        self.assertLess(text.index("## Known problems"), text.index("## Changes since"))
        self.assertNotIn("Known problems", rn.format_notes("0.2.0", "v0.2.0", [], "v0.1.0", None, []))

    def test_a_release_candidate_is_a_prerelease(self):
        for tag, want in (("v0.1.0-rc.1", "true"), ("v0.1.0-rc1", "true"), ("v0.1.0-rc", "true"),
                          ("v0.1.0-arc.1", "false"), ("v0.1.0-rcx", "false"), ("v0.1.0", "false")):
            self.assertEqual(rn.release_plan("push", "refs/tags/" + tag)["prerelease"], want, tag)

    def test_prerelease_is_opt_in(self):
        self.assertEqual(rn.release_plan("workflow_dispatch", "refs/tags/v0.2.0-beta", "", "false", "true")
                         ["prerelease"], "true")
        self.assertEqual(rn.release_plan("workflow_dispatch", "refs/tags/v0.2.0-beta", "", "false", "")
                         ["prerelease"], "false")
        self.assertEqual(rn.release_plan("workflow_dispatch", "refs/tags/v0.2.0-beta", "", "false", "false")
                         ["prerelease"], "false")
        # A tag push has no inputs: never a pre-release.
        self.assertEqual(rn.release_plan("push", "refs/tags/v0.2.0-beta", "", "", "true")["prerelease"], "false")

    def test_bad_tag_fails(self):
        for ref in ("refs/tags/v0.1", "refs/tags/0.1.0", "refs/tags/v0.1.0-$(x)"):
            with self.assertRaises(ValueError, msg=ref):
                rn.release_plan("push", ref)

    def test_manual_runs(self):
        # On a branch: a dry run only, with the version given or a stand-in.
        plan = rn.release_plan("workflow_dispatch", "refs/heads/main", "", "true")
        self.assertEqual((plan["version"], plan["publish"]), (rn.DRY_RUN_VERSION, "false"))
        plan = rn.release_plan("workflow_dispatch", "refs/heads/main", "0.2.0-beta", "true")
        self.assertEqual((plan["tag"], plan["publish"]), ("v0.2.0-beta", "false"))
        with self.assertRaises(ValueError):
            rn.release_plan("workflow_dispatch", "refs/heads/main", "0.2.0", "false")
        # On a tag: publishes only with dry run off; dry run is the default.
        self.assertEqual(rn.release_plan("workflow_dispatch", "refs/tags/v0.2.0", "", "false")["publish"], "true")
        self.assertEqual(rn.release_plan("workflow_dispatch", "refs/tags/v0.2.0", "", "")["publish"], "false")
        with self.assertRaises(ValueError):
            rn.release_plan("workflow_dispatch", "refs/tags/v0.2.0", "0.3.0", "true")

    def test_game_version_warning(self):
        source = "public static readonly SemVersion Current = new SemVersion(0, 1, 0);"
        self.assertIsNone(rn.game_version_warning("0.1.0-alpha", source))
        self.assertIn("0.1.0", rn.game_version_warning("0.2.0", source))

    def test_linux_download(self):
        self.assertEqual(rn.linux_name("0.1.0-alpha"), "OpenSquare-0.1.0-alpha-linux-x64.tar.gz")
        self.assertEqual(rn.linux_download_url("v0.1.0", "0.1.0"),
                         "https://github.com/tiagoagueda/opensquare/releases/download/v0.1.0/"
                         "OpenSquare-0.1.0-linux-x64.tar.gz")

    def test_download_url(self):
        self.assertEqual(rn.download_url("v0.1.0", "0.1.0"),
                         "https://github.com/tiagoagueda/opensquare/releases/download/v0.1.0/"
                         "OpenSquare-0.1.0-windows-x64.zip")


def status(context, state, updated="2026-12-10T10:00:00Z", id=1):
    return {"id": id, "context": context, "status": state, "updated_at": updated}


GREEN = {"state": "success", "statuses": [
    status("Unity / Edit-mode tests and the Windows player (push)", "success"),
    status(".NET tests / Unity-free tests (push)", "success"),
]}
SOURCE = "public static readonly SemVersion Current = new SemVersion(0, 1, 0);"


class ReleaseCheckTests(unittest.TestCase):
    """A publishing run refuses (issue #1004); release_checks lists why."""

    def test_green_commit_on_main_with_the_right_version_passes(self):
        self.assertEqual(rn.release_checks("0.1.0-alpha", SOURCE, GREEN, True), [])

    def test_version_mismatch(self):
        problems = rn.release_checks("0.2.0", SOURCE, GREEN, True)
        self.assertEqual(len(problems), 1)
        self.assertIn("GameVersion.Current", problems[0])
        self.assertIn("0.1.0", problems[0])

    def test_game_version_not_found_is_a_problem(self):
        # The check must not pass because ModPackage.cs changed shape.
        self.assertIn("not found", rn.version_problem("0.1.0", "Current = SemVersion.Parse(\"0.1.0\");"))
        self.assertIsNotNone(rn.version_problem("not-a-version", SOURCE))

    def test_commit_not_on_main(self):
        problems = rn.release_checks("0.1.0", SOURCE, GREEN, False)
        self.assertEqual(len(problems), 1)
        self.assertIn("not on main", problems[0])

    def test_no_runs_on_the_commit(self):
        problems = rn.status_problems({"state": "", "statuses": []})
        self.assertEqual(len(problems), 2)
        self.assertIn("No Unity run", problems[0])
        self.assertIn("No .NET tests run", problems[1])
        self.assertEqual(len(rn.status_problems(None)), 2)

    def test_failed_or_pending_runs(self):
        combined = {"statuses": [
            status("Unity / Edit-mode tests and the Windows player (push)", "failure"),
            status(".NET tests / Unity-free tests (push)", "pending"),
            status("Release / Version and release notes (push)", "pending"),
        ]}
        problems = rn.status_problems(combined)
        self.assertEqual(len(problems), 2, problems)
        self.assertTrue(any("failure" in p for p in problems))
        self.assertTrue(any("pending" in p for p in problems))

    def test_only_the_newest_status_of_a_context_counts(self):
        combined = {"statuses": [
            status("Unity / Edit-mode tests and the Windows player (push)", "failure", "2026-12-10T09:00:00Z", 1),
            status("Unity / Edit-mode tests and the Windows player (push)", "success", "2026-12-10T11:00:00Z", 2),
            status(".NET tests / Unity-free tests (push)", "success"),
        ]}
        self.assertEqual(rn.status_problems(combined), [])
        combined["statuses"][1]["updated_at"] = "2026-12-10T08:00:00Z"
        self.assertEqual(len(rn.status_problems(combined)), 1)

    def test_a_workflow_named_like_a_required_one_is_not_enough(self):
        # "Unity tests / x" is not the Unity workflow.
        combined = {"statuses": [status("Unity tests / x (push)", "success"),
                                 status(".NET tests / Unity-free tests (push)", "success")]}
        self.assertIn("No Unity run", rn.status_problems(combined)[0])

    def test_check_command_refuses_a_bad_commit_id(self):
        self.assertEqual(rn.main(["check", "--commit", "HEAD; rm -rf /", "--version", "0.1.0",
                                  "--publish", "true"]), 1)


class GroupingTests(unittest.TestCase):
    def test_closed_since_skips_pulls_and_older(self):
        since = datetime.datetime(2026, 12, 1, tzinfo=UTC)
        issues = [issue(1, "old", closed="2026-11-30T23:59:59Z"), issue(2, "new"), issue(3, "pull", pull=True),
                  issue(4, "exactly at the tag", closed="2026-12-01T00:00:00Z"), issue(5, "open", closed=None)]
        self.assertEqual([i["number"] for i in rn.closed_since(issues, since)], [2])
        self.assertEqual([i["number"] for i in rn.closed_since(issues, None)], [1, 2, 4])

    def test_groups_in_order(self):
        issues = [issue(9, "chore", ["type/chore"]), issue(3, "bug", ["type/bug", "area/ui"]),
                  issue(5, "feature", ["type/feature"]), issue(2, "enhancement", ["type/enhancement"]),
                  issue(7, "docs", ["type/docs"]), issue(8, "no label"),
                  issue(6, "question", ["type/question"]), issue(4, "tracking", ["tracking", "type/feature"]),
                  issue(5, "the same issue twice", ["type/feature"])]
        groups = rn.group_issues(issues)
        self.assertEqual([(h, [i["number"] for i in items]) for h, items in groups],
                         [("New", [2, 5]), ("Fixed", [3]), ("Documentation", [7]), ("Other changes", [8, 9])])

    def test_empty_groups_left_out(self):
        self.assertEqual([h for h, _ in rn.group_issues([issue(1, "bug", ["type/bug"])])], ["Fixed"])
        self.assertEqual(rn.group_issues([]), [])


class FormatTests(unittest.TestCase):
    support = [("Buy Me a Coffee", "https://buymeacoffee.com/example"), ("Bitcoin", "https://example.org/FUNDING.md")]

    def notes(self, issues, previous="v0.1.0-alpha", **kw):
        when = datetime.datetime(2026, 12, 1, 9, 30, tzinfo=UTC) if previous else None
        return rn.format_notes("0.2.0-alpha", "v0.2.0-alpha", rn.group_issues(issues), previous, when,
                               self.support, **kw)

    def test_sections(self):
        text = self.notes([issue(12, "Trams <b>turn</b>  at\njunctions", ["type/feature"]),
                           issue(13, "Crash on load", ["type/bug"])])
        self.assertTrue(text.startswith("OpenSquare 0.2.0-alpha for Windows and Linux (64-bit).\n"))
        self.assertIn("**Early version.**", text)
        self.assertIn("[OpenSquare-0.2.0-alpha-windows-x64.zip](https://github.com/tiagoagueda/opensquare/"
                      "releases/download/v0.2.0-alpha/OpenSquare-0.2.0-alpha-windows-x64.zip)", text)
        self.assertIn("## Changes since v0.1.0-alpha\n\n2 issues closed since v0.1.0-alpha (1 December 2026).", text)
        self.assertIn("### New\n\n- Trams &lt;b&gt;turn&lt;\\/b&gt; at junctions "
                      "([#12](https://source.tiagoagueda.com/tiagoagueda/opensquare/issues/12))\n", text)
        self.assertLess(text.index("### New"), text.index("### Fixed"))
        self.assertIn("## Thank you\n\nThank you to everyone", text)
        self.assertIn("- [Buy Me a Coffee](https://buymeacoffee.com/example)\n- [Bitcoin](https://example.org/FUNDING.md)\n",
                      text)
        self.assertIn("not affiliated with", text)
        self.assertTrue(text.endswith("\n"))
        # Every issue link is absolute: "#12" alone would point at the mirror, whose issues are off.
        self.assertNotIn("(#", text)

    def test_first_release(self):
        text = self.notes([issue(1, "Roads", ["type/feature"]), issue(2, "Crash", ["type/bug"]),
                           issue(3, "Crash again", ["type/bug"])], previous=None)
        self.assertIn("## What is in it\n\nThe first release: 3 issues closed so far.\n\n"
                      "- New: 1 issue\n- Fixed: 2 issues\n\nAll of them: [closed issues on Forgejo]", text)
        self.assertNotIn("Changes since", text)
        self.assertNotIn("Roads", text)

    def test_nothing_closed(self):
        self.assertIn("No issues closed since v0.1.0-alpha.", self.notes([]))

    def test_stable_version_has_no_warning(self):
        text = rn.format_notes("1.0.0", "v1.0.0", [], "v0.9.0", None, [])
        self.assertNotIn("Early version", text)

    def test_long_groups_are_cut(self):
        issues = [issue(n, "Fix %d" % n, ["type/bug"]) for n in range(1, 8)]
        text = self.notes(issues, max_per_group=5)
        self.assertIn("Fix 5 ", text)
        self.assertNotIn("Fix 6 ", text)
        self.assertIn("- and 2 more ([all closed issues](https://source.tiagoagueda.com/tiagoagueda/opensquare/"
                      "issues?state=closed))", text)

    def test_funding_file(self):
        with tempfile.TemporaryDirectory() as d:
            path = os.path.join(d, "FUNDING.yml")
            with open(path, "w", encoding="utf-8") as f:
                f.write("# a comment: buy_me_a_coffee: nobody\nbuy_me_a_coffee: someone  # note\n"
                        'custom: ["https://example.org/src/branch/main/FUNDING.md"]\n')
            self.assertEqual(rn.read_funding(path), [("Buy Me a Coffee", "https://buymeacoffee.com/someone"),
                                                     ("Bitcoin", "https://example.org/src/branch/main/FUNDING.md")])
            self.assertEqual(rn.read_funding(os.path.join(d, "missing.yml")), [])

    def test_repository_funding_file_reads(self):
        links = rn.read_funding(os.path.join(rn.REPO_ROOT, ".forgejo", "FUNDING.yml"))
        self.assertEqual([text for text, _ in links], ["Buy Me a Coffee", "Bitcoin"])


class HostileTitleTests(unittest.TestCase):
    """Issue titles are plain text on the release pages (issue #1072, F35)."""

    def rendered_line(self, title):
        text = rn.format_notes("0.2.0", "v0.2.0", rn.group_issues([issue(40, title, ["type/bug"])]),
                               "v0.1.0", None, [])
        return next(line for line in text.splitlines() if "[#40]" in line)

    def test_planted_download_link(self):
        # The scan's scenario: a closed issue renamed to carry a download link.
        line = self.rendered_line("Crash on start, fixed in [OpenSquare-0.2.1-hotfix.zip]"
                                  "(https://attacker.example/OpenSquare.zip)")
        title = line.rsplit(" ([#40]", 1)[0]
        self.assertNotIn("](", title)
        self.assertNotIn("https://attacker", title)
        self.assertIn("\\[OpenSquare", line)
        # The only link on the line is the project's own.
        self.assertEqual(line.count("]("), 1)
        self.assertTrue(line.endswith("([#40](https://source.tiagoagueda.com/tiagoagueda/opensquare/issues/40))"))

    def test_images_mentions_code_html_and_bare_urls(self):
        title = "![x](https://e.example/p.png) @someone `code` *bold* <img src=x> www.example.com http://x.example"
        line = self.rendered_line(title).rsplit(" ([#40]", 1)[0]
        for raw in ("![", "](", "@someone", "`code`", "*bold*", "<img", "www.example", "http://"):
            self.assertNotIn(raw, line, raw)
        # Still readable once rendered: the marks are escaped, not removed.
        self.assertIn("someone", line)
        self.assertIn("\\*bold\\*", line)

    def test_long_title_is_cut(self):
        line = self.rendered_line("a" * 5000)
        self.assertLess(len(line), 400)
        self.assertIn("\u2026", line)


class PublicAddressTests(unittest.TestCase):
    """Issue #2107: the runner's own address for Forgejo must not reach the notes."""

    INTERNAL = "http://server:3000"

    def test_the_notes_command_links_to_the_public_address(self):
        issues = [issue(12, "A fix", ["type/bug"])]
        issues[0]["html_url"] = self.INTERNAL + "/tiagoagueda/opensquare/issues/12"
        fetched = []
        saved = rn.fetch_closed_issues, rn.tag_date
        rn.fetch_closed_issues = lambda server, repo, token, since: fetched.append(server) or issues
        rn.tag_date = lambda tag: datetime.datetime(2026, 12, 1, tzinfo=UTC)
        try:
            with tempfile.TemporaryDirectory() as folder:
                out = os.path.join(folder, "notes.md")
                with contextlib.redirect_stdout(io.StringIO()):
                    code = rn.main(["notes", "--tag", "v0.2.0", "--version", "0.2.0", "--previous", "v0.1.0",
                                    "--server", self.INTERNAL, "--out", out])
                self.assertEqual(code, 0)
                with open(out, encoding="utf-8") as f:
                    text = f.read()
        finally:
            rn.fetch_closed_issues, rn.tag_date = saved
        self.assertEqual(fetched, [self.INTERNAL], "the API is read at the runner's address")
        self.assertNotIn("server:3000", text)
        self.assertIn("(https://source.tiagoagueda.com/tiagoagueda/opensquare/issues/12)", text)
        self.assertIn("(https://source.tiagoagueda.com/tiagoagueda/opensquare/issues)", text)

    def test_other_addresses_of_the_server_are_found(self):
        for bad in ("http://server:3000/tiagoagueda/opensquare/issues",
                    "http://source.tiagoagueda.com/tiagoagueda/opensquare",
                    "https://source.tiagoagueda.com:3000/x",
                    "http://forgejo:3000/x",
                    "http://192.168.1.5:3000/x",
                    "http://[fd00::1]/x"):
            self.assertEqual(rn.foreign_addresses("See [this](%s)." % bad, self.INTERNAL), [bad], bad)
        good = ("[a](https://source.tiagoagueda.com/tiagoagueda/opensquare/issues?state=closed), "
                "https://translate.tiagoagueda.com/projects/opensquare/ and https://github.com/x/y.")
        self.assertEqual(rn.foreign_addresses(good, self.INTERNAL), [])
        self.assertEqual(rn.foreign_addresses("https://source.tiagoagueda.com.", self.INTERNAL), [])


class PublishBodyTests(unittest.TestCase):
    def test_checksum_goes_before_the_changes(self):
        notes = rn.format_notes("0.2.0", "v0.2.0", [], "v0.1.0", None, [])
        body = rp.release_body(notes, "OpenSquare-0.2.0-windows-x64.zip", "ab" * 32)
        self.assertIn("SHA-256 of OpenSquare-0.2.0-windows-x64.zip: `%s`\n\n## Changes since" % ("ab" * 32), body)
        self.assertLess(body.index("## Download"), body.index("SHA-256"))

    def test_body_is_cut_to_the_limit(self):
        notes = "## Download\n\nx\n\n## What is in it\n\n" + "- item\n" * 30000
        body = rp.release_body(notes, "a.zip", "0" * 64)
        self.assertLessEqual(len(body), rp.BODY_LIMIT + 100)
        self.assertTrue(body.endswith("see the closed issues on Forgejo.)\n"))


if __name__ == "__main__":
    unittest.main()
