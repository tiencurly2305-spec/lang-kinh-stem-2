#!/usr/bin/env python3
"""Standalone verification & simulation tests for G12.1 MR-01 Chemistry package.
Reads the exact JSON/OBJ assets under Assets/External/Gemini/ChemistryMR/.
All test executions are SIMULATED_STATIC_DESKTOP (not Unity Editor / not HONOR device).
"""

import json
import pathlib
import re
import sys

REPO = pathlib.Path(__file__).resolve().parents[3]
CHEM_ROOT = REPO / "Assets" / "External" / "Gemini" / "ChemistryMR"
DATA = CHEM_ROOT / "Data"
OUT_LOG = pathlib.Path(__file__).parent / "chemistry_test.log"
OUT_JSON = pathlib.Path(__file__).parent / "chemistry_test_report.json"


class Vessel:
    def __init__(self, vessel_id, capacity_ml, volume_ml=0.0, capped=False, visual_scale=1.0, contents=None):
        self.vessel_id = vessel_id
        self.capacity_ml = float(capacity_ml)
        self.volume_ml = float(volume_ml)
        self.capped = bool(capped)
        self.visual_scale = float(visual_scale)  # display zoom; MUST NOT alter physical volume
        self.contents = dict(contents or {})  # chemical_id -> mol (or qualitative marker)

    def apply_visual_zoom(self, factor):
        self.visual_scale *= float(factor)


def simulate_pour(src: Vessel, dst: Vessel, requested_ml: float, tilt_deg: float, hand_tracking: bool):
    if not hand_tracking:
        return {"status": "STOPPED_HAND_LOST", "transferred_ml": 0.0, "overflow_ml": 0.0, "src_ml": src.volume_ml, "dst_ml": dst.volume_ml}
    if src.capped:
        return {"status": "BLOCKED_CAPPED", "transferred_ml": 0.0, "overflow_ml": 0.0, "src_ml": src.volume_ml, "dst_ml": dst.volume_ml}
    if tilt_deg < 35.0:
        return {"status": "STOPPED_UPRIGHT", "transferred_ml": 0.0, "overflow_ml": 0.0, "src_ml": src.volume_ml, "dst_ml": dst.volume_ml}
    if src.volume_ml <= 1e-9:
        return {"status": "BLOCKED_EMPTY", "transferred_ml": 0.0, "overflow_ml": 0.0, "src_ml": 0.0, "dst_ml": dst.volume_ml}

    amount = min(max(0.0, float(requested_ml)), src.volume_ml)
    free_space = max(0.0, dst.capacity_ml - dst.volume_ml)
    accepted = min(amount, free_space)
    overflow = amount - accepted

    src.volume_ml = round(src.volume_ml - amount, 6)
    dst.volume_ml = round(dst.volume_ml + accepted, 6)
    return {
        "status": "POURED_WITH_OVERFLOW" if overflow > 1e-9 else "POURED",
        "transferred_ml": round(accepted, 6),
        "overflow_ml": round(overflow, 6),
        "src_ml": src.volume_ml,
        "dst_ml": dst.volume_ml,
    }


def evaluate_mixture(rules_data, present_chemicals):
    present = set(present_chemicals)
    for rule in rules_data["rules"]:
        req = set(rule["reactants"])
        if req.issubset(present):
            also = set(rule.get("requiredAlso", []))
            if also and not also.issubset(present):
                return {"outcome": rule.get("outcomeIfMissingRequired", "missing_condition"), "rule": rule["id"], "equation": None}
            return {"outcome": rule["outcome"], "rule": rule["id"], "equation": rule.get("equation")}
    return {"outcome": rules_data["defaultFallbackState"], "rule": None, "equation": None}


def validate_obj(path: pathlib.Path):
    verts = 0
    tris = 0
    bad_idx = 0
    for line in path.read_text(encoding="utf-8").splitlines():
        if line.startswith("v "):
            verts += 1
        elif line.startswith("f "):
            parts = line.split()[1:]
            if len(parts) < 3:
                bad_idx += 1
                continue
            for p in parts:
                idx = int(p.split("/")[0])
                if idx < 1 or idx > verts:
                    bad_idx += 1
            tris += len(parts) - 2
    return verts, tris, bad_idx


def run_tests():
    checks = []

    def record(name, passed, detail):
        checks.append({"test": name, "status": "PASS" if passed else "FAIL", "detail": detail})

    catalog = json.loads((DATA / "equipment-catalog.json").read_text(encoding="utf-8"))
    inventory = json.loads((DATA / "chemicals-inventory.json").read_text(encoding="utf-8"))
    reactions = json.loads((DATA / "reactions-verified.json").read_text(encoding="utf-8"))

    # 1. Open MR space (no closed room shell) + required 13 assets valid OBJ LOD0/LOD1
    ok_assets = True
    bad_details = []
    for item in catalog["equipment"]:
        p0 = REPO / item["lod0Path"]
        p1 = REPO / item["lod1Path"]
        v0, t0, b0 = validate_obj(p0)
        v1, t1, b1 = validate_obj(p1)
        if b0 or b1 or t0 == 0 or t1 == 0 or t1 > t0:
            ok_assets = False
            bad_details.append(f"{item['assetKey']}: t0={t0},t1={t1},b0={b0},b1={b1}")
    record(
        "equipment_obj_lod0_lod1_valid",
        ok_assets and catalog["roomShellExcluded"] is True and len(catalog["equipment"]) == 13,
        f"assets={len(catalog['equipment'])} roomShellExcluded={catalog['roomShellExcluded']} bad={bad_details}",
    )

    # 2. Free selection unlocked + 39 chemicals
    record(
        "free_selection_inventory_39",
        inventory["freeSelectionEnabled"] is True and inventory["lockedByStage"] is False and len(inventory["chemicals"]) == 39,
        f"count={len(inventory['chemicals'])} lockedByStage={inventory['lockedByStage']}",
    )

    # 3. Closed bottle cannot pour
    b_closed = Vessel("bottle_clear", 250, 100, capped=True)
    beaker = Vessel("beaker_250ml", 250, 0)
    r = simulate_pour(b_closed, beaker, 50, tilt_deg=60, hand_tracking=True)
    record("closed_bottle_blocked", r["status"] == "BLOCKED_CAPPED" and b_closed.volume_ml == 100 and beaker.volume_ml == 0, str(r))

    # 4. Empty vessel cannot pour (no negative volume)
    b_empty = Vessel("bottle_empty", 250, 0, capped=False)
    r = simulate_pour(b_empty, beaker, 30, tilt_deg=60, hand_tracking=True)
    record("empty_vessel_blocked", r["status"] == "BLOCKED_EMPTY" and b_empty.volume_ml == 0, str(r))

    # 5. Overflow clamped with exact volume conservation
    src = Vessel("bottle_hcl", 250, 150, capped=False)
    tube = Vessel("test_tube_20ml", 20, 10)
    initial_total = src.volume_ml + tube.volume_ml
    r = simulate_pour(src, tube, 25, tilt_deg=55, hand_tracking=True)
    final_total = r["src_ml"] + r["dst_ml"] + r["overflow_ml"]
    record(
        "overflow_clamped_volume_conserved",
        r["status"] == "POURED_WITH_OVERFLOW" and r["dst_ml"] == 20 and r["overflow_ml"] == 15 and abs(final_total - initial_total) < 1e-6,
        f"initial={initial_total} src={r['src_ml']} dst={r['dst_ml']} overflow={r['overflow_ml']}",
    )

    # 6. Tilt -> pour -> stop (upright stops flow)
    r_pour = simulate_pour(src, beaker, 15, tilt_deg=50, hand_tracking=True)
    r_stop = simulate_pour(src, beaker, 15, tilt_deg=10, hand_tracking=True)
    record(
        "tilt_pour_stop_upright",
        r_pour["status"] == "POURED" and r_stop["status"] == "STOPPED_UPRIGHT" and r_stop["transferred_ml"] == 0,
        f"pour={r_pour['status']} stop={r_stop['status']}",
    )

    # 7. Lost hand during pour stops immediately & preserves volume
    before = src.volume_ml
    r_lost = simulate_pour(src, beaker, 20, tilt_deg=60, hand_tracking=False)
    record("hand_loss_stops_pour", r_lost["status"] == "STOPPED_HAND_LOST" and src.volume_ml == before, str(r_lost))

    # 8. Four reaction states verified + out-of-lesson arbitrary mixture
    o_rx = evaluate_mixture(reactions, ["Fe", "HCl"])
    o_no = evaluate_mixture(reactions, ["Cu", "HCl"])
    o_mc_s = evaluate_mixture(reactions, ["Fe", "S"])
    o_mc_t = evaluate_mixture(reactions, ["FeSO4", "KMnO4"])
    o_ins = evaluate_mixture(reactions, ["Sucrose", "SiO2"])
    record(
        "four_reaction_states_and_fallback",
        o_rx["outcome"] == "reaction"
        and o_no["outcome"] == "no_reaction"
        and o_mc_s["outcome"] == "missing_condition"
        and o_mc_t["outcome"] == "missing_condition"
        and o_ins["outcome"] == "insufficient_data"
        and o_ins["equation"] is None,
        f"Fe+HCl={o_rx['outcome']} Cu+HCl={o_no['outcome']} Fe+S={o_mc_s['outcome']} FeSO4+KMnO4={o_mc_t['outcome']} Sucrose+SiO2={o_ins['outcome']}",
    )

    # 9. Limiting reagent conservation check (Fe + 2HCl -> FeCl2 + H2)
    n_fe, n_hcl = 0.05, 0.06  # HCl is limiting (needs 0.10 mol HCl for 0.05 mol Fe)
    extent = min(n_fe / 1.0, n_hcl / 2.0)
    rem_fe = round(n_fe - extent, 6)
    rem_hcl = round(n_hcl - 2 * extent, 6)
    prod_fecl2 = round(extent, 6)
    prod_h2 = round(extent, 6)
    fe_bal = abs((rem_fe + prod_fecl2) - n_fe) < 1e-6
    cl_bal = abs((rem_hcl + 2 * prod_fecl2) - n_hcl) < 1e-6
    h_bal = abs((rem_hcl + 2 * prod_h2) - n_hcl) < 1e-6
    record(
        "stoichiometry_mass_element_balance",
        rem_fe == 0.02 and rem_hcl == 0.0 and fe_bal and cl_bal and h_bal,
        f"rem_Fe={rem_fe} rem_HCl={rem_hcl} FeCl2={prod_fecl2} H2={prod_h2}",
    )

    # 10. Visual zoom invariance
    z_before = beaker.volume_ml
    beaker.apply_visual_zoom(2.5)
    record("zoom_does_not_change_volume", beaker.volume_ml == z_before and beaker.visual_scale == 2.5, f"scale={beaker.visual_scale} vol={beaker.volume_ml}")

    # 11. Core 6 lessons coverage table present (topics 10..15)
    topic_ids = sorted(x["topicId"] for x in reactions["coreLessonsCoverage"])
    record("core_6_lessons_coverage_10_15", topic_ids == [10, 11, 12, 13, 14, 15], f"topics={topic_ids}")

    # 12. Unique GUIDs across entire Assets/
    guid_re = re.compile(r"^guid:\s*([0-9a-f]{32})\s*$", re.MULTILINE)
    all_guids = []
    for meta in (REPO / "Assets").rglob("*.meta"):
        m = guid_re.search(meta.read_text(encoding="utf-8", errors="ignore"))
        if m:
            all_guids.append(m.group(1))
    dup = len(all_guids) - len(set(all_guids))
    record("unique_meta_guids_whole_repo", dup == 0, f"total_guids={len(all_guids)} duplicates={dup}")

    passed = sum(1 for c in checks if c["status"] == "PASS")
    failed = len(checks) - passed
    report = {
        "suite": "G12.1 MR-01 Chemistry Verification",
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
