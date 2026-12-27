"""Static Grap V25 regression check (#5/#7/#19). Does not invoke Unity or change prefabs."""
import argparse
import collections
import hashlib
import json
from pathlib import Path
import re
import sys

BASE = Path("Assets/External/Grap")
FLASK = "chem.volumetric_flask_250ml_separable"
HEART = "bio.hra_heart_4chamber_separable"
SOURCES = {FLASK: "Chemistry/Models/volumetric_flask_250ml_separable_lod0.obj",
           HEART: "Biology/Models/hra_heart_4chamber_separable_lod0.obj"}
ANCHORS = ("GrabPointLeft", "GrabPointRight", "TwoHandAnchor", "SocketBase", "InteractTipTop")


def field(text, name):
    matches = re.findall(r"(?m)^  m_" + name + r":[ \t]*(.*)$", text)
    if len(matches) != 1:
        raise ValueError("missing or ambiguous " + name)
    return matches[0].strip().strip('"')


def validate(row, source, script_guid):
    errors = []
    def check(ok, reason):
        if not ok:
            errors.append(reason)

    components = [c for c in re.split(r"(?m)^--- ", source)
                  if c.startswith("!u!114 ") and "guid: " + script_guid + "," in c]
    if len(components) != 1:
        return ["expected one GrapInteractiveModel component"]
    model = components[0]
    check(field(model, "ModelId") == row["modelId"], "model ID mismatch")
    check(field(model, "Subject") == row["subject"], "subject mismatch")
    check(field(model, "Script") == "{fileID: 11500000, guid: " + script_guid + ", type: 3}", "script GUID")
    check("Rigidbody:" in source and re.search(r"(?ms)^BoxCollider:\n(?:(?!^---).)*?^  m_IsTrigger: 0$", source),
          "missing body or solid box")
    transforms = set(re.findall(r"(?m)^--- !u!(?:4|224) &(-?\d+)\b", source))
    anchors = ANCHORS + (("TabletopSurface",) if row["role"] == "LabBench" else ())
    refs = []
    for key in anchors:
        match = re.fullmatch(r"\{fileID: (-?\d+)\}", field(model, key))
        check(match and match[1] in transforms, "unresolved " + key)
        if match:
            refs.append(match[1])
    check(len(refs) == len(set(refs)), "duplicate anchor")
    cap = field(model, "CapPartName")
    mode = int(field(model, "DissectionMode"))
    role = int(field(model, "Role"))
    check(cap == row["capPartName"], "cap mismatch")
    check(row["supportsFreeFormMeshCutting"] is False, "unexpected free-form cutting claim")
    check((mode, row["dissectionMode"]) in {(0, "None"), (1, "PredefinedRegionSeparation")},
          "dissection mode mismatch")
    if row["modelId"] == FLASK:
        check(bool(cap) and role == 3 and row["role"] == "VesselWithCap" and row["subPartCount"] > 1,
              "no detachable stopper binding")
    if row["modelId"] == HEART:
        check(mode == 1 and role == 6 and row["role"] == "SeparableOrgan" and row["subPartCount"] > 1,
              "no predefined heart regions")
    return errors


def audit(root):
    grap = root / BASE
    rows = json.loads((grap / "Manifests/grap-scene-bindings-v25.json").read_bytes())["prefabs"]
    meta = (grap / "Scripts/GrapInteractiveModel.cs.meta").read_text("utf-8-sig")
    guid = re.search(r"(?m)^guid: ([0-9a-f]{32})$", meta)
    if not guid:
        raise ValueError("script meta missing GUID")
    models = json.loads((root / "DESIGN-SYSTEM/models.json").read_bytes())
    errors = []
    by_id = {r["modelId"]: r for r in rows}
    seen = {r["prefabPath"] for r in rows}
    actual = {p.relative_to(root).as_posix() for p in grap.glob("*/Prefabs/*.prefab")}
    if len(by_id) != len(rows) or len(rows) < 64 or len(seen) != len(rows) or seen != actual:
        errors.append("incomplete, duplicate or stale prefab inventory")
    print("bindings", len(rows), "subPartCount distribution", dict(collections.Counter(
        r["subPartCount"] for r in rows)))
    for row in rows:
        if row["prefabPath"] not in actual:
            continue
        source = (root / row["prefabPath"]).read_text("utf-8-sig")
        try:
            failures = validate(row, source, guid[1])
        except ValueError as error:
            failures = [str(error)]
        errors.extend(row["modelId"] + " : " + s for s in failures)
    for mid, name in SOURCES.items():
        path = BASE / name
        data = (root / path).read_bytes()
        if hashlib.sha256(data).hexdigest() != models[path.as_posix()]:
            errors.append("inventory hash mismatch " + name)
        names = [s.strip() for s in re.findall(rb"(?m)^o (.+)$", data)]
        print(mid, "OBJ objects", len(names), "binding parts", by_id[mid]["subPartCount"])
        if len(set(names)) < 2:
            errors.append("check multi-object source " + name)
    for error in errors:
        print("FAIL", error)
    print("Static errors", len(errors), "Unity + HONOR NOT RUN")
    return int(bool(errors))


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("project", type=Path)
    sys.exit(audit(cli.parse_args().project))
