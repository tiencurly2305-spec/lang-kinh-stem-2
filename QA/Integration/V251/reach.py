"""V25.1 #7. Audit serialized MR01 targets and review a private, APK-bound manual ledger."""
import argparse
from collections import Counter
import csv
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "V25"))
from device import build_id, cases, installed, require

BASE = Path("Assets/External/Gemini")
SCRIPTS = BASE / "Scripts/MR01"
PREFABS = BASE / "UI_MR01/Prefabs"
MATRIX = Path(__file__).resolve().parents[2] / "Hands/MATRIX-28.csv"
FIELDS = "sha apk_sha256 case target result route observation hits_of_10 false_clicks stuck".split()


def read(path):
    return path.read_text(encoding="utf-8-sig")


def catalog(root):
    with (root / "HANDOFF/gemini/mr01.csv").open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    refs = {r["id"]: r["sha256"] for r in rows}
    require(len(rows) == len(refs) == 63 and all(re.fullmatch("[0-9a-f]{64}", h)
            for h in refs.values()), "Expected 63 unique reference IDs and valid hashes")
    source = read(root / SCRIPTS / "Mr01ScreenCatalog.cs")
    mapping = {}
    for key, target, args in re.findall(
            r'Mr01ScreenId\.(\w+),\s*new Mr01ScreenSpec\(Mr01ScreenId\.(\w+),([^)]*)\)', source):
        require(key == target and key not in mapping, "Duplicate/mismatched screen " + key)
        match = re.search(r'P\s*\+\s*"([\w.-]+\.prefab)"', args)
        disabled = bool(re.search(r'disabled:\s*true', args))
        require((key == "U04") == disabled and bool(match) != disabled, "Check " + key)
        mapping[key] = match[1] if match else "DISABLED"
    require(mapping.keys() == refs.keys() and "U04" in refs, "Spec/reference ID drift")
    return {i: f"{mapping[i]} {refs[i]}" for i in refs}


def buttons(yaml):
    """Resolve M3Button -> Unity Button -> same GameObject, using local fileIDs."""
    names, unity, wrappers = {}, {}, []
    for block in re.split(r"(?m)^--- !u!", yaml)[1:]:
        header = re.match(r"(1|114) &(-?\d+)\n", block)
        if not header:
            continue
        kind, key = header.groups()
        if kind == "1":
            name = re.search(r"(?m)^  m_Name: (.*)$", block)
            if name:
                names[key] = name[1].strip('"')
            continue
        owner = re.search(r"m_GameObject: \{fileID: (-?\d+)\}", block)
        if not owner:
            continue
        if "::UnityEngine.UI.Button\n" in block:
            unity[key] = owner[1]
        if "::CardboardXR.UI.M3Button\n" in block:
            link = re.search(r"m_Button: \{fileID: (-?\d+)\}", block)
            wrappers.append((owner[1], link[1] if link else None))
    require(all(obj in names and unity.get(link) == obj for obj, link in wrappers),
            "Unresolved M3Button reference")
    return [names[obj] for obj, _ in wrappers]


def inventory(root, screens):
    inventory = {}
    for filename in sorted({s.split()[0] for s in screens.values()} - {"DISABLED"}):
        path = root / PREFABS / filename
        targets = buttons(read(path))
        for name, count in Counter(targets).items():
            require(count == 1, "Ambiguous M3Button in " + filename + " " + name)
            inventory["UI/" + path.stem + "/" + name] = name
    require(inventory, "No serialized M3 controls resolved")
    return inventory


def bindings(root, controls):
    source = read(root / SCRIPTS / "Mr01RuntimeBinder.cs")
    calls = re.findall(r'\b(m_\w+Adapter)\.BindButton\(\s*"([^"]+)"\s*,', source)
    require(calls and len(calls) == len(re.findall(r'\.BindButton\s*\(', source)),
            "Binder changed, inspect nonliteral or missing call sites")
    names = set(controls.values())
    return calls, [(adapter, name) for adapter, name in calls if name not in names]


def scenarios(screens, controls):
    checks = {"SCREEN/" + key: value for key, value in screens.items()}
    checks.update(controls)
    for key, label in cases(MATRIX).items():
        if key[:2].isdigit():
            checks["GESTURE/" + key] = label
    for mode in ("left", "right", "left-active-both", "right-active-both"):
        for zone in ("center", "left", "right", "bottom"):
            checks[f"RAY/{mode}/{zone}"] = "10 attempts, then loss + recovery"
    for group, actions in {
        "dock": "Home Learning Practice Apps Aura Cast Settings",
        "learning": "Chemistry Biology Physics Math Geography",
        "chem": "Tools Chemicals Experiment Knowledge Search Scroll Open Pour Reset",
        "bio": "Models Tools Anatomy Knowledge Dissect Separate Assemble Reset",
        "apps": "YouTube PDF Browser",
        "cast": "Connect Share Stop QR",
        "settings": "Camera Hands Mic Speaker Optics",
        **{g: "Models Formula Simulation Exercises Parameters" for g in ("math", "physics", "geography")},
    }.items():
        for action in actions.split():
            checks[f"GROUP/{group}/{action}"] = "Reveal, invoke once, close, confirm hidden/inert"
    checks.update({
        "FLOW/menu": "One dock, children hidden and inert until opened, back/close, no stale hit",
        "FLOW/dual": "Simultaneous independent grab and release, no ownership swap",
        "FLOW/rgb": "No world pose: RGB UI still works, world actions blocked",
        "FLOW/aura": "Orb, mic, offline question, spoken answer and local command without network",
        "FLOW/chem": "Select, pour, observe reaction, reset",
        "FLOW/bio": "Select organ, separate, inspect, assemble, reset",
        "FLOW/anchor": "Move 20-30 cm and rotate 20-30 degrees, loss and recovery",
        "FLOW/cast": "Join, share, stop, rejoin without duplicate action",
    })
    return checks


def review(rows, ids, checks):
    remaining = dict(checks)
    failures = []
    for row in rows:
        key = row["case"]
        require(key in remaining and row["target"] == remaining.pop(key), "Unknown/duplicate/drift " + key)
        require((row["sha"], row["apk_sha256"]) == ids, "Wrong build " + key)
        ok = row["result"] == ("ABSENT" if key == "SCREEN/U04" else "PASS")
        ok &= bool(row["observation"].strip() and row["route"].strip())
        if key.startswith(("UI/", "GROUP/")):
            route = row["route"].split(">")
            ok &= len(route) >= 2 and all(x.strip() for x in route)
        if key.startswith("RAY/"):
            ok &= row["hits_of_10"] in ("9", "10") and row["false_clicks"] == row["stuck"] == "0"
        if not ok:
            failures.append(key)
    failures.extend(remaining)
    require(not failures, f"{len(failures)} incomplete/failed: " + ", ".join(failures[:12]))


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("mode", choices=("audit", "init", "check"))
    ap.add_argument("source", type=Path, help="Frozen pre-grouping reference checkout")
    ap.add_argument("trial", nargs="?", type=Path)
    ap.add_argument("ledger", nargs="?", type=Path)
    ap.add_argument("--adb", default="adb")
    args = ap.parse_args()
    screens = catalog(args.source)
    controls = inventory(args.source, screens)
    checks = scenarios(screens, controls)
    print(len(screens), "refs incl. disabled U04,", len(controls), "M3 controls,", len(checks), "cases")
    if args.mode == "audit":
        calls, missing = bindings(args.source, controls)
        for adapter, name in missing:
            print("UNRESOLVED", adapter, name)
        require(not missing, f"{len(missing)}/{len(calls)} targets absent from catalog prefabs")
        print("Name candidates only. Adapter assignment and runtime NOT TESTED.")
        return
    if not args.trial or not args.ledger:
        ap.error("trial folder and ledger required")
    ids = build_id(args.trial, min_version_code=26)
    if args.mode == "init":
        with args.ledger.open("x", encoding="utf-8-sig", newline="") as stream:
            writer = csv.writer(stream)
            writer.writerow(FIELDS)
            for key, value in checks.items():
                writer.writerow([*ids, key, value, "NOT RUN", "", "", "", "", ""])
        print("NOT RUN. Keep observations private.")
    else:
        with args.ledger.open(encoding="utf-8-sig", newline="") as stream:
            reader = csv.DictReader(stream)
            require(reader.fieldnames == FIELDS, "Unexpected CSV schema")
            review(reader, ids, checks)
        installed(args.adb, ids[1])
        print("Manual ledger complete, APK matches. Human review of observations still required.")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError, TypeError, AttributeError, csv.Error) as exc:
        sys.exit("FAIL " + str(exc))
