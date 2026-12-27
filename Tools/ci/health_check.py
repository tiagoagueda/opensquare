#!/usr/bin/env python3
"""Scheduled health checks of what the public alpha leans on (issue #1020; docs/CI.md, "The health check").

    python3 Tools/ci/health_check.py mirror|token|website|relay|weblate
    python3 Tools/ci/health_check.py report      # on a red run: one issue, commented on

Each check prints one line and exits 0 when it passes, 1 when it fails. A
check never prints a token. Settings come from the environment (the workflow
sets them); only what a check needs must be set:

    FORGEJO_URL        the Forgejo server, such as https://source.example.org
    FORGEJO_REPO       owner/name on Forgejo
    FORGEJO_TOKEN      optional; lets "mirror" read the push mirror's last error and "report" write an issue
    MIRROR_REPO        owner/name of the mirror on GitHub (MIRROR_API_URL, only for the tests)
    GH_RELEASE_TOKEN   the release token (secret); "token" checks it, "mirror" and "website" use it if set
    MIRROR_MAX_BEHIND_HOURS   how late the mirror may be (default 12)
    TOKEN_MIN_DAYS     days the release token must still last (default 30)
    WEBSITE_URL        the published website
    RELAY_URL          the report relay
    WEBLATE_URL        the translation server; WEBLATE_COMPONENT is project/component (default opensquare/game),
                       WEBLATE_SOURCE_LANGUAGE the template's language as Weblate writes it (default en_GB), TEMPLATE the .pot file
    WEBLATE_TOKEN      a Weblate token that may view the project (secret); needed while the server asks everyone to log in

Standard library only.
"""

import datetime
import json
import os
import re
import sys
import urllib.error
import urllib.parse
import urllib.request

UTC = datetime.timezone.utc
TIMEOUT = 30
ISSUE_TITLE = "The scheduled health check is red"


class Failure(Exception):
    """A check that did not pass; the message says why."""


def get(url, token=None, scheme="Bearer", headers=None):
    """(status, headers, body bytes). An HTTP error status is returned, not raised; a dead server raises Failure."""
    all_headers = {"User-Agent": "opensquare-health", "Accept": "application/json"}
    if url.startswith(github_api()):
        all_headers["Accept"] = "application/vnd.github+json"
    if token:
        all_headers["Authorization"] = "%s %s" % (scheme, token)
    all_headers.update(headers or {})
    request = urllib.request.Request(url, headers=all_headers)
    try:
        with urllib.request.urlopen(request, timeout=TIMEOUT) as response:
            return response.status, response.headers, response.read()
    except urllib.error.HTTPError as e:
        try:
            return e.code, e.headers, e.read()
        finally:
            e.close()
    except (urllib.error.URLError, OSError) as e:
        raise Failure("%s does not answer (%s)" % (url_host(url), e))


def github_api():
    """GitHub's API; MIRROR_API_URL points the tests at a fake."""
    return os.environ.get("MIRROR_API_URL", "https://api.github.com").rstrip("/")


def url_host(url):
    return urllib.parse.urlparse(url).netloc or url


def get_json(url, token=None, scheme="Bearer"):
    status, headers, body = get(url, token, scheme)
    if status != 200:
        raise Failure("%s answered HTTP %d" % (url_host(url), status))
    try:
        return json.loads(body.decode("utf-8"))
    except ValueError:
        raise Failure("%s did not answer JSON" % url_host(url))


def env(name, default=None, required=True):
    value = os.environ.get(name, "").strip()
    if value:
        return value
    if default is not None:
        return default
    if required:
        raise Failure("%s is not set" % name)
    return ""


def parse_time(text):
    """A timestamp as ISO 8601 (2026-12-15T10:00:00Z, or with an offset) or GitHub's token header (2026-12-31 10:00:00 UTC)."""
    text = text.strip()
    if text.endswith(" UTC"):
        return datetime.datetime.strptime(text[:-4], "%Y-%m-%d %H:%M:%S").replace(tzinfo=UTC)
    if text.endswith("Z"):
        text = text[:-1] + "+00:00"
    parsed = datetime.datetime.fromisoformat(text)
    return parsed if parsed.tzinfo else parsed.replace(tzinfo=UTC)


# ---- the mirror

def mirror_verdict(forgejo_sha, forgejo_time, github_sha, now, max_behind_hours):
    """(ok, message): the mirror is the same, or behind by no more than the allowed hours."""
    if forgejo_sha == github_sha:
        return True, "main is %s on both servers" % forgejo_sha[:8]
    age = (now - forgejo_time).total_seconds() / 3600.0
    if age <= max_behind_hours:
        return True, "GitHub's main (%s) is behind Forgejo's (%s), which is %.1f hours old, within the %g allowed" % (
            github_sha[:8], forgejo_sha[:8], age, max_behind_hours)
    return False, "GitHub's main (%s) is not Forgejo's (%s), which is %.1f hours old (more than %g allowed)" % (
        github_sha[:8], forgejo_sha[:8], age, max_behind_hours)


def push_mirror_error(mirrors):
    """The last error of any push mirror in Forgejo's list, or None."""
    for m in mirrors or []:
        error = (m.get("last_error") or "").strip()
        if error:
            return error.splitlines()[0][:200]
    return None


def check_mirror(now=None):
    forgejo = env("FORGEJO_URL").rstrip("/")
    repo = env("FORGEJO_REPO")
    github_repo = env("MIRROR_REPO")
    hours = float(env("MIRROR_MAX_BEHIND_HOURS", "12"))
    ftoken = env("FORGEJO_TOKEN", required=False)
    branch = get_json("%s/api/v1/repos/%s/branches/main" % (forgejo, repo), ftoken, "token")
    commit = branch["commit"]
    github = get_json("%s/repos/%s/commits/main" % (github_api(), github_repo), env("GH_RELEASE_TOKEN", required=False))
    ok, message = mirror_verdict(commit["id"], parse_time(commit["timestamp"]), github["sha"],
                                 now or datetime.datetime.now(UTC), hours)
    if not ok:
        raise Failure(message)
    if ftoken:
        status, _, body = get("%s/api/v1/repos/%s/push_mirrors" % (forgejo, repo), ftoken, "token")
        if status == 200:
            error = push_mirror_error(json.loads(body.decode("utf-8")))
            if error:
                raise Failure("the push mirror's last error: %s" % error)
        else:
            message += " (the push mirror's last error was not readable: HTTP %d)" % status
    return message


# ---- the release token

def token_verdict(status, expiry_header, now, min_days):
    """(ok, message) from the answer to a read of the mirror made with the token."""
    if status in (401, 403):
        return False, "the release token is refused (HTTP %d): it has expired or lost its rights" % status
    if status != 200:
        return False, "GitHub answered HTTP %d to a read of the mirror with the release token" % status
    if not expiry_header:
        return True, "the release token reads the mirror and has no expiry"
    days = (parse_time(expiry_header) - now).total_seconds() / 86400.0
    if days < min_days:
        return False, "the release token expires in %.0f days (less than %g): make a new one (docs/CI.md, \"Set up once, by hand\")" % (
            max(days, 0), min_days)
    return True, "the release token reads the mirror and expires in %.0f days" % days


def check_token(now=None):
    token = env("GH_RELEASE_TOKEN")
    repo = env("MIRROR_REPO")
    min_days = float(env("TOKEN_MIN_DAYS", "30"))
    status, headers, _ = get("%s/repos/%s" % (github_api(), repo), token)
    ok, message = token_verdict(status, headers.get("github-authentication-token-expiration"),
                                now or datetime.datetime.now(UTC), min_days)
    if not ok:
        raise Failure(message)
    return message


# ---- the website

def download_link(html):
    """The page's download link (the one pointing at the latest release), or None."""
    for m in re.finditer(r'href="([^"]+)"', html):
        if "/releases/latest" in m.group(1):
            return m.group(1)
    return None


def latest_release_verdict(status, release):
    """(ok, message) from GitHub's answer for releases/latest: no release yet is fine, a release with no file is not."""
    if status == 404:
        return True, "no release is published yet"
    if status != 200:
        return False, "GitHub answered HTTP %d for the latest release" % status
    assets = (release or {}).get("assets") or []
    if not assets:
        return False, "the latest release (%s) has no file to download" % (release or {}).get("tag_name", "?")
    return True, "the latest release (%s) has %d file(s)" % ((release or {}).get("tag_name", "?"), len(assets))


def check_website():
    site = env("WEBSITE_URL")
    status, _, body = get(site, headers={"Accept": "text/html"})
    if status != 200:
        raise Failure("the website answered HTTP %d" % status)
    link = download_link(body.decode("utf-8", "replace"))
    if not link:
        raise Failure("the website has no download link to releases/latest")
    release_status, _, release_body = get("%s/repos/%s/releases/latest" % (github_api(), env("MIRROR_REPO")),
                                          env("GH_RELEASE_TOKEN", required=False))
    release = None
    if release_status == 200:
        try:
            release = json.loads(release_body.decode("utf-8"))
        except ValueError:
            raise Failure("GitHub did not answer JSON for the latest release")
    ok, message = latest_release_verdict(release_status, release)
    if not ok:
        raise Failure(message)
    return "the website answers and its download link is there; %s" % message


# ---- the report relay

def check_relay():
    relay = env("RELAY_URL").rstrip("/")
    status, _, body = get(relay + "/healthz", headers={"Accept": "text/plain"})
    if status != 200 or body.decode("utf-8", "replace").strip() != "ok":
        raise Failure("the relay's /healthz did not answer ok (HTTP %d)" % status)
    challenge = get_json(relay + "/api/challenge")
    if not isinstance(challenge, dict) or not challenge.get("challenge") or not challenge.get("salt"):
        raise Failure("the relay's /api/challenge gave no challenge")
    return "the relay answers ok and gives a challenge"


# ---- Weblate

def template_entries(pot_text):
    """The number of texts in a gettext template: its entries, not counting the header or obsolete ones."""
    count = 0
    for block in re.split(r"\n\s*\n", pot_text.replace("\r\n", "\n")):
        lines = [l for l in block.split("\n") if l.strip() and not l.startswith("#~")]
        msgid = [i for i, l in enumerate(lines) if l.startswith("msgid ")]
        if not msgid:
            continue
        i = msgid[0]
        text = lines[i][6:].strip()
        j = i + 1
        while j < len(lines) and lines[j].startswith('"'):
            text += lines[j].strip()
            j += 1
        if text == '""' and "Content-Type" in "\n".join(lines):
            continue  # the header
        count += 1
    return count


def weblate_verdict(weblate_total, template_total):
    if weblate_total == template_total:
        return True, "Weblate has the template's %d texts" % template_total
    return False, ("Weblate has %d texts and the template %d: it has not pulled the repository "
                   "(its webhook, or a merge conflict on its side)" % (weblate_total, template_total))


def weblate_access_problem(status, has_token, what):
    """Why Weblate did not give the translation, or None when it did (HTTP 200)."""
    if status == 200:
        return None
    if status == 401 and not has_token:
        return "Weblate asks for a login (HTTP 401) and WEBLATE_TOKEN is not set (docs/CI.md, \"The health check\")"
    if status == 401:
        return ("Weblate refuses WEBLATE_TOKEN (HTTP 401): it has expired or was deleted; "
                "make a new one (docs/CI.md, \"The health check\")")
    if status in (403, 404):
        return "Weblate answered HTTP %d for %s: it is not there, or WEBLATE_TOKEN may not view it" % (status, what)
    return "Weblate answered HTTP %d for %s" % (status, what)


def check_weblate():
    server = env("WEBLATE_URL").rstrip("/")
    component = env("WEBLATE_COMPONENT", "opensquare/game")
    language = env("WEBLATE_SOURCE_LANGUAGE", "en_GB")
    template = env("TEMPLATE", os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..",
                                            "Assets", "StreamingAssets", "Languages", "opensquare.pot"))
    with open(template, encoding="utf-8") as f:
        wanted = template_entries(f.read())
    token = env("WEBLATE_TOKEN", required=False)
    status, _, body = get("%s/api/translations/%s/%s/" % (server, component, language), token, "Token")
    problem = weblate_access_problem(status, bool(token), "%s/%s" % (component, language))
    if problem:
        raise Failure(problem)
    try:
        data = json.loads(body.decode("utf-8"))
    except ValueError:
        raise Failure("%s did not answer JSON" % url_host(server))
    ok, message = weblate_verdict(int(data["total"]), wanted)
    if not ok:
        raise Failure(message)
    return message


# ---- a red run reaches the maintainer

def report(run_url):
    """One open issue titled ISSUE_TITLE: comment on it if it exists, else open it."""
    forgejo = env("FORGEJO_URL").rstrip("/")
    repo = env("FORGEJO_REPO")
    token = env("FORGEJO_TOKEN")
    base = "%s/api/v1/repos/%s" % (forgejo, repo)
    text = "The scheduled health check failed: %s\n\nThe run's log says which check." % run_url
    found = get_json(base + "/issues?state=open&type=issues&q=" + urllib.parse.quote(ISSUE_TITLE), token, "token")
    existing = [i for i in found if i.get("title") == ISSUE_TITLE]
    if existing:
        url, body = "%s/issues/%d/comments" % (base, existing[0]["number"]), {"body": text}
    else:
        url, body = base + "/issues", {"title": ISSUE_TITLE, "body": text}
    request = urllib.request.Request(url, data=json.dumps(body).encode("utf-8"), method="POST", headers={
        "Authorization": "token " + token, "Content-Type": "application/json", "User-Agent": "opensquare-health"})
    try:
        with urllib.request.urlopen(request, timeout=TIMEOUT):
            pass
    except (urllib.error.URLError, OSError) as e:
        raise Failure("could not write the issue (%s)" % e)
    return "reported in an issue"


CHECKS = {
    "mirror": check_mirror,
    "token": check_token,
    "website": check_website,
    "relay": check_relay,
    "weblate": check_weblate,
}


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    if len(argv) not in (1, 2) or (argv[0] not in CHECKS and argv[0] != "report"):
        print(__doc__.split("\n\n")[0])
        return 64
    name = argv[0]
    try:
        message = report(argv[1] if len(argv) > 1 else "(no link)") if name == "report" else CHECKS[name]()
    except Failure as e:
        print("FAIL %s: %s" % (name, e))
        return 1
    print("ok   %s: %s" % (name, message))
    return 0


if __name__ == "__main__":
    sys.exit(main())
