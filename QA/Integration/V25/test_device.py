"""Synthetic guard tests. Nothing in here is evidence of on-device behavior."""
import csv
from contextlib import redirect_stdout
import io
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch, Mock

import device as d


class Ledger(unittest.TestCase):
    def setUp(self):
        folder = TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        self.csv = self.root / "results.csv"
        self.matrix = Path(__file__).resolve().parents[2] / "Hands/MATRIX-28.csv"
        self.scenarios = d.cases(self.matrix)
        self.ids = ("a"*40, "b"*64)
        d.create(self.csv, self.ids, self.scenarios)

    def read(self):
        with self.csv.open(encoding="utf-8-sig", newline="") as f:
            return list(csv.reader(f))

    def check(self, rows):
        with self.csv.open("w", encoding="utf-8-sig", newline="") as f:
            csv.writer(f).writerows(rows)
        with redirect_stdout(io.StringIO()):
            return d.review(self.csv, self.ids, self.scenarios)

    def test_unrun(self):
        self.assertEqual(len(self.scenarios), 28 + len(d.CHECKS))
        self.assertEqual(len([s for s in self.scenarios if s.startswith("cast-")]), 6)
        self.assertTrue(all(r[-2] == "NOT RUN" for r in self.read()[1:]))
        self.assertEqual(self.check(self.read()), 2)
        with self.assertRaises(FileExistsError):
            d.create(self.csv, self.ids, self.scenarios)

    def test_coverage(self):
        rows = self.read()
        for data in (rows[:-1], rows+[rows[-1]], rows[:1]+rows[2:]+rows[-1:]):
            with self.assertRaises(ValueError):
                self.check(data)

    def test_require_evidence(self):
        rows = self.read()
        for col, bad in [(0, "c"*40), (1, "d"*64), (2, "29"), (4, "SIMULATED"), (4, "PASS")]:
            original = rows[1][col]
            rows[1][col] = bad
            with self.assertRaises(ValueError):
                self.check(rows)
            rows[1][col] = original

    def test_failure_precedes_missing(self):
        rows = self.read()
        rows[4][-2:] = ["FAIL", "fixture"]
        self.assertEqual(self.check(rows), 1)
        for row in rows[1:]:
            row[-2:] = ["PASS", "fixture"]
        self.assertEqual(self.check(rows), 0)

    def test_apk_and_source(self):
        apk = self.root / "I10-HONOR.apk"
        apk.write_bytes(b"fixture")
        key = d.digest(apk)
        data = dict(package=d.PACKAGE, sha=self.ids[0], apk_sha256=key,
                    versionCode=26, status="TRIAL_CHECKED", stage="complete", evidence={apk.name: key})
        path = self.root / "evidence.json"
        for k, v in (("sha", "abcd"), ("status", "BLOCKED"), ("versionCode", 25)):
            path.write_text(json.dumps(dict(data, **{k: v})))
            with self.assertRaises(ValueError):
                d.build_id(self.root)
        path.write_text(json.dumps(data))
        self.assertEqual(d.build_id(self.root), (self.ids[0], key))
        apk.write_bytes(b"changed")
        with self.assertRaises(ValueError):
            d.build_id(self.root)

    def test_adb_mismatch(self):
        with patch.object(d.subprocess, "run", side_effect=[
            Mock(returncode=0, stdout=i) for i in ("HONOR", "package:/data/app/base.apk", "c"*64+"  base.apk")
        ]), self.assertRaisesRegex(ValueError, "Installed APK mismatch"):
            d.installed("adb", self.ids[1])

    def test_matrix_not_inferred_from_simulation(self):
        copy = self.root / "matrix.csv"
        copy.write_bytes(self.matrix.read_bytes().replace(b"04,Tap,", b"04,Unknown,"))
        with self.assertRaisesRegex(ValueError, "MATRIX"):
            d.cases(copy)


if __name__ == "__main__":
    unittest.main()
