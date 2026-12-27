"""V25.1 offline differential target check. No network, image output or device verdict."""
import argparse
import json
import math
from pathlib import Path

import numpy as np
from PIL import Image


def angles(width, height, fx, fy, cx, cy):
    """Optical frustum in source sensor axes. Must use intrinsics for this exact stream."""
    if not all(math.isfinite(v) for v in (width, height, fx, fy, cx, cy)):
        raise ValueError("nonfinite intrinsics")
    if not (fx > 0 and fy > 0 and 0 < cx < width and 0 < cy < height):
        raise ValueError("uncalibrated or mismatched frame")
    def axis(length, focal, center):
        return math.degrees(math.atan(center / focal) + math.atan((length-center) / focal))
    return axis(width, fx, cx), axis(height, fy, cy)


def read(path):
    with Image.open(path) as image:
        if image.format != "PNG" or getattr(image, "n_frames", 1) != 1:
            raise ValueError("use a single lossless native-resolution PNG")
        return np.array(image.convert("RGB"), dtype=np.uint8)


def bands(mask, response):
    """Count inactive samples and wholly unresponsive leading rows/columns inside each eye."""
    yy, xx = np.nonzero(mask)
    if not len(xx):
        raise ValueError("empty eye mask")
    if not response[mask].any():
        raise ValueError("no response from eye, check exposure, camera and input pair")
    def gap(axis, reverse):
        eligible = mask.any(axis=axis)
        live = (response & mask).any(axis=axis)[eligible]
        return int(np.argmax(live[::-1] if reverse else live))
    off = mask & ~response
    # Per-side counts include irregular bands, also when only part of an edge is affected.
    result = dict(pixels=int(mask.sum()), unresponsive=int(off.sum()),
                  left_columns=gap(0, False), right_columns=gap(0, True),
                  top_rows=gap(1, False), bottom_rows=gap(1, True))
    for name, axis, reverse in (("top", 0, False), ("bottom", 0, True),
                                 ("left", 1, False), ("right", 1, True)):
        m = np.flip(mask, axis) if reverse else mask
        r = np.flip(response, axis) if reverse else response
        valid = m.any(axis=axis)
        first = np.argmax(m, axis=axis)
        last = m.shape[axis]-1-np.argmax(np.flip(m, axis), axis=axis)
        hit = np.argmax(m & r, axis=axis)
        dist = np.where((m & r).any(axis=axis), hit-first, last-first+1)
        result[name+"_max_px"] = int(dist[valid].max())
    return result


def measure(mask, dark, bright, threshold):
    if not 1 <= threshold <= 255:
        raise ValueError("invalid differential threshold")
    if dark.shape != bright.shape or mask.shape != dark.shape or mask.ndim != 3 or mask.shape[2] != 3:
        raise ValueError("incompatible native frame dimensions")
    if not np.all((mask == 0) | (mask == 255)) or not np.array_equal(mask[:, :, 0], mask[:, :, 1]) or not np.array_equal(mask[:, :, 1], mask[:, :, 2]):
        raise ValueError("use a separate binary compositor mask")
    valid = mask[:, :, 0] == 255
    mid = valid.shape[1] // 2
    # Changed neutral targets must brighten all channels, not just an animated indicator.
    live = np.all(bright.astype(np.int16) - dark.astype(np.int16) >= threshold, axis=2)
    result = {}
    for label, cut in (("left", slice(0, mid)), ("right", slice(mid, None))):
        m = valid[:, cut]
        if not m.any():
            raise ValueError("missing eye")
        result[label] = bands(m, live[:, cut])
    return result


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--mask", required=True, type=Path, help="Independent optical mask, excludes divider")
    p.add_argument("--before", type=Path, nargs=2, metavar=("DARK", "BRIGHT"))
    p.add_argument("--after", type=Path, nargs=2, required=True, metavar=("DARK", "BRIGHT"))
    p.add_argument("--threshold", type=int, required=True, help="Minimum measured test contrast, 1..255")
    p.add_argument("--intrinsics", nargs=6, type=float, metavar=("W","H","FX","FY","CX","CY"))
    a = p.parse_args()
    mask = read(a.mask)
    report = {"threshold": a.threshold, "device": "REVIEW_REQUIRED"}
    if a.intrinsics:
        report["source_fov_deg_xy"] = angles(*a.intrinsics)
    for tag, files in (("before", a.before), ("after", a.after)):
        if files:
            report[tag] = measure(mask, read(files[0]), read(files[1]), a.threshold)
    print(json.dumps(report, indent=2))
    return int(any(report["after"][eye]["unresponsive"] for eye in ("left", "right")))


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (OSError, ValueError) as problem:
        raise SystemExit("BLOCKED: " + type(problem).__name__ + " — check local inputs and contrast")
