#!/usr/bin/env python3
"""Tests of Tools/ci/state_hash_compare.py (issue #981).

    python3 Tools/ci/test_state_hash_compare.py
"""

import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import state_hash_compare as shc  # noqa: E402

HEADER = ("OpenSquare traffic state-hash trace (#565): 3 ticks a grid; car following and admission in Burst\n"
          "columns: grid tick agents hash place speed step turn admission (#981: ...)\n")


def trace(rows, header=HEADER, end="end: every grid identical to the managed step\n"):
    return header + "".join(r + "\n" for r in rows) + end


BASE = [
    "busy 1 10 00000000000000a1 00000001 00000002 00000003 00000004 00000005",
    "busy 2 11 00000000000000a2 00000011 00000012 00000013 00000014 00000015",
    "busy save 2 00000000000000ff",
    "busy end: 0 arrived, 0 lane changes, 0 gridlock removals; managed step identical every tick",
    "mixed 1 20 00000000000000b1 00000021 00000022 00000023 00000024 00000025",
    "mixed 2 21 00000000000000b2 00000031 00000032 00000033 00000034 00000035",
]


class CompareTests(unittest.TestCase):
    def test_identical(self):
        same, report = shc.compare(trace(BASE), trace(BASE))
        self.assertTrue(same)
        self.assertIn("identical", report[0])

    def test_speed_names_car_following(self):
        other = list(BASE)
        other[1] = "busy 2 11 00000000000000c2 00000011 000000ee 00000013 00000014 00000015"
        same, report = shc.compare(trace(BASE), trace(other))
        self.assertFalse(same)
        self.assertEqual(len(report), 1)
        self.assertIn("grid busy, tick 2", report[0])
        self.assertIn("these parts differ: speed (written by: car following)", report[0])

    def test_first_difference_in_each_grid(self):
        other = list(BASE)
        other[0] = "busy 1 10 00000000000000c1 00000001 00000002 00000003 000000ee 00000005"
        other[1] = "busy 2 12 00000000000000c2 000000ee 00000012 000000ee 00000014 000000ee"
        other[5] = "mixed 2 21 00000000000000c3 00000031 00000032 00000033 00000034 000000ee"
        same, report = shc.compare(trace(BASE), trace(other))
        self.assertFalse(same)
        self.assertEqual(len(report), 2, report)
        self.assertIn("line 3", report[0])
        self.assertIn("tick 1", report[0])
        self.assertIn("turn (written by: requests)", report[0])
        self.assertIn("grid mixed", report[1])
        self.assertIn("admission (written by: admission)", report[1])

    def test_agent_count_and_moving(self):
        other = list(BASE)
        other[1] = "busy 2 12 00000000000000c2 000000ee 00000012 000000ee 00000014 00000015"
        _, report = shc.compare(trace(BASE), trace(other))
        self.assertIn("agents on the network 11 against 12", report[0])
        self.assertIn("place, step (written by: moving)", report[0])

    def test_old_trace_without_parts(self):
        old_header = "OpenSquare traffic state-hash trace (#565)\n"
        a = trace(["busy 1 10 00000000000000a1", "busy 2 11 00000000000000a2"], header=old_header)
        b = trace(["busy 1 10 00000000000000a1", "busy 2 11 00000000000000a3"], header=old_header)
        same, report = shc.compare(a, b)
        self.assertFalse(same)
        self.assertIn("grid busy, tick 2: the hash differs (this trace has no parts)", report[0])

    def test_save_and_end_lines(self):
        other = list(BASE)
        other[2] = "busy save 2 00000000000000fe"
        _, report = shc.compare(trace(BASE), trace(other))
        self.assertIn("line 5: the lines differ", report[0])
        _, report = shc.compare(trace(BASE), trace(BASE, end="end: a grid differed from the managed step\n"))
        self.assertIn("the lines differ", report[0])

    def test_shorter_trace(self):
        _, report = shc.compare(trace(BASE), trace(BASE[:3], end=""))
        self.assertIn("the second trace ends here", report[0])

    def test_line_endings_only(self):
        same, report = shc.compare(trace(BASE), trace(BASE).replace("\n", "\r\n"))
        self.assertFalse(same)
        self.assertIn("line endings", report[0])

    def test_main_exit_codes(self):
        with tempfile.TemporaryDirectory() as folder:
            a, b = os.path.join(folder, "a.txt"), os.path.join(folder, "b.txt")
            for path, text in ((a, trace(BASE)), (b, trace(BASE))):
                with open(path, "w", encoding="utf-8", newline="") as f:
                    f.write(text)
            self.assertEqual(shc.main(["x", a, b]), 0)
            with open(b, "w", encoding="utf-8", newline="") as f:
                f.write(trace(BASE[:1]))
            self.assertEqual(shc.main(["x", a, b]), 1)
            self.assertEqual(shc.main(["x", a, os.path.join(folder, "missing.txt")]), 2)
            self.assertEqual(shc.main(["x", a]), 2)


if __name__ == "__main__":
    unittest.main()
