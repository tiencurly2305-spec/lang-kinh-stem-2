"""Unit inputs only. These tests contain no phone measurements."""
import unittest
import numpy as np
import stereo


class Stereo(unittest.TestCase):
    def setUp(self):
        self.mask = np.full((12, 24, 3), 255, dtype=np.uint8)
        self.mask[:2] = self.mask[-2:] = self.mask[:,11:13] = 0
        self.mask[2, :3] = 0
        self.dark = np.full_like(self.mask, 20)
        self.light = np.full_like(self.mask, 180)
        self.light[self.mask == 0] = 20

    def read(self):
        return stereo.measure(self.mask, self.dark, self.light, 60)

    def test_mask_and_split(self):
        for eye in self.read().values():
            self.assertEqual(eye["unresponsive"], 0)
            self.assertEqual(eye["top_max_px"], 0)

    def test_one_eye_bottom(self):
        self.light[7:10, 13:] = 20
        data = self.read()
        self.assertEqual(data["left"]["unresponsive"], 0)
        self.assertEqual(data["right"]["bottom_rows"], 3)

    def test_gray_and_black_both_fail(self):
        self.light[:, 0:2] = self.dark[:, 0:2] = 95
        self.light[:, 22:] = self.dark[:, 22:] = 0
        data = self.read()
        self.assertEqual(data["left"]["left_columns"], 2)
        self.assertEqual(data["right"]["right_columns"], 2)

    def test_partial_edge_detected(self):
        self.light[2:5, 5:7] = 20
        data = self.read()["left"]
        self.assertEqual(data["top_rows"], 0)
        self.assertEqual(data["top_max_px"], 3)
        self.assertEqual(data["unresponsive"], 6)

    def test_invalid(self):
        for bad in [self.mask[:5], self.mask // 2, self.mask * 0]:
            with self.assertRaises(ValueError):
                stereo.measure(bad, self.dark, self.light, 20)
        self.light[:,13:] = self.dark[:,13:]
        with self.assertRaises(ValueError):
            self.read()

    def test_fov_off_center(self):
        self.assertAlmostEqual(stereo.angles(100, 80, 50, 40, 50, 40)[0], 90)
        self.assertLess(stereo.angles(100, 80, 50, 40, 30, 40)[0], 90)
        for value in [0, -1, float("nan"), float("inf")]:
            with self.assertRaises(ValueError):
                stereo.angles(100, 80, value, 40, 50, 40)
