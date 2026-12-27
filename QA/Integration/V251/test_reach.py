import unittest
from unittest.mock import patch
import reach


class ReachTests(unittest.TestCase):
    ids = ("b" * 40, "a" * 64)
    checks = {"UI/A/B": "B", "SCREEN/U04": "DISABLED", "RAY/left/bottom": "target"}

    def setUp(self):
        self.rows = [dict(zip(reach.FIELDS, [*self.ids, key, value,
                     "ABSENT" if key == "SCREEN/U04" else "PASS",
                     "A > B", "synthetic fixture", "9", "0", "0"]))
                     for key, value in self.checks.items()]

    def check(self):
        reach.review(self.rows, self.ids, self.checks)

    def test_boundaries(self):
        self.check()
        self.rows[-1]["hits_of_10"] = "10"
        self.check()

    def test_invalid(self):
        for index, name, value in ((0, "route", "A > "), (0, "target", "other"),
                                   (0, "apk_sha256", "b"), (0, "sha", ""),
                                   (1, "result", "PASS"), (2, "observation", ""),
                                   (2, "hits_of_10", "8"), (2, "hits_of_10", "11"),
                                   (2, "false_clicks", "1"), (2, "stuck", "1")):
            with self.subTest(name=name, value=value), patch.dict(self.rows[index], {name: value}):
                with self.assertRaises(ValueError):
                    self.check()

    def test_missing_duplicate(self):
        with self.assertRaises(ValueError):
            reach.review(self.rows[:2], self.ids, self.checks)
        self.rows[-1] = self.rows[0]
        with self.assertRaises(ValueError):
            self.check()

    def test_scenarios(self):
        checks = reach.scenarios({}, {})
        self.assertEqual(sum(k.startswith("GESTURE/") for k in checks), 28)
        self.assertEqual(sum(k.startswith("GROUP/") for k in checks), 56)
        self.assertEqual(sum(k.startswith("RAY/") for k in checks), 16)

    def test_button_ownership(self):
        yaml = """--- !u!1 &1
GameObject:
  m_Name: Gate_Apps
--- !u!114 &2
  m_GameObject: {fileID: 1}
  m_EditorClassIdentifier: UnityEngine.UI::UnityEngine.UI.Button
--- !u!114 &3
  m_GameObject: {fileID: 1}
  m_EditorClassIdentifier: CardboardXR.UI::CardboardXR.UI.M3Button
  m_Button: {fileID: 2}
"""
        self.assertEqual(reach.buttons(yaml), ["Gate_Apps"])
        with self.assertRaises(ValueError):
            reach.buttons(yaml.replace("fileID: 2", "fileID: 0"))
        with self.assertRaises(ValueError):
            reach.buttons(yaml.replace("fileID: 1", "fileID: 8", 1))

    def test_case_sensitive_binding(self):
        with patch.object(reach, "read", return_value='m_HomeAdapter.BindButton("Gate_Apps", Run);'):
            calls, missing = reach.bindings(reach.Path("."), {"A": "gate_apps"})
            self.assertEqual(len(calls), 1)
            self.assertEqual(missing, calls)
