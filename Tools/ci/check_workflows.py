#!/usr/bin/env python3
"""Checks that no workflow lets a pull request reach a host-mode runner (issue #1042; docs/CI.md).

    python3 Tools/ci/check_workflows.py          # the repository's workflows and templates
    python3 Tools/ci/check_workflows.py FILE...  # these files only

The Unity runners (pegasus, frigg: label `unity`) run each step on the
machine itself, as the user who holds the Unity licence, in the clone that
release players are built from. Only code pushed to this repository may run
there. The rules, for every file in .forgejo/workflows/ and
.forgejo/workflow-templates/:

1. A job that runs on the shared container runner (`ubuntu-*` labels) must
   name a `container:`, so its steps never run on the host.
2. Every other job is a host job. Its workflow may start only on `push`,
   `workflow_dispatch` or `schedule`, and the job must carry the guard
       if: github.repository == 'tiagoagueda/opensquare' && (github.event_name == 'push' || ...)
   naming no event but those.

What this does NOT do: a pull request's author writes the workflows of their
own head commit, this script included, so a hostile pull request can change
both. The lock is on the server (fork runs wait for a maintainer's approval,
and approving one whose diff touches .forgejo/ runs that code on whichever
runner it names; docs/CI.md, "Pull requests and the Unity runner"). This
check keeps honest changes from opening the door, and its tests replay the
hostile change, so a reviewer knows what to look for.

The YAML read here is the small subset the workflows use (block mappings,
inline lists, one-line values). Standard library only.
"""

import os
import re
import sys

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
REPOSITORY = "tiagoagueda/opensquare"
FOLDERS = (os.path.join(".forgejo", "workflows"), os.path.join(".forgejo", "workflow-templates"))

# Labels of the shared runner, which runs each job in a container.
CONTAINER_LABELS = ("ubuntu-latest", "ubuntu-24.04", "ubuntu-22.04")
# The only events a host job's workflow may start on: each needs write access
# to this repository (or is the repository's own schedule).
HOST_EVENTS = ("push", "workflow_dispatch", "schedule")


def _strip_comment(line):
    """The line without a trailing # comment (not inside quotes)."""
    quote = None
    for i, c in enumerate(line):
        if quote:
            if c == quote:
                quote = None
        elif c in "'\"":
            quote = c
        elif c == "#" and (i == 0 or line[i - 1] in " \t"):
            return line[:i].rstrip()
    return line.rstrip()


def _lines(text):
    """(indent, content) of each meaningful line; block scalars (| and >) are skipped."""
    out = []
    block = None
    for raw in text.splitlines():
        if not raw.strip():
            continue
        indent = len(raw) - len(raw.lstrip(" "))
        if block is not None:
            if indent > block:
                continue
            block = None
        content = _strip_comment(raw.strip())
        if not content:
            continue
        out.append((indent, content))
        if re.search(r":\s*[|>][-+0-9]*$", content):
            block = indent
    return out


def _children(lines, start):
    """Indices of the direct children of lines[start] (the lines one level deeper)."""
    indent = lines[start][0]
    kids, level = [], None
    for i in range(start + 1, len(lines)):
        ind = lines[i][0]
        if ind <= indent:
            break
        if level is None:
            level = ind
        if ind == level:
            kids.append(i)
    return kids


def _key_value(content):
    m = re.match(r"^([A-Za-z0-9_.-]+|\"[^\"]*\"|'[^']*'):\s*(.*)$", content)
    if not m:
        return None, None
    return m.group(1).strip("'\""), m.group(2)


def _inline_list(value):
    value = value.strip()
    if value.startswith("[") and value.endswith("]"):
        return [v.strip().strip("'\"") for v in value[1:-1].split(",") if v.strip()]
    return [value.strip("'\"")] if value else []


def parse_workflow(text):
    """{"events": [...], "jobs": {name: {"runs-on": [...], "if": str or None, "container": bool}}}."""
    lines = _lines(text)
    events, jobs = [], {}
    for i, (indent, content) in enumerate(lines):
        if indent != 0:
            continue
        key, value = _key_value(content)
        # YAML 1.1 reads a bare `on` as true; workflows write it either way.
        if key in ("on", "true"):
            if value:
                events = _inline_list(value)
            else:
                for k in _children(lines, i):
                    c = lines[k][1]
                    if c.startswith("- "):
                        events.append(c[2:].strip().strip("'\""))
                    else:
                        events.append(_key_value(c)[0])
        elif key == "jobs":
            for j in _children(lines, i):
                name, _ = _key_value(lines[j][1])
                job = {"runs-on": [], "if": None, "container": False}
                for k in _children(lines, j):
                    field, value = _key_value(lines[k][1])
                    if field == "runs-on":
                        if value:
                            job["runs-on"] = _inline_list(value)
                        else:
                            job["runs-on"] = [lines[m][1][2:].strip().strip("'\"")
                                              for m in _children(lines, k) if lines[m][1].startswith("- ")]
                    elif field == "if":
                        job["if"] = value.strip()
                    elif field == "container":
                        job["container"] = True
                jobs[name] = job
    return {"events": [e for e in events if e], "jobs": jobs}


def is_container_job(job):
    labels = job["runs-on"]
    return bool(labels) and all(label in CONTAINER_LABELS for label in labels)


def guard_problem(condition):
    """Why a host job's if: does not keep it to pushes in this repository, or None."""
    text = (condition or "").strip()
    if text.startswith("${{") and text.endswith("}}"):
        text = text[3:-2].strip()
    if not text:
        return "has no if: guard"
    if not re.search(r"github\.repository\s*==\s*'%s'" % re.escape(REPOSITORY), text):
        return "its if: does not require github.repository == '%s'" % REPOSITORY
    named = re.findall(r"github\.event_name\s*==\s*'([^']*)'", text)
    if not named:
        return "its if: does not name the events it allows (github.event_name == 'push' ...)"
    bad = [e for e in named if e not in HOST_EVENTS]
    if bad:
        return "its if: allows %s" % ", ".join(bad)
    # It must start "repository && (event || event ...)"; more "&& ..." may
    # follow, which can only narrow it, but no || outside parentheses, which
    # would widen it again (&& binds tighter than ||).
    compact = re.sub(r"\s+", "", text)
    event = r"github\.event_name=='[a-z_]+'"
    shape = r"^github\.repository=='%s'&&(%s|\(%s(\|\|%s)*\))(&&.*)?$" % (re.escape(REPOSITORY), event, event, event)
    m = re.match(shape, compact)
    if not m:
        return ("its if: does not start github.repository == '%s' && (github.event_name == ... || ...)"
                % REPOSITORY)
    depth = 0
    for i, c in enumerate(compact):
        depth += {"(": 1, ")": -1}.get(c, 0)
        if depth == 0 and compact.startswith("||", i):
            return "its if: has a || outside parentheses, which lets more through"
    if "always()" in compact or "!" in compact.replace("!=", ""):
        return "its if: uses always() or a negation"
    return None


def check_text(text, name):
    """Problems of one workflow file, as lines of text."""
    flow = parse_workflow(text)
    problems = []
    for job_name, job in sorted(flow["jobs"].items()):
        where = "%s, job %s" % (name, job_name)
        if is_container_job(job):
            if not job["container"]:
                problems.append("%s: runs on %s with no container:, so its steps run on the runner's host"
                                % (where, ", ".join(job["runs-on"])))
            continue
        labels = ", ".join(job["runs-on"]) or "no label"
        bad_events = [e for e in flow["events"] if e not in HOST_EVENTS]
        if bad_events:
            problems.append("%s: runs on a host runner (%s) in a workflow started by %s; host jobs may start "
                            "only on %s" % (where, labels, ", ".join(bad_events), ", ".join(HOST_EVENTS)))
        why = guard_problem(job["if"])
        if why:
            problems.append("%s: runs on a host runner (%s) and %s" % (where, labels, why))
    return problems


def workflow_files(root=REPO_ROOT):
    files = []
    for folder in FOLDERS:
        path = os.path.join(root, folder)
        if os.path.isdir(path):
            files += [os.path.join(path, f) for f in sorted(os.listdir(path)) if f.endswith((".yml", ".yaml"))]
    return files


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    files = argv or workflow_files()
    problems = []
    for path in files:
        with open(path, encoding="utf-8") as f:
            problems += check_text(f.read(), os.path.relpath(path, REPO_ROOT).replace(os.sep, "/"))
    for p in problems:
        print(p)
    if problems:
        print("%d problem(s): no pull request may reach a host-mode runner (docs/CI.md, "
              "\"Pull requests and the Unity runner\")." % len(problems))
        return 1
    print("%d workflow files checked: host jobs run only on pushes and manual runs here." % len(files))
    return 0


if __name__ == "__main__":
    sys.exit(main())
