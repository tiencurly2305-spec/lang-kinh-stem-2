"""Synthetic projections only. No device or Unity is exercised here."""
import unittest

import cv2 as cv
import numpy as np

from probe import BOARD, CAMERA, Probe, marker, project

CAL = dict(width=960, height=720, fx=850, fy=840, cx=480, cy=360,
           distortion=[0]*5, side_m=.2)


class ProbeTests(unittest.TestCase):
    def setUp(self):
        self.p = Probe(**CAL)
        self.r = cv.Rodrigues(np.array([.28, .38, 0.]))[0] @ np.diag([1., -1., -1.])
        self.t = np.array([0., 0., .72])
        self.view = self.render(self.r, self.t)

    def render(self, r, t):
        corners = project(self.p.square, r, t, self.p.k, self.p.d)
        src = np.float32([[149.5,149.5],[1049.5,149.5],[1049.5,1049.5],[149.5,1049.5]])
        homography = cv.getPerspectiveTransform(src, corners.astype(np.float32))
        return cv.warpPerspective(marker(), homography, self.p.shape[::-1], borderValue=255)

    def warm(self):
        for ts in [0, 33]:
            self.assertEqual(self.p.frame(ts, self.view)["reason"], "warming_up")

    def test_plane_translation_and_anchor(self):
        self.warm()
        local = np.array([.027, -.039, 0])
        hit = project(local[None], self.r, self.t, self.p.k, self.p.d)[0]
        result = self.p.frame(66, self.view, hit)
        self.assertTrue(result["valid"])
        np.testing.assert_allclose(result["camera_m"], -BOARD @ self.r.T @ self.t, atol=.008)
        np.testing.assert_allclose(result["camera_to_board_unity"], BOARD @ self.r.T @ CAMERA, atol=.01)
        np.testing.assert_allclose(result["anchor_m"], BOARD @ local, atol=.002)
        moved = self.t + [.025, .01, .025]
        view = self.render(self.r, moved)
        result = self.p.frame(99, view)
        np.testing.assert_allclose(result["anchor_px"], project(local[None], self.r, moved,
                                                              self.p.k, self.p.d)[0], atol=2)

    def test_loss_requires_repick(self):
        self.warm()
        self.assertIn("anchor_m", self.p.frame(66, self.view, [480, 360]))
        self.assertEqual(self.p.frame(99, np.zeros_like(self.view))["reason"], "missing_or_duplicate_marker")
        for ts in [132, 165, 198]:
            result = self.p.frame(ts, self.view)
        self.assertTrue(result["valid"])
        self.assertNotIn("anchor_m", result)

    def test_stale_and_duplicate_frames(self):
        self.warm()
        self.assertEqual(self.p.frame(33, self.view)["reason"], "invalid_timestamp")
        self.assertEqual(self.p.frame(66, self.view)["reason"], "warming_up")
        self.assertEqual(self.p.frame(99, self.view)["reason"], "warming_up")
        self.assertEqual(self.p.frame(350, self.view)["reason"], "warming_up")

    def test_ambiguous_front_view(self):
        r = np.diag([1., -1., -1.])
        corners = project(self.p.square, r, self.t, self.p.k, self.p.d)
        self.assertIsNone(self.p.solve(corners))

    def test_jump(self):
        self.warm()
        self.assertEqual(self.p.frame(66, self.render(self.r, self.t+[.18, 0., 0.]))["reason"], "pose_jump")

    def test_outside_marker(self):
        self.warm()
        self.assertEqual(self.p.frame(66, self.view, [300, 360])["reason"], "outside_marker")

    def test_camera_intrinsics(self):
        with self.assertRaises(ValueError):
            Probe(**{**CAL, "fx": 0})
        self.assertFalse(self.p.frame(10, self.view[:300])["valid"])

    def test_duplicate_marker(self):
        left = self.render(self.r, self.t+[-.18, 0., 0.])
        right = self.render(self.r, self.t+[.18, 0., 0.])
        self.assertEqual(self.p.frame(0, np.minimum(left,right))["reason"], "missing_or_duplicate_marker")


if __name__ == "__main__":
    unittest.main()
