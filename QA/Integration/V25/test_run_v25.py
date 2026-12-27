"""Guard tests only. No Unity run, real signing result or phone verdict."""
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import Mock

import run_v25 as v

GOOD = f"package: name='{v.PACKAGE}' versionCode='26' versionName='0.13.2-r4'\napplication-debuggable\n"
CERT = "Verified using v2 scheme (APK Signature Scheme v2): true\nSigner #1 certificate SHA-256 digest: " + "b"*64


class Guards(unittest.TestCase):
    def test_package(self):
        self.assertEqual(v.identity(GOOD)["versionCode"], 26)
        self.assertEqual(v.identity(GOOD.replace("'26'", "'27'"))["versionCode"], 27)
        for bad in (GOOD*2, GOOD.splitlines()[0], GOOD.replace("integrated", "auralan"),
                    GOOD.replace("r4", "r3"), GOOD.replace("'26'", "'26x'")):
            with self.assertRaises(ValueError):
                v.identity(bad)

    def test_prior_builds(self):
        for code in (22, 23, 24, 25):
            with self.assertRaises(ValueError):
                v.identity(GOOD.replace("'26'", f"'{code}'"))

    def test_explicit_v25_reproduction(self):
        self.assertEqual(v.identity(GOOD.replace("'26'", "'25'"), 25)["versionCode"], 25)

    def test_certificate(self):
        self.assertEqual(v.certificate(CERT), "b"*64)
        for bad in (CERT.replace("true", "false"), CERT[:-1], CERT+"\n"+CERT, "CN=Android Debug"):
            with self.assertRaises(ValueError):
                v.certificate(bad)

    def test_missing_baseline_not_verified(self):
        u = Mock()
        u.command.side_effect = ["", GOOD, CERT]
        report = v.check_apk(u, [Path("tool")]*4, Path(__file__), None)
        self.assertEqual(report["signing_match_v24"], "NOT RUN")

    def test_wrong_baseline_or_signer(self):
        u = Mock()
        u.command.side_effect = ["", GOOD, CERT, "", GOOD, CERT, CERT.replace("b"*64, "c"*64)]
        for sha in (v.V24, v.digest(Path(__file__))):
            with unittest.mock.patch.object(v, "V24", sha), self.assertRaises(ValueError):
                v.check_apk(u, [Path("tool")]*4, Path(__file__), Path(__file__))

    def test_edit_requires_gravity_case(self):
        with TemporaryDirectory() as d:
            xml = Path(d)/"edit.xml"
            xml.write_text('<test-run><test-case name="Other"/></test-run>')
            with self.assertRaises(ValueError):
                v.edit(Mock(), xml)

    def test_reject_unknown_kit(self):
        with TemporaryDirectory() as d:
            (Path(d)/"unity.py").write_text("raise AssertionError()")
            with self.assertRaises(ValueError):
                v.kit(Path(d))

    @unittest.skipUnless(os.getenv("V25_KIT"), "Set V25_KIT to #12 Coordination/TESTS")
    def test_kit(self):
        u = v.kit(Path(os.environ["V25_KIT"]).resolve())
        self.assertEqual(u.VERSION, "6000.6.8f1")
        with self.assertRaises(RuntimeError):
            u.play("[MR01 SMOKE] PASS completed 20/20")
        header = f"Initialize engine version: {u.VERSION} ({u.REVISION})\n"
        u.validate_log(header + v.CATALOG, [v.CATALOG])
        with self.assertRaises(RuntimeError):
            u.validate_log(header + v.CATALOG.replace("Missing=0", "Missing=1"), [v.CATALOG])


if __name__ == "__main__":
    unittest.main()
