#!/usr/bin/env python3
"""Standalone verification tests for G12.0 Heart data package (SIMULATED / static desktop)."""

import hashlib
import json
import pathlib
import re
import sys

REPO = pathlib.Path(__file__).resolve().parents[3]
DATA = REPO / "Assets" / "External" / "Gemini" / "HeartG12" / "Data"
OUT_LOG = pathlib.Path(__file__).parent / "heart_test.log"
OUT_JSON = pathlib.Path(__file__).parent / "heart_test_report.json"


def lookup_part(parts_list, part_key, active_topic, request_topic, active_session, request_session):
    if request_session != active_session:
        return {"status": "STALE_SESSION", "part": None}
    if request_topic != active_topic:
        return {"status": "TOPIC_MISMATCH", "part": None}
    matches = [p for p in parts_list if p.get("partKey") == part_key]
    if len(matches) == 0:
        return {"status": "MISSING", "part": None}
    if len(matches) > 1:
        return {"status": "DUPLICATE", "part": None}
    return {"status": "OK", "part": matches[0]}


def run_tests():
    checks = []

    def record(name, passed, detail):
        checks.append({"test": name, "status": "PASS" if passed else "FAIL", "detail": detail})

    manifest = json.loads((DATA / "heart-manifest.json").read_text(encoding="utf-8"))
    topic5 = json.loads((DATA / "topic5-heart-parts.json").read_text(encoding="utf-8"))
    aura = json.loads((DATA / "aura-cards-heart-draft.json").read_text(encoding="utf-8"))
    parts = topic5["parts"]

    # 1. Manifest hashes & GUIDs match repo files
    guid_re = re.compile(r"^guid:\s*([0-9a-f]{32})\s*$", re.MULTILINE)
    for asset in manifest["assets"]:
        p = REPO / asset["relativePath"]
        raw = p.read_bytes()
        sha = hashlib.sha256(raw).hexdigest()
        meta_guid = guid_re.search(pathlib.Path(str(p) + ".meta").read_text(encoding="utf-8")).group(1)
        ok = (sha == asset["sha256"] and len(raw) == asset["bytes"] and meta_guid == asset["unityGuid"])
        record(
            f"asset_integrity:{asset['assetKey']}",
            ok,
            f"bytes={len(raw)} sha_match={sha == asset['sha256']} guid_match={meta_guid == asset['unityGuid']}",
        )

    # 2. Combined triangle disclaimer (243,592 is sum of both files, not per-frame)
    total_tris = sum(p["triangles"] for p in parts)
    record(
        "triangle_count_sum",
        total_tris == 243592 and manifest["geometrySummary"]["combinedTrianglesInBothFiles"] == 243592,
        f"sum_triangles={total_tris} (both files combined, NOT per-frame)",
    )

    # 3. Exact lookup: valid left ventricle
    res = lookup_part(parts, "heart_left_ventricle", 5, 5, "S-100", "S-100")
    record(
        "lookup_valid_left_ventricle",
        res["status"] == "OK" and res["part"]["meshName"] == "VH_M_heart_left_ventricle" and res["part"]["nameVi"] == "Tâm thất trái",
        f"status={res['status']} mesh={res['part']['meshName'] if res['part'] else None}",
    )

    # 4. Exact lookup: wrong/typo key must NOT fuzzy match
    res = lookup_part(parts, "left_ventricle_typo", 5, 5, "S-100", "S-100")
    record("lookup_wrong_key_returns_missing", res["status"] == "MISSING", f"status={res['status']}")

    # 5. Exact lookup: missing key returns MISSING
    res = lookup_part(parts, "nonexistent_chamber", 5, 5, "S-100", "S-100")
    record("lookup_missing_key_returns_missing", res["status"] == "MISSING", f"status={res['status']}")

    # 6. Duplicate key must return DUPLICATE
    dup_parts = parts + [dict(parts[0])]
    dup_key = parts[0]["partKey"]
    res = lookup_part(dup_parts, dup_key, 5, 5, "S-100", "S-100")
    record("lookup_duplicate_returns_duplicate", res["status"] == "DUPLICATE", f"key={dup_key} status={res['status']}")

    # 7. Session switch & topic switch rejection
    res_sess = lookup_part(parts, "heart_left_ventricle", 5, 5, "S-101", "S-100")
    res_topic = lookup_part(parts, "heart_left_ventricle", 6, 5, "S-101", "S-101")
    record(
        "session_and_topic_switch_rejected",
        res_sess["status"] == "STALE_SESSION" and res_topic["status"] == "TOPIC_MISMATCH",
        f"session={res_sess['status']} topic={res_topic['status']}",
    )

    # 8. Oxygenation NOT inferred from vessel color
    pa = next(p for p in parts if p["partKey"] == "pulmonary_trunk")
    pv = next(p for p in parts if p["partKey"] == "pulmonary_vein_L_sup")
    record(
        "vessel_color_not_oxygenation",
        pa["oxygenLevelStatus"] == "oxygen_poor"
        and pa["colorEqualsOxygenation"] is False
        and pv["oxygenLevelStatus"] == "oxygen_rich"
        and pv["colorEqualsOxygenation"] is False,
        f"pulmonary_trunk={pa['oxygenLevelStatus']}/{pa['biologyLessonColorRule']} pulmonary_vein={pv['oxygenLevelStatus']}/{pv['biologyLessonColorRule']}",
    )

    # 9. Aura draft data completeness (draft, 4 modes, 'Đây là gì?', 4 quiz with explanations)
    quiz = aura["quizQuestions"]
    modes = aura["curriculumIndex"]["modes"]
    what_is = aura["whatIsThisCards"]
    all_explained = all(bool(q.get("explanation")) and q.get("status") == "draft" for q in quiz)
    record(
        "aura_draft_completeness",
        aura["status"] == "draft" and len(modes) == 4 and len(quiz) == 4 and all_explained and len(what_is) >= 10,
        f"status={aura['status']} modes={len(modes)} whatIsThis={len(what_is)} quiz={len(quiz)}",
    )

    # 10. All 38 partKeys unique & all GUIDs in Assets/External/Gemini/HeartG12 unique vs repo
    keys = [p["partKey"] for p in parts]
    record("unique_part_keys_38", len(keys) == 38 and len(set(keys)) == 38, f"count={len(keys)} unique={len(set(keys))}")

    all_guids = []
    for meta in (REPO / "Assets").rglob("*.meta"):
        m = guid_re.search(meta.read_text(encoding="utf-8", errors="ignore"))
        if m:
            all_guids.append(m.group(1))
    dup_guids = len(all_guids) - len(set(all_guids))
    record("unique_meta_guids_whole_repo", dup_guids == 0, f"total_guids={len(all_guids)} duplicates={dup_guids}")

    passed = sum(1 for c in checks if c["status"] == "PASS")
    failed = len(checks) - passed
    report = {
        "suite": "G12.0 Heart Data Verification",
        "dataType": "SIMULATED_STATIC_DESKTOP",
        "total": len(checks),
        "passed": passed,
        "failed": failed,
        "checks": checks,
    }
    OUT_JSON.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    lines = [f"[{c['status']}] {c['test']} — {c['detail']}" for c in checks]
    lines.append(f"SUMMARY: {passed}/{len(checks)} PASS, {failed} FAIL (SIMULATED_STATIC_DESKTOP)")
    OUT_LOG.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print("\n".join(lines))
    sys.exit(0 if failed == 0 else 1)


if __name__ == "__main__":
    run_tests()
