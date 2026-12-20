#!/usr/bin/env python3
"""Says which edit-mode tests should gain or lose the category Slow (issue #1303; docs/CI.md, "Test tiers").

    python3 Tools/ci/slow_tests.py editmode-results.xml

Reads the results of a full run and lists the methods over 5 s that are not
marked Slow, and those marked Slow themselves that take under 1 s. A fixture
marked as a whole is meant to stay out together, so its quick tests are not
listed. Only a warning for a person to read: it always exits 0. The runners
differ, so frigg lists more than pegasus. Standard library only.
"""

import sys
import xml.etree.ElementTree as ET

SLOW = "Slow"
MARK_OVER = 5.0
UNMARK_UNDER = 1.0


def seconds(text):
    """A duration; Unity writes it in the runner's own culture, so 1,5 as well as 1.5."""
    return float((text or "0").replace(",", "."))


def has_slow(element):
    return any(p.get("name") == "Category" and p.get("value") == SLOW for p in element.findall("properties/property"))


def methods(root):
    """{full name: (slowest case in seconds, marked itself, inside a marked fixture)}."""
    found = {}

    def walk(element, fixture):
        for child in element:
            if child.tag == "test-case":
                name = "%s.%s" % (child.get("classname"), child.get("methodname"))
                took, marked, _ = found.get(name, (0.0, False, False))
                own = has_slow(child) or (element.get("type") == "ParameterizedMethod" and has_slow(element))
                found[name] = (max(took, seconds(child.get("duration"))), marked or own, fixture)
            elif child.tag == "test-suite":
                whole = child.get("type") != "ParameterizedMethod" and has_slow(child)
                walk(child, fixture or whole)

    walk(root, False)
    return found


def report(root):
    tests = methods(root)
    gain = sorted(((t, n) for n, (t, own, fixture) in tests.items() if t > MARK_OVER and not own and not fixture),
                  reverse=True)
    lose = sorted((t, n) for n, (t, own, fixture) in tests.items() if t < UNMARK_UNDER and own and not fixture)
    lines = []
    if gain:
        lines.append("WARNING: %d tests over %d s without [Category(TestCategories.Slow)]:" % (len(gain), MARK_OVER))
        lines += ["  %5.1f s  %s" % row for row in gain]
    if lose:
        lines.append("WARNING: %d tests marked Slow that take under %d s:" % (len(lose), UNMARK_UNDER))
        lines += ["  %5.1f s  %s" % row for row in lose]
    return lines or ["The tests marked Slow are the slow ones."]


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    try:
        print("\n".join(report(ET.parse(argv[0]).getroot())))
    except (OSError, IndexError, ET.ParseError, ValueError) as e:
        print("Slow tests not checked: %s" % e)
    return 0


if __name__ == "__main__":
    sys.exit(main())
