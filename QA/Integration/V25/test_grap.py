"""Small serialized fixtures, not a Unity asset approval."""
import unittest
import audit_grap as g


class GrapRegression(unittest.TestCase):
    def setUp(self):
        self.guid = "a" * 32
        self.row = dict(modelId=g.FLASK, subject="chemistry", capPartName="Stopper",
                        role="VesselWithCap", dissectionMode="None",
                        supportsFreeFormMeshCutting=False, subPartCount=4)
        self.source = f"""--- !u!54 &8
Rigidbody:
--- !u!65 &9
BoxCollider:
  m_IsTrigger: 0
--- !u!114 &10
MonoBehaviour:
  m_Script: {{fileID: 11500000, guid: {self.guid}, type: 3}}
  m_ModelId: {g.FLASK}
  m_Subject: chemistry
  m_CapPartName: Stopper
  m_Role: 3
  m_DissectionMode: 0
"""
        for i, key in enumerate(g.ANCHORS, 1):
            self.source += f"  m_{key}: {{fileID: {i}}}\n"
        for i in range(1, 6):
            self.source += f"--- !u!4 &{i}\nTransform:\n"

    def test_metadata(self):
        self.assertEqual(g.validate(self.row, self.source, self.guid), [])
        for bad in ("m_IsTrigger: 0", "m_Script: ", "m_CapPartName: Stopper", "!u!4 &2"):
            self.assertTrue(g.validate(self.row, self.source.replace(bad, bad+"X"), self.guid))

    def test_one_part_is_not_detachable(self):
        self.row["subPartCount"] = 1
        self.assertIn("no detachable stopper binding", g.validate(self.row, self.source, self.guid))

    def test_unbound_organ(self):
        self.row.update(modelId=g.HEART, subject="biology", role="Apparatus", capPartName="")
        source = self.source.replace(g.FLASK, g.HEART).replace("chemistry", "biology")
        source = source.replace("Stopper", "").replace("m_Role: 3", "m_Role: 8")
        self.assertIn("no predefined heart regions", g.validate(self.row, source, self.guid))
        self.row.update(role="SeparableOrgan", dissectionMode="PredefinedRegionSeparation")
        source = source.replace("m_Role: 8", "m_Role: 6").replace("m_DissectionMode: 0", "m_DissectionMode: 1")
        self.assertEqual(g.validate(self.row, source, self.guid), [])


if __name__ == "__main__":
    unittest.main()
