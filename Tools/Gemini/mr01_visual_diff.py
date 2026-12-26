#!/usr/bin/env python3
"""Compare official MR-01 V2 PNGs against Unity real renders (ID-SHA12.png) with 50% overlay & MAE score."""
import argparse, csv, json
from pathlib import Path
from PIL import Image, ImageChops, ImageStat

def compare_pair(ref_path: Path, cap_path: Path, out_dir: Path, img_id: str) -> dict:
    with Image.open(ref_path).convert("RGB") as ref, Image.open(cap_path).convert("RGB") as cap:
        size_match = (ref.size == cap.size)
        cap_resized = cap if size_match else cap.resize(ref.size, Image.Resampling.LANCZOS)
        diff = ImageChops.difference(ref, cap_resized)
        mae = sum(ImageStat.Stat(diff).mean) / 3.0
        overlay = Image.blend(ref, cap_resized, 0.5)

        side = Image.new("RGB", (ref.width * 2, ref.height))
        side.paste(ref, (0, 0))
        side.paste(cap_resized, (ref.width, 0))

        out_dir.mkdir(parents=True, exist_ok=True)
        overlay.save(out_dir / f"{img_id}_overlay50.png")
        side.save(out_dir / f"{img_id}_sidebyside.png")
        return {"id": img_id, "size_match": size_match, "ref_size": list(ref.size), "cap_size": list(cap.size), "mae_rgb": round(mae, 2)}

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--manifest", required=True, type=Path)
    ap.add_argument("--ref-root", required=True, type=Path)
    ap.add_argument("--captures", required=True, type=Path)
    ap.add_argument("--out", required=True, type=Path)
    args = ap.parse_args()

    results, missing = [], []
    with args.manifest.open(encoding="utf-8-sig", newline="") as f:
        for row in csv.DictReader(f):
            iid, rel, sha = row["id"].strip(), row["path"].strip(), row["sha256"].strip()
            cap = args.captures / f"{iid}-{sha[:12]}.png"
            if not cap.exists():
                missing.append(f"{iid}-{sha[:12]}.png")
                continue
            results.append(compare_pair(args.ref_root / rel, cap, args.out, iid))

    summary = {"compared": len(results), "missing": len(missing), "results": results, "missing_files": missing}
    args.out.mkdir(parents=True, exist_ok=True)
    (args.out / "diff_report.json").write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"Compared: {len(results)} | Missing: {len(missing)}")

if __name__ == "__main__":
    main()
