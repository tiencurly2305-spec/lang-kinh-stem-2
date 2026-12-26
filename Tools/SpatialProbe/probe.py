"""Offline marker-relative camera pose. Reads calibrated local frames, never drives Unity."""
import argparse
import json
import sys
from pathlib import Path

import cv2 as cv
import numpy as np

MARKER_ID = 17
DICT = cv.aruco.getPredefinedDictionary(cv.aruco.DICT_4X4_50)
# IPPE square X right / Y toward top / Z outward -> local Unity X right / Y outward / Z toward top.
BOARD = np.eye(3)[[0, 2, 1]]
CAMERA = np.diag([1., -1., 1.])  # camera coordinates OpenCV -> Unity
MAX_GAP_MS = 120


def marker():
    tile = cv.aruco.generateImageMarker(DICT, MARKER_ID, 900)
    return cv.copyMakeBorder(tile, 150, 150, 150, 150, cv.BORDER_CONSTANT, value=255)


def project(points, rotation, translation, k, d):
    return cv.projectPoints(points, rotation, translation, k, d)[0].reshape(-1, 2)


class Probe:
    def __init__(self, width, height, fx, fy, cx, cy, distortion, side_m):
        if (type(width) is not int or type(height) is not int or
                not np.isfinite([fx, fy, cx, cy, side_m]).all() or
                min(fx, fy, side_m) <= 0 or not (0 < cx < width and 0 < cy < height)):
            raise ValueError("Invalid pinhole calibration")
        self.shape = height, width
        self.k = np.array([[fx, 0, cx], [0, fy, cy], [0, 0, 1]], dtype=float)
        self.d = np.asarray(distortion, dtype=float)
        if self.d.shape != (5,) or not np.isfinite(self.d).all():
            raise ValueError("Expected k1,k2,p1,p2,k3")
        self.half = side_m / 2
        self.square = self.half * np.array([[-1., 1, 0], [1., 1, 0], [1., -1, 0], [-1., -1, 0]])
        params = cv.aruco.DetectorParameters()
        params.cornerRefinementMethod = cv.aruco.CORNER_REFINE_SUBPIX
        self.detector = cv.aruco.ArucoDetector(DICT, params)
        self.last = -1
        self.reset()

    def reset(self):
        self.anchor = None
        self.previous = None
        self.streak = 0

    def reject(self, reason):
        self.reset()
        return {"valid": False, "reason": reason}

    def solve(self, corners):
        # IPPE can return two plausible poses. Reject ambiguous and back-facing solutions.
        edge = np.roll(corners, -1, axis=0) - corners
        if np.min(np.linalg.norm(edge, axis=1)) < 60:
            return None
        _, rotations, positions, _ = cv.solvePnPGeneric(
            self.square, corners, self.k, self.d, flags=cv.SOLVEPNP_IPPE_SQUARE)
        solutions = []
        for rv, tv in zip(rotations, positions):
            r = cv.Rodrigues(rv)[0]
            t = tv.ravel()
            if not np.isfinite(r).all() or not np.isfinite(t).all():
                continue
            if ((self.square @ r.T + t)[:, 2] <= 0).any() or -r[:, 2] @ t < .25 * np.linalg.norm(t):
                continue
            diff = project(self.square, rv, tv, self.k, self.d) - corners
            error = np.sqrt(np.mean(np.sum(diff * diff, axis=1)))
            if np.isfinite(error):
                solutions.append((float(error), r, t))
        solutions.sort(key=lambda x: x[0])
        if not solutions or solutions[0][0] > 1.5:
            return None
        if len(solutions) > 1 and solutions[1][0] - solutions[0][0] < .5:
            return None
        return solutions[0]

    def frame(self, timestamp_ms, image, pick=None):
        if type(timestamp_ms) is not int or timestamp_ms <= self.last:
            return self.reject("invalid_timestamp")
        elapsed = timestamp_ms - self.last
        if elapsed > MAX_GAP_MS:
            self.reset()
        self.last = timestamp_ms
        if image is None or image.shape != self.shape or image.dtype != np.uint8:
            return self.reject("invalid_frame")
        detections, ids, _ = self.detector.detectMarkers(image)
        hits = [] if ids is None else np.flatnonzero(ids.ravel() == MARKER_ID)
        if len(hits) != 1:
            return self.reject("missing_or_duplicate_marker")
        pose = self.solve(detections[hits[0]].reshape(4, 2).astype(float))
        if pose is None:
            return self.reject("unreliable_plane")
        error, r, t = pose
        center = -r.T @ t
        if self.previous is not None:
            old_r, old_center = self.previous
            turn = np.arccos(np.clip((np.trace(old_r.T @ r)-1)/2, -1, 1))
            if np.linalg.norm(center-old_center) > .015 + .002 * elapsed or turn > .06 + .005 * elapsed:
                return self.reject("pose_jump")
        self.previous = r, center
        self.streak += 1
        if self.streak < 3:
            return {"valid": False, "reason": "warming_up"}
        result = {"valid": True, "reprojection_rms_px": error, "camera_m": (BOARD @ center).tolist(),
                  "camera_to_board_unity": (BOARD @ r.T @ CAMERA).tolist()}
        if pick is not None:
            pixel = np.asarray(pick, dtype=float)
            if (pixel.shape != (2,) or not np.isfinite(pixel).all() or
                    (pixel < 0).any() or (pixel >= self.shape[::-1]).any()):
                return self.reject("invalid_pixel")
            uv = cv.undistortPoints(pixel.reshape(1, 1, 2), self.k, self.d).ravel()
            ray = r.T @ np.array([*uv, 1.])
            if not np.isfinite(ray).all() or ray[2] >= -1e-6:
                return self.reject("invalid_ray")
            point = center - center[2] / ray[2] * ray
            if max(abs(point[:2])) > self.half:
                return self.reject("outside_marker")
            self.anchor = point
        if self.anchor is not None:
            projected = project(self.anchor.reshape(1, 3), r, t, self.k, self.d)[0]
            if not np.isfinite(projected).all() or (projected < 0).any() or (projected >= self.shape[::-1]).any():
                return self.reject("anchor_out_of_frame")
            result["anchor_m"] = (BOARD @ self.anchor).tolist()
            result["anchor_px"] = projected.tolist()
        return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--marker", type=Path)
    mode.add_argument("--calibration", type=Path)
    args = parser.parse_args()
    if args.marker:
        with args.marker.open("xb") as output:
            output.write(cv.imencode(".png", marker())[1].tobytes())
        return
    probe = Probe(**json.loads(args.calibration.read_text(encoding="utf-8")))
    for line in sys.stdin:
        row = json.loads(line)
        ts = row["timestamp_ms"]
        image = cv.imread(row["path"], cv.IMREAD_GRAYSCALE | cv.IMREAD_IGNORE_ORIENTATION)
        result = probe.frame(ts, image, row.get("pick_px"))
        print(json.dumps({"timestamp_ms": ts, **result}, allow_nan=False))


if __name__ == "__main__":
    main()
