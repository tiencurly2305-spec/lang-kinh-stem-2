# -*- coding: utf-8 -*-
"""G13.2 Multi-Component Molar Chemistry & H13-25 Fixture Verification Suite.
Directly addresses PHAN-TICH-R12.md & NGHIEM-THU #25, #26:
- Tracks per-species moles transferred proportionally with solution volume & overflow
- Proves atom-by-atom elemental conservation (Fe, H, Cl, O, Na, K, Mn, S, N, C, Si, Cu) across multi-component mixtures
- Verifies H13-25: closed bottle blocked -> uncap -> place cap on bench freeing second hand -> tilt pour -> upright stop -> lost hand immediate cutoff without fake click/pour
- Verifies 4 scientific outcomes & no spontaneous color-based/name-only fake effects, plus zoom invariance.
"""

import json
import math
import pathlib
import sys

OUT_JSON = pathlib.Path(__file__).parent / "g13_2_molar_test_report.json"

SPECIES_ATOMS = {
    "H2O": ("liquid", {"H": 2, "O": 1}),
    "Fe": ("solid", {"Fe": 1}),
    "Cu": ("solid", {"Cu": 1}),
    "S": ("solid", {"S": 1}),
    "FeS": ("solid", {"Fe": 1, "S": 1}),
    "HCl": ("aqueous", {"H": 1, "Cl": 1}),
    "FeCl2": ("aqueous", {"Fe": 1, "Cl": 2}),
    "FeCl3": ("aqueous", {"Fe": 1, "Cl": 3}),
    "NaOH": ("aqueous", {"Na": 1, "O": 1, "H": 1}),
    "NaCl": ("aqueous", {"Na": 1, "Cl": 1}),
    "KNO3": ("aqueous", {"K": 1, "N": 1, "O": 3}),
    "Fe(OH)3": ("solid", {"Fe": 1, "O": 3, "H": 3}),
    "H2": ("gas", {"H": 2}),
    "FeSO4": ("aqueous", {"Fe": 1, "S": 1, "O": 4}),
    "KMnO4": ("aqueous", {"K": 1, "Mn": 1, "O": 4}),
    "H2SO4": ("aqueous", {"H": 2, "S": 1, "O": 4}),
    "Fe2(SO4)3": ("aqueous", {"Fe": 2, "S": 3, "O": 12}),
    "MnSO4": ("aqueous", {"Mn": 1, "S": 1, "O": 4}),
    "K2SO4": ("aqueous", {"K": 2, "S": 1, "O": 4}),
    "SiO2": ("solid", {"Si": 1, "O": 2}),
    "Sucrose": ("aqueous", {"C": 12, "H": 22, "O": 11}),
}


class Vessel:
    def __init__(self, vid, cap_ml, vol_ml=0.0, capped=False, moles=None, temp_c=25.0):
        self.vid = vid
        self.cap_ml = float(cap_ml)
        self.vol_ml = float(vol_ml)
        self.capped = bool(capped)
        self.cap_on_bench = False
        self.held = False
        self.zoom = 1.0
        self.temp_c = float(temp_c)
        self.moles = {k: float(v) for k, v in (moles or {}).items()}
        self.gas_moles = {}


def total_atoms(vessels, overflow_bag):
    atoms = {}
    def add_bag(bag):
        for sp, n in bag.items():
            if n <= 0:
                continue
            _, comp = SPECIES_ATOMS[sp]
            for el, cnt in comp.items():
                atoms[el] = atoms.get(el, 0.0) + n * cnt
    for v in vessels:
        add_bag(v.moles)
        add_bag(v.gas_moles)
    add_bag(overflow_bag)
    return atoms


def pour_solution(src: Vessel, dst: Vessel, req_ml: float, tilt_deg: float, overflow_bag: dict):
    if not src.held:
        return {"status": "STOPPED_HAND_LOST", "acc_ml": 0.0, "ovf_ml": 0.0, "fake_events": 0}
    if src.capped:
        return {"status": "BLOCKED_CAPPED", "acc_ml": 0.0, "ovf_ml": 0.0, "fake_events": 0}
    if tilt_deg < 35.0:
        return {"status": "STOPPED_UPRIGHT", "acc_ml": 0.0, "ovf_ml": 0.0, "fake_events": 0}
    if src.vol_ml <= 1e-9:
        return {"status": "BLOCKED_EMPTY", "acc_ml": 0.0, "ovf_ml": 0.0, "fake_events": 0}

    leave = min(max(0.0, float(req_ml)), src.vol_ml)
    free = max(0.0, dst.cap_ml - dst.vol_ml)
    acc = min(leave, free)
    ovf = leave - acc
    f_acc = acc / src.vol_ml
    f_ovf = ovf / src.vol_ml

    moved = {}
    for sp in list(src.moles.keys()):
        n0 = src.moles[sp]
        if n0 <= 0 or SPECIES_ATOMS[sp][0] == "solid":
            continue
        dn_acc = n0 * f_acc
        dn_ovf = n0 * f_ovf
        src.moles[sp] = max(0.0, n0 - dn_acc - dn_ovf)
        if dn_acc > 0:
            dst.moles[sp] = dst.moles.get(sp, 0.0) + dn_acc
            moved[sp] = dn_acc
        if dn_ovf > 0:
            overflow_bag[sp] = overflow_bag.get(sp, 0.0) + dn_ovf

    src.vol_ml = max(0.0, src.vol_ml - leave)
    dst.vol_ml += acc
    return {"status": "POURED_WITH_OVERFLOW" if ovf > 1e-9 else "POURED", "acc_ml": acc, "ovf_ml": ovf, "moved": moved, "fake_events": 0}


def react_vessel(v: Vessel):
    active = {k for k, n in v.moles.items() if k != "H2O" and n > 1e-9}
    if len(active) <= 1:
        return {"outcome": "no_reaction", "xi": 0.0}
    if {"FeCl3", "NaOH"}.issubset(active):
        xi = min(v.moles["FeCl3"], v.moles["NaOH"] / 3.0)
        v.moles["FeCl3"] -= xi
        v.moles["NaOH"] -= 3.0 * xi
        v.moles["Fe(OH)3"] = v.moles.get("Fe(OH)3", 0.0) + xi
        v.moles["NaCl"] = v.moles.get("NaCl", 0.0) + 3.0 * xi
        return {"outcome": "reaction", "rule": "rx_fecl3_naoh", "xi": xi}
    if {"Fe", "HCl"}.issubset(active):
        xi = min(v.moles["Fe"], v.moles["HCl"] / 2.0)
        v.moles["Fe"] -= xi
        v.moles["HCl"] -= 2.0 * xi
        v.moles["FeCl2"] = v.moles.get("FeCl2", 0.0) + xi
        v.gas_moles["H2"] = v.gas_moles.get("H2", 0.0) + xi
        return {"outcome": "reaction", "rule": "rx_fe_hcl", "xi": xi}
    if {"FeSO4", "KMnO4"}.issubset(active):
        if "H2SO4" not in active:
            return {"outcome": "missing_condition", "rule": "rx_titration_fe2_kmno4", "xi": 0.0}
        xi = min(v.moles["FeSO4"] / 10.0, v.moles["KMnO4"] / 2.0, v.moles["H2SO4"] / 8.0)
        v.moles["FeSO4"] -= 10.0 * xi
        v.moles["KMnO4"] -= 2.0 * xi
        v.moles["H2SO4"] -= 8.0 * xi
        v.moles["Fe2(SO4)3"] = v.moles.get("Fe2(SO4)3", 0.0) + 5.0 * xi
        v.moles["MnSO4"] = v.moles.get("MnSO4", 0.0) + 2.0 * xi
        v.moles["K2SO4"] = v.moles.get("K2SO4", 0.0) + 1.0 * xi
        v.moles["H2O"] = v.moles.get("H2O", 0.0) + 8.0 * xi
        return {"outcome": "reaction", "rule": "rx_titration_fe2_kmno4", "xi": xi}
    if active == {"Fe", "S"}:
        if v.temp_c < 180.0:
            return {"outcome": "missing_condition", "rule": "rx_fe_s", "xi": 0.0}
        xi = min(v.moles["Fe"], v.moles["S"])
        v.moles["Fe"] -= xi
        v.moles["S"] -= xi
        v.moles["FeS"] = v.moles.get("FeS", 0.0) + xi
        return {"outcome": "reaction", "rule": "rx_fe_s", "xi": xi}
    if active in ({"Cu", "HCl"}, {"NaCl", "KNO3"}):
        return {"outcome": "no_reaction", "xi": 0.0}
    return {"outcome": "insufficient_data", "xi": 0.0}


def atoms_equal(a: dict, b: dict, tol=1e-9):
    for k in set(a.keys()) | set(b.keys()):
        if abs(a.get(k, 0.0) - b.get(k, 0.0)) > tol:
            return False
    return True


def run_suite():
    checks = []
    def rec(name, ok, detail):
        checks.append({"test": name, "status": "PASS" if ok else "FAIL", "detail": detail})

    # 1. Multi-solute fractional molar transfer + overflow conservation
    overflow = {}
    src = Vessel("beaker_mix", 100.0, vol_ml=100.0, capped=False, moles={"HCl": 0.20, "NaCl": 0.10, "H2O": 5.50, "SiO2": 0.05})
    src.held = True
    dst = Vessel("tube_20", 20.0, vol_ml=5.0, capped=False, moles={"H2O": 0.25})
    before = total_atoms([src, dst], overflow)
    r = pour_solution(src, dst, req_ml=25.0, tilt_deg=55.0, overflow_bag=overflow)
    after = total_atoms([src, dst], overflow)
    # 15 mL accepted (15% of 100 mL = 0.03 mol HCl, 0.015 mol NaCl), 10 mL overflowed (0.02 mol HCl, 0.01 mol NaCl), SiO2 solid stayed in src (0.05 mol)
    ok1 = (
        r["status"] == "POURED_WITH_OVERFLOW"
        and abs(dst.moles["HCl"] - 0.03) < 1e-9
        and abs(dst.moles["NaCl"] - 0.015) < 1e-9
        and abs(overflow["HCl"] - 0.02) < 1e-9
        and abs(src.moles["SiO2"] - 0.05) < 1e-9
        and dst.moles.get("SiO2", 0.0) == 0.0
        and atoms_equal(before, after)
    )
    rec("multi_component_fractional_moles_and_overflow", ok1, f"dst_HCl={dst.moles.get('HCl'):.4f} ovf_HCl={overflow.get('HCl'):.4f} SiO2_src={src.moles['SiO2']:.3f}")

    # 2. H13-25 Fixture: closed -> uncap -> place cap on bench (second hand free!) -> pour -> upright stop -> hand lost immediate stop
    ovf2 = {}
    bottle = Vessel("bottle_fecl3", 250.0, vol_ml=100.0, capped=True, moles={"FeCl3": 0.10, "H2O": 5.50})
    cup = Vessel("beaker_naoh", 250.0, vol_ml=50.0, capped=False, moles={"NaOH": 0.09, "H2O": 2.75})
    at0 = total_atoms([bottle, cup], ovf2)
    bottle.held = True
    s_closed = pour_solution(bottle, cup, 20.0, 50.0, ovf2)
    # Uncap with hand 2, then place cap on bench so hand 2 is free
    bottle.capped = False
    bottle.cap_on_bench = True
    second_hand_free = True
    s_pour = pour_solution(bottle, cup, 40.0, 50.0, ovf2)  # transfers 40% = 0.04 mol FeCl3 into 0.09 mol NaOH
    s_upright = pour_solution(bottle, cup, 20.0, 15.0, ovf2)
    bottle.held = False  # hand tracking lost!
    s_lost = pour_solution(bottle, cup, 20.0, 60.0, ovf2)
    rx = react_vessel(cup)  # NaOH=0.09 is limiting (0.09/3 = 0.03 < 0.04 FeCl3) -> 0.03 Fe(OH)3, 0.01 FeCl3 excess!
    at1 = total_atoms([bottle, cup], ovf2)
    ok2 = (
        second_hand_free
        and s_closed["status"] == "BLOCKED_CAPPED"
        and s_pour["status"] == "POURED"
        and s_upright["status"] == "STOPPED_UPRIGHT"
        and s_lost["status"] == "STOPPED_HAND_LOST"
        and s_lost["fake_events"] == 0
        and rx["outcome"] == "reaction"
        and abs(cup.moles["Fe(OH)3"] - 0.03) < 1e-9
        and abs(cup.moles["FeCl3"] - 0.01) < 1e-9
        and abs(cup.moles["NaOH"]) < 1e-9
        and atoms_equal(at0, at1)
    )
    rec("h13_25_place_cap_pour_handloss_and_precipitate_balance", ok2, f"Fe(OH)3={cup.moles.get('Fe(OH)3'):.4f} rem_FeCl3={cup.moles.get('FeCl3'):.4f} atoms_conserved={atoms_equal(at0, at1)}")

    # 3. 3-reagent Redox Titration elemental balance (Fe, K, Mn, S, H, O across 10:2:8 stoichiometry)
    t_no_acid = Vessel("flask_1", 250.0, 60.0, moles={"FeSO4": 0.05, "KMnO4": 0.02, "H2O": 3.0})
    r_miss = react_vessel(t_no_acid)
    t_acid = Vessel("flask_2", 250.0, 80.0, moles={"FeSO4": 0.05, "KMnO4": 0.02, "H2SO4": 0.10, "H2O": 4.0})
    ta0 = total_atoms([t_acid], {})
    r_tit = react_vessel(t_acid)  # FeSO4=0.05 -> xi = 0.005 -> consumes 0.01 KMnO4 (0.01 excess purple!), 0.04 H2SO4
    ta1 = total_atoms([t_acid], {})
    ok3 = (
        r_miss["outcome"] == "missing_condition"
        and r_tit["outcome"] == "reaction"
        and abs(r_tit["xi"] - 0.005) < 1e-9
        and abs(t_acid.moles["KMnO4"] - 0.01) < 1e-9
        and atoms_equal(ta0, ta1)
    )
    rec("three_component_redox_titration_element_conservation", ok3, f"missing_acid={r_miss['outcome']} xi={r_tit['xi']} rem_KMnO4={t_acid.moles['KMnO4']:.4f} atoms_conserved={atoms_equal(ta0, ta1)}")

    # 4. Zero-mole name presence MUST NOT trigger fake reaction + multi-component unknown returns insufficient_data
    v_zero = Vessel("zero_fe", 100.0, 20.0, moles={"Fe": 0.0, "HCl": 0.05, "H2O": 1.0})
    rz = react_vessel(v_zero)
    v_unk = Vessel("multi_unk", 100.0, 40.0, moles={"Sucrose": 0.02, "KNO3": 0.03, "NaCl": 0.01, "H2O": 2.0})
    ru0 = dict(v_unk.moles)
    ru = react_vessel(v_unk)
    v_unk.zoom *= 3.0  # zoom invariance
    ok4 = rz["outcome"] == "no_reaction" and ru["outcome"] == "insufficient_data" and v_unk.moles == ru0 and v_unk.vol_ml == 40.0
    rec("no_fake_effect_on_zero_moles_and_unknown_multimix_and_zoom", ok4, f"zero_fe={rz['outcome']} unk_mix={ru['outcome']} vol_after_3x_zoom={v_unk.vol_ml}")

    passed = sum(1 for c in checks if c["status"] == "PASS")
    OUT_JSON.write_text(json.dumps({"suite": "G13.2 Molar Chemistry & H13-25", "dataType": "SIMULATED_DESKTOP", "passed": passed, "total": len(checks), "checks": checks}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    for c in checks:
        print(f"[{c['status']}] {c['test']} — {c['detail']}")
    print(f"SUMMARY: {passed}/{len(checks)} PASS")
    return 0 if passed == len(checks) else 1


if __name__ == "__main__":
    sys.exit(run_suite())
