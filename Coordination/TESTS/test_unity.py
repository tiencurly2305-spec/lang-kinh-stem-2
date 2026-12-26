"""Synthetic fixtures test runner guards only. No Unity result is asserted here."""
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZipFile
import unity


class GuardTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.path = Path(temp.name) / "fixture"

    def test_ref_not_commit(self):
        with self.assertRaises(RuntimeError):
            unity.source(self.path, "origin/develop")

    def test_wrong_editor(self):
        line = "Initialize engine version: 6000.6.8f1 (237b6593792b)"
        unity.validate_log(line)
        for bad in (line.replace("8f1", "8f2"), line.replace("237b", "1122"),
                    line + "\nerror CS1001"):
            with self.assertRaises(RuntimeError):
                unity.validate_log(bad)

    def test_partial_or_skipped_editmode(self):
        xml = ('<test-run result="Passed" passed="1" total="1" failed="0" skipped="0" '
               'inconclusive="0"><test-case result="Passed"/></test-run>')
        self.path.write_text(xml)
        self.assertEqual(unity.edit_mode(self.path), 1)
        for bad in (xml.replace('total="1"', 'total="2"'),
                    xml.replace('skipped="0"', 'skipped="1"'),
                    xml.replace('<test-case result="Passed"/>', '')):
            self.path.write_text(bad)
            with self.assertRaises(RuntimeError):
                unity.edit_mode(self.path)

    def test_missing_callback(self):
        lines = [f"[MR01 SMOKE] PASS step {i}" for i in range(20)]
        lines.append("[MR01 SMOKE] PASS completed 20/20")
        unity.play("\n".join(lines))
        with self.assertRaises(RuntimeError):
            unity.play("\n".join(lines[1:]))

    def test_arm64_only(self):
        with ZipFile(self.path, "w") as z:
            z.writestr("lib/arm64-v8a/libil2cpp.so", b"mock")
        unity.apk_contents(self.path)
        with ZipFile(self.path, "a") as z:
            z.writestr("lib/x86/libil2cpp.so", b"mock")
        with self.assertRaises(RuntimeError):
            unity.apk_contents(self.path)

    def test_missing_android(self):
        with self.assertRaises(RuntimeError):
            unity.tools(Path(unity.sys.executable))


if __name__ == "__main__":
    unittest.main()
