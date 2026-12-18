#!/usr/bin/env python3
"""Tests of Tools/ci/bench_history.py (issue #1040).

    python3 Tools/ci/test_bench_history.py
"""

import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bench_history as bh  # noqa: E402

HEADER = "utc,name,runs,median_ms,mean_ms,min_ms,max_ms,budget_ms\n"


class BenchHistoryTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)

    def report(self, run, **medians):
        os.makedirs(os.path.join(self.dir.name, str(run)), exist_ok=True)
        with open(os.path.join(self.dir.name, str(run), bh.FILE), "w", encoding="utf-8") as f:
            f.write(HEADER)
            for name, m in medians.items():
                f.write("2026-12-18T00:00:00Z,%s,10,%s,%s,1,9,5\n" % (name, m, m))

    def test_a_benchmark_over_twice_the_recent_median_is_warned_about(self):
        for run in range(1, 6):
            self.report(run, Fast=1.0, Slow=4.0)
        self.report(6, Fast=2.5, Slow=4.5)
        out = bh.warnings(bh.read(os.path.join(self.dir.name, "6", bh.FILE)),
                          [bh.read(p) for p in bh.earlier_runs(self.dir.name, "6")])
        self.assertEqual(len(out), 1)
        self.assertIn("Fast", out[0])

    def test_twice_exactly_is_not_a_warning(self):
        self.assertEqual(bh.warnings({"A": 2.0}, [{"A": 1.0}] * 3), [])

    def test_fewer_than_three_earlier_runs_give_no_warning(self):
        self.assertEqual(bh.warnings({"A": 100.0}, [{"A": 1.0}, {"A": 1.0}]), [])

    def test_the_median_ignores_one_slow_earlier_run(self):
        self.assertEqual(bh.warnings({"A": 3.0}, [{"A": 1.0}, {"A": 1.0}, {"A": 50.0}]), [("WARNING benchmark A: median 3.000 ms, "
                                                                                              "3.0 times the median of the last 3 runs (1.000 ms)")])

    def test_only_the_last_ten_earlier_runs_count_and_not_later_ones(self):
        for run in range(1, 16):
            self.report(run, A=1.0)
        self.report(20, A=1.0)
        found = bh.earlier_runs(self.dir.name, "16")
        self.assertEqual(len(found), 10)
        self.assertTrue(found[0].endswith(os.path.join("15", bh.FILE)))
        self.assertFalse(any(os.sep + "20" + os.sep in p for p in found))

    def test_a_folder_without_a_report_is_skipped(self):
        os.makedirs(os.path.join(self.dir.name, "3"))
        self.report(2, A=1.0)
        self.assertEqual(len(bh.earlier_runs(self.dir.name, "4")), 1)

    def test_a_name_that_appears_twice_keeps_the_last_line(self):
        self.report(1, A=1.0)
        path = os.path.join(self.dir.name, "1", bh.FILE)
        with open(path, "a", encoding="utf-8") as f:
            f.write("2026-12-18T00:01:00Z,A,10,7.0,7.0,1,9,5\n")
        self.assertEqual(bh.read(path), {"A": 7.0})

    def test_main_always_exits_zero(self):
        self.report(1, A=1.0)
        self.assertEqual(bh.main([self.dir.name, "1"]), 0)
        self.assertEqual(bh.main([self.dir.name, "9"]), 0)


if __name__ == "__main__":
    unittest.main()
