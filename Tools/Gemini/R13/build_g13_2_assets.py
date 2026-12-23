# -*- coding: utf-8 -*-
"""
G13.2 Chemistry MR Asset & Real PubChem/PolyHaven Pipeline.
- Stages CC0 Poly Haven lab props (industrial_storage_cart, pliers) into Assets/External/Gemini/ChemistryMR/CC0_PolyHaven/
- Archives real NCBI PubChem 3D SDF molecular conformers into Tools/Gemini/R13/Originals_PubChem_SDF/
- Converts PubChem 3D SDF molecules + N2 triple bond + NaCl FCC ionic lattice into 1:1m tabletop LOD0 & LOD1 OBJs
- Generates 11 open-space MR Chemistry instruments (balance, graduated cylinder, volumetric flask+stopper,
  burette+stand, alcohol lamp+cap, wooden tube clamp, digital pH meter, wash bottle, safety goggles) LOD0 & LOD1 OBJs
- Generates 3 molar-state phenomenon meshes (liquid column, gas effervescence bubbles, settled precipitate layer)
- Writes chemistry-g13-2-manifest.json with SHA-256, polygon counts, licenses, and integration notes.
"""
import hashlib
import json
import math
import shutil
from pathlib import Path

REPO = Path(r"c:\Users\Tien\Documents\Lang-Kinh-STEM\01-Unity\STEM-Collaboration\Gemini")
SCRATCH_DL = Path(r"C:\Users\Tien\.gemini\antigravity\brain\9dbe87b7-d42a-4f32-9816-d54c7e3e0b28\scratch\g13_downloads_chem_phys")
CHEM_DIR = REPO / "Assets" / "External" / "Gemini" / "ChemistryMR"
MOD_DIR = CHEM_DIR / "Models_G13_2"
CC0_DIR = CHEM_DIR / "CC0_PolyHaven_G13_2"
DATA_DIR = CHEM_DIR / "Data"
ORIG_SDF_DIR = REPO / "Tools" / "Gemini" / "R13" / "Originals_PubChem_SDF"


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


class MeshBuilder:
    def __init__(self):
        self.verts = []
        self.tris = []  # (group, i0, i1, i2) 0-based

    def add_v(self, x, y, z):
        self.verts.append((float(x), float(y), float(z)))
        return len(self.verts) - 1

    def add_tri(self, g, a, b, c):
        self.tris.append((g, a, b, c))

    def add_quad(self, g, a, b, c, d):
        self.tris.append((g, a, b, c))
        self.tris.append((g, a, c, d))

    def add_box(self, g, cx, cy, cz, sx, sy, sz):
        hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5
        pts = [
            (cx - hx, cy - hy, cz - hz), (cx + hx, cy - hy, cz - hz),
            (cx + hx, cy + hy, cz - hz), (cx - hx, cy + hy, cz - hz),
            (cx - hx, cy - hy, cz + hz), (cx + hx, cy - hy, cz + hz),
            (cx + hx, cy + hy, cz + hz), (cx - hx, cy + hy, cz + hz),
        ]
        idx = [self.add_v(*p) for p in pts]
        faces = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (2, 3, 7, 6), (0, 4, 7, 3), (1, 2, 6, 5)]
        for f in faces:
            self.add_quad(g, idx[f[0]], idx[f[1]], idx[f[2]], idx[f[3]])

    def add_lathe(self, g, profile_ry, segs=20, cx=0.0, cz=0.0, cap_bottom=True, cap_top=False):
        rings = []
        for r, y in profile_ry:
            ring = []
            for s in range(segs):
                ang = 2.0 * math.pi * s / segs
                ring.append(self.add_v(cx + r * math.cos(ang), y, cz + r * math.sin(ang)))
            rings.append(ring)
        for ri in range(len(rings) - 1):
            r0, r1 = rings[ri], rings[ri + 1]
            for s in range(segs):
                sn = (s + 1) % segs
                self.add_quad(g, r0[s], r0[sn], r1[sn], r1[s])
        if cap_bottom and profile_ry[0][0] > 1e-5:
            c0 = self.add_v(cx, profile_ry[0][1], cz)
            for s in range(segs):
                sn = (s + 1) % segs
                self.add_tri(g, c0, rings[0][sn], rings[0][s])
        if cap_top and profile_ry[-1][0] > 1e-5:
            ct = self.add_v(cx, profile_ry[-1][1], cz)
            for s in range(segs):
                sn = (s + 1) % segs
                self.add_tri(g, ct, rings[-1][s], rings[-1][sn])

    def add_sphere(self, g, cx, cy, cz, radius, lat=10, lon=16):
        top = self.add_v(cx, cy + radius, cz)
        bot = self.add_v(cx, cy - radius, cz)
        rings = []
        for i in range(1, lat):
            phi = math.pi * i / lat
            y = cy + radius * math.cos(phi)
            rr = radius * math.sin(phi)
            ring = []
            for j in range(lon):
                th = 2.0 * math.pi * j / lon
                ring.append(self.add_v(cx + rr * math.cos(th), y, cz + rr * math.sin(th)))
            rings.append(ring)
        for j in range(lon):
            jn = (j + 1) % lon
            self.add_tri(g, top, rings[0][jn], rings[0][j])
            self.add_tri(g, bot, rings[-1][j], rings[-1][jn])
        for i in range(len(rings) - 1):
            for j in range(lon):
                jn = (j + 1) % lon
                self.add_quad(g, rings[i][j], rings[i][jn], rings[i + 1][jn], rings[i + 1][j])

    def add_rod_between(self, g, p0, p1, radius, segs=10):
        dx, dy, dz = p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2]
        length = math.sqrt(dx * dx + dy * dy + dz * dz)
        if length < 1e-6:
            return
        ux, uy, uz = dx / length, dy / length, dz / length
        # orthonormal basis
        if abs(uy) < 0.9:
            ax, ay, az = 0.0, 1.0, 0.0
        else:
            ax, ay, az = 1.0, 0.0, 0.0
        vx = uy * az - uz * ay
        vy = uz * ax - ux * az
        vz = ux * ay - uy * ax
        vl = math.sqrt(vx * vx + vy * vy + vz * vz)
        vx, vy, vz = vx / vl, vy / vl, vz / vl
        wx = uy * vz - uz * vy
        wy = uz * vx - ux * vz
        wz = ux * vy - uy * vx
        r0, r1 = [], []
        for s in range(segs):
            ang = 2.0 * math.pi * s / segs
            ca, sa = math.cos(ang) * radius, math.sin(ang) * radius
            ox, oy, oz = vx * ca + wx * sa, vy * ca + wy * sa, vz * ca + wz * sa
            r0.append(self.add_v(p0[0] + ox, p0[1] + oy, p0[2] + oz))
            r1.append(self.add_v(p1[0] + ox, p1[1] + oy, p1[2] + oz))
        for s in range(segs):
            sn = (s + 1) % segs
            self.add_quad(g, r0[s], r0[sn], r1[sn], r1[s])

    def save_obj(self, path: Path):
        lines = [f"# Lang Kinh STEM 2.0 G13.2 - {path.name}"]
        for x, y, z in self.verts:
            lines.append(f"v {x:.5f} {y:.5f} {z:.5f}")
        cur_g = None
        for g, a, b, c in self.tris:
            if g != cur_g:
                lines.append(f"o {g}")
                lines.append(f"g {g}")
                cur_g = g
            lines.append(f"f {a + 1} {b + 1} {c + 1}")
        path.write_text("\n".join(lines) + "\n", encoding="utf-8")
        return len(self.verts), len(self.tris)


def parse_sdf(sdf_text: str):
    lines = sdf_text.splitlines()
    if len(lines) < 5:
        return [], []
    counts = lines[3]
    natoms = int(counts[0:3].strip())
    nbonds = int(counts[3:6].strip())
    atoms = []
    for i in range(4, 4 + natoms):
        parts = lines[i].split()
        x, y, z = float(parts[0]), float(parts[1]), float(parts[2])
        elem = parts[3]
        atoms.append((elem, x, y, z))
    bonds = []
    for i in range(4 + natoms, 4 + natoms + nbonds):
        line = lines[i]
        a1 = int(line[0:3].strip()) - 1
        a2 = int(line[3:6].strip()) - 1
        order = int(line[6:9].strip())
        bonds.append((a1, a2, order))
    return atoms, bonds


def build_molecule_from_atoms(atoms, bonds, scale_m_per_angstrom=0.055, hi=True):
    mb = MeshBuilder()
    if not atoms:
        return mb
    cx = sum(a[1] for a in atoms) / len(atoms)
    cy = sum(a[2] for a in atoms) / len(atoms)
    cz = sum(a[3] for a in atoms) / len(atoms)
    min_y = min((a[2] - cy) * scale_m_per_angstrom for a in atoms)
    y_lift = -min_y + 0.045
    radii = {"H": 0.017, "C": 0.028, "N": 0.027, "O": 0.026, "Cl": 0.033, "Na": 0.031}
    lat, lon, rsegs = (10, 16, 10) if hi else (6, 10, 6)

    pts = []
    for idx, (el, x, y, z) in enumerate(atoms):
        px = (x - cx) * scale_m_per_angstrom
        py = (y - cy) * scale_m_per_angstrom + y_lift
        pz = (z - cz) * scale_m_per_angstrom
        pts.append((px, py, pz))
        mb.add_sphere(f"Atom_{el}_{idx}", px, py, pz, radii.get(el, 0.026), lat=lat, lon=lon)

    for bidx, (a1, a2, order) in enumerate(bonds):
        p0, p1 = pts[a1], pts[a2]
        if order <= 1 or order == 4:
            mb.add_rod_between("Bond_Single", p0, p1, 0.0065 if order == 1 else 0.008, segs=rsegs)
        elif order == 2:
            for off in (-0.007, 0.007):
                mb.add_rod_between("Bond_Double", (p0[0], p0[1] + off, p0[2]), (p1[0], p1[1] + off, p1[2]), 0.0048, segs=rsegs)
        elif order >= 3:
            for off in (-0.009, 0.0, 0.009):
                mb.add_rod_between("Bond_Triple", (p0[0], p0[1] + off, p0[2]), (p1[0], p1[1] + off, p1[2]), 0.0042, segs=rsegs)
    return mb


def build_instrument_objs():
    out = []

    def emit(asset_id, title_vi, fn_builder):
        for lod, hi in (("lod0", True), ("lod1", False)):
            mb = fn_builder(hi)
            p = MOD_DIR / f"{asset_id}_{lod}.obj"
            v, t = mb.save_obj(p)
            out.append((asset_id, title_vi, lod, p, v, t))

    # 1. Digital Analytical Balance 0.01g
    def fn_balance(hi):
        s = 24 if hi else 12
        mb = MeshBuilder()
        mb.add_box("Balance_Base", 0.0, 0.022, 0.0, 0.19, 0.044, 0.23)
        mb.add_box("Balance_DisplayPanel", 0.0, 0.036, -0.088, 0.14, 0.022, 0.042)
        mb.add_lathe("Balance_Stem", [(0.016, 0.044), (0.016, 0.058)], segs=s, cap_bottom=False, cap_top=True)
        mb.add_lathe("Balance_WeighPan", [(0.068, 0.058), (0.072, 0.063), (0.066, 0.063), (0.064, 0.060)], segs=s, cap_bottom=True, cap_top=True)
        if hi:
            # Draft shield glass rim
            mb.add_box("Balance_TareBtn", 0.048, 0.047, -0.092, 0.024, 0.006, 0.016)
            mb.add_box("Balance_ZeroBtn", -0.048, 0.047, -0.092, 0.024, 0.006, 0.016)
        return mb
    emit("digital_balance_01g", "Cân điện tử phân tích 0.01 g", fn_balance)

    # 2. Graduated Cylinder 100 mL
    def fn_cylinder(hi):
        s = 26 if hi else 12
        mb = MeshBuilder()
        prof = [(0.038, 0.0), (0.038, 0.008), (0.019, 0.014), (0.019, 0.235), (0.021, 0.242), (0.017, 0.242), (0.017, 0.016)]
        mb.add_lathe("GradCylinder_Glass", prof, segs=s, cap_bottom=True, cap_top=False)
        return mb
    emit("graduated_cylinder_100ml", "Ống đong chia vạch 100 mL", fn_cylinder)

    # 3. Volumetric Flask 250 mL + Stopper (separate parts for 2-hand open/close!)
    def fn_vflask(hi):
        s = 28 if hi else 14
        mb = MeshBuilder()
        prof = [
            (0.036, 0.0), (0.048, 0.020), (0.052, 0.048), (0.038, 0.082),
            (0.012, 0.115), (0.012, 0.215), (0.015, 0.222), (0.010, 0.222), (0.010, 0.115), (0.034, 0.048), (0.030, 0.008)
        ]
        mb.add_lathe("VolumetricFlask_Body", prof, segs=s, cap_bottom=True, cap_top=False)
        return mb
    emit("volumetric_flask_250ml", "Bình định mức 250 mL (thân)", fn_vflask)

    def fn_vstopper(hi):
        s = 20 if hi else 10
        mb = MeshBuilder()
        prof = [(0.0085, 0.0), (0.0105, 0.022), (0.018, 0.025), (0.018, 0.034)]
        mb.add_lathe("VolumetricFlask_Stopper", prof, segs=s, cap_bottom=True, cap_top=True)
        return mb
    emit("volumetric_stopper", "Nút nhám bình định mức 250 mL (rời)", fn_vstopper)

    # 4. Burette + Retort Stand Assembly
    def fn_burette(hi):
        s = 20 if hi else 10
        mb = MeshBuilder()
        mb.add_box("RetortStand_Base", 0.0, 0.009, 0.0, 0.16, 0.018, 0.22)
        mb.add_lathe("RetortStand_Rod", [(0.006, 0.018), (0.006, 0.56)], segs=s, cx=-0.055, cz=-0.06, cap_top=True)
        mb.add_box("Burette_ClampArm", -0.025, 0.36, -0.03, 0.075, 0.016, 0.065)
        mb.add_lathe("Burette_GlassTube", [(0.0025, 0.11), (0.0075, 0.145), (0.0075, 0.52), (0.009, 0.525)], segs=s, cx=0.01, cz=0.0, cap_bottom=True, cap_top=False)
        mb.add_box("Burette_StopcockValve", 0.01, 0.138, 0.0, 0.036, 0.010, 0.012)
        return mb
    emit("burette_stand_assembly", "Buret chuẩn độ & Giá sắt thí nghiệm", fn_burette)

    # 5. Alcohol Lamp Body + Removable Snuffer Cap
    def fn_alclamp(hi):
        s = 24 if hi else 12
        mb = MeshBuilder()
        prof = [(0.036, 0.0), (0.044, 0.025), (0.040, 0.058), (0.015, 0.074), (0.015, 0.088)]
        mb.add_lathe("AlcoholLamp_GlassBody", prof, segs=s, cap_bottom=True, cap_top=True)
        mb.add_lathe("AlcoholLamp_Wick", [(0.0035, 0.088), (0.0030, 0.105)], segs=max(8, s // 2), cap_top=True)
        return mb
    emit("alcohol_lamp_body", "Đèn cồn thủy tinh (thân & bấc)", fn_alclamp)

    def fn_alccap(hi):
        s = 20 if hi else 10
        mb = MeshBuilder()
        prof = [(0.018, 0.0), (0.017, 0.028), (0.007, 0.038)]
        mb.add_lathe("AlcoholLamp_Cap", prof, segs=s, cap_bottom=False, cap_top=True)
        return mb
    emit("alcohol_lamp_cap", "Nắp chụp dập lửa đèn cồn (rời)", fn_alccap)

    # 6. Wooden Test Tube Clamp
    def fn_clamp(hi):
        mb = MeshBuilder()
        mb.add_box("Clamp_UpperArm", 0.0, 0.014, 0.0, 0.18, 0.011, 0.014)
        mb.add_box("Clamp_LowerArm", -0.02, 0.004, 0.0, 0.14, 0.010, 0.014)
        if hi:
            mb.add_box("Clamp_SpringClip", 0.01, 0.009, 0.0, 0.025, 0.018, 0.016)
        return mb
    emit("test_tube_clamp_wooden", "Kẹp gỗ ống nghiệm hai nhánh", fn_clamp)

    # 7. Digital pH & Temperature Meter Probe
    def fn_phmeter(hi):
        s = 16 if hi else 8
        mb = MeshBuilder()
        mb.add_box("PhMeter_HandheldBody", 0.0, 0.115, 0.0, 0.042, 0.095, 0.022)
        mb.add_lathe("PhMeter_ElectrodeProbe", [(0.0045, 0.0), (0.006, 0.012), (0.006, 0.068)], segs=s, cap_bottom=True, cap_top=True)
        return mb
    emit("ph_meter_digital", "Máy đo pH & nhiệt độ dung dịch ảo", fn_phmeter)

    # 8. Distilled Water Wash Bottle
    def fn_wash(hi):
        s = 22 if hi else 12
        mb = MeshBuilder()
        prof = [(0.033, 0.0), (0.035, 0.125), (0.014, 0.148), (0.014, 0.165)]
        mb.add_lathe("WashBottle_Body", prof, segs=s, cap_bottom=True, cap_top=True)
        mb.add_rod_between("WashBottle_NozzleUp", (0.0, 0.165, 0.0), (0.018, 0.205, 0.0), 0.003, segs=max(6, s // 2))
        mb.add_rod_between("WashBottle_NozzleTip", (0.018, 0.205, 0.0), (0.052, 0.188, 0.0), 0.0022, segs=max(6, s // 2))
        return mb
    emit("wash_bottle_distilled", "Bình tia nước cất H2O", fn_wash)

    # 9. Lab Safety Goggles
    def fn_goggles(hi):
        mb = MeshBuilder()
        mb.add_box("Goggles_FrontLens", 0.0, 0.026, 0.035, 0.148, 0.048, 0.008)
        mb.add_box("Goggles_TopFrame", 0.0, 0.050, 0.025, 0.152, 0.008, 0.028)
        mb.add_box("Goggles_LeftArm", -0.074, 0.030, -0.035, 0.006, 0.012, 0.135)
        mb.add_box("Goggles_RightArm", 0.074, 0.030, -0.035, 0.006, 0.012, 0.135)
        return mb
    emit("safety_goggles_lab", "Kính bảo hộ thí nghiệm Hóa học", fn_goggles)

    # 10. Molar Visual State Sub-Meshes (Liquid Column, Gas Bubbles, Settled Precipitate)
    def fn_liq(hi):
        s = 24 if hi else 12
        mb = MeshBuilder()
        mb.add_lathe("State_LiquidColumn", [(0.031, 0.0), (0.031, 0.095)], segs=s, cap_bottom=True, cap_top=True)
        return mb
    emit("chem_state_liquid_column", "Cột chất lỏng biến thiên theo thể tích & nồng độ mol", fn_liq)

    def fn_bubbles(hi):
        mb = MeshBuilder()
        coords = [
            (0.0, 0.018, 0.0, 0.0032), (-0.011, 0.032, 0.008, 0.0028), (0.012, 0.045, -0.007, 0.0035),
            (-0.006, 0.058, -0.010, 0.0030), (0.009, 0.072, 0.009, 0.0038), (0.0, 0.084, -0.003, 0.0042),
        ]
        if hi:
            coords += [(0.015, 0.026, 0.005, 0.0025), (-0.014, 0.066, 0.004, 0.0031), (0.005, 0.052, 0.014, 0.0027)]
        for idx, (x, y, z, r) in enumerate(coords):
            mb.add_sphere(f"GasBubble_{idx}", x, y, z, r, lat=8 if hi else 5, lon=12 if hi else 8)
        return mb
    emit("chem_state_gas_bubbles", " Cột bọt khí thoát ra khi xi > 0 mol", fn_bubbles)

    def fn_precip(hi):
        s = 22 if hi else 12
        mb = MeshBuilder()
        prof = [(0.029, 0.0), (0.030, 0.012), (0.024, 0.018)]
        mb.add_lathe("State_PrecipitateLayer", prof, segs=s, cap_bottom=True, cap_top=True)
        return mb
    emit("chem_state_precipitate_layer", "Lớp kết tủa lắng đáy bình khi n_solid > 0 mol", fn_precip)

    return out


def main():
    for d in (MOD_DIR, CC0_DIR, DATA_DIR, ORIG_SDF_DIR):
        d.mkdir(parents=True, exist_ok=True)

    manifest = {
        "checkpoint": "G13.2",
        "module": "ChemistryMR_MolarEngine_Tools_Molecules",
        "open_space_mr": True,
        "closed_room_geometry": False,
        "real_downloaded_assets": [],
        "molecular_models": [],
        "lab_instruments_and_states": [],
    }

    # 1. Stage Poly Haven CC0 Chemistry Props
    for aid in ("industrial_storage_cart", "pliers"):
        src_dir = SCRATCH_DL / "polyhaven" / aid
        if src_dir.exists():
            dst_dir = CC0_DIR / aid
            if dst_dir.exists():
                shutil.rmtree(dst_dir)
            shutil.copytree(src_dir, dst_dir)
            fbxs = list(dst_dir.glob("*.fbx"))
            if fbxs:
                f = fbxs[0]
                manifest["real_downloaded_assets"].append({
                    "id": aid,
                    "source_url": f"https://polyhaven.com/a/{aid}",
                    "license": "CC0 1.0 Universal (Public Domain)",
                    "attribution": "Poly Haven (CC0 1.0 - No attribution required, recorded in manifest)",
                    "unity_path": f.relative_to(REPO).as_posix(),
                    "bytes": f.stat().st_size,
                    "sha256": sha256_file(f),
                })

    # 2. Archive PubChem 3D SDFs & Convert to LOD0/LOD1 Tabletop Ball-and-Stick OBJs
    sdf_src = SCRATCH_DL / "pubchem_sdf"
    if sdf_src.exists():
        for sdf_file in sorted(sdf_src.glob("*.sdf")):
            archived = ORIG_SDF_DIR / sdf_file.name
            shutil.copy2(sdf_file, archived)
            atoms, bonds = parse_sdf(archived.read_text(encoding="utf-8", errors="replace"))
            stem = sdf_file.stem.lower()  # cid_962_h2o_water_3d
            for lod, hi in (("lod0", True), ("lod1", False)):
                mb = build_molecule_from_atoms(atoms, bonds, scale_m_per_angstrom=0.050, hi=hi)
                out_obj = MOD_DIR / f"mol_{stem}_{lod}.obj"
                v, t = mb.save_obj(out_obj)
                if lod == "lod0":
                    manifest["molecular_models"].append({
                        "id": f"mol_{stem}",
                        "origin_sdf": archived.relative_to(REPO).as_posix(),
                        "origin_sha256": sha256_file(archived),
                        "source_url": f"https://pubchem.ncbi.nlm.nih.gov/compound/{sdf_file.name.split('_')[1]}",
                        "license": "NCBI PubChem Public Domain (U.S. Government Work / CC0)",
                        "atom_count": len(atoms),
                        "bond_count": len(bonds),
                        "lod0_obj": out_obj.relative_to(REPO).as_posix(),
                        "lod0_triangles": t,
                    })

    # Add N2 Triple Bond & NaCl 3x3x3 FCC Ionic Crystal Lattice
    n2_atoms = [("N", -0.55, 0.0, 0.0), ("N", 0.55, 0.0, 0.0)]
    n2_bonds = [(0, 1, 3)]
    for lod, hi in (("lod0", True), ("lod1", False)):
        mb = build_molecule_from_atoms(n2_atoms, n2_bonds, scale_m_per_angstrom=0.075, hi=hi)
        p = MOD_DIR / f"mol_n2_triple_bond_{lod}.obj"
        v, t = mb.save_obj(p)
        if lod == "lod0":
            manifest["molecular_models"].append({
                "id": "mol_n2_triple_bond",
                "license": "CC0 / Procedural crystallographic bond length 1.098 A",
                "atom_count": 2, "bond_count": 1,
                "lod0_obj": p.relative_to(REPO).as_posix(), "lod0_triangles": t,
            })

    nacl_atoms = []
    nacl_bonds = []
    idx_grid = {}
    spacing = 1.15
    for ix in range(3):
        for iy in range(3):
            for iz in range(3):
                el = "Na" if (ix + iy + iz) % 2 == 0 else "Cl"
                idx_grid[(ix, iy, iz)] = len(nacl_atoms)
                nacl_atoms.append((el, (ix - 1) * spacing, (iy - 1) * spacing, (iz - 1) * spacing))
    for (ix, iy, iz), i0 in idx_grid.items():
        for dx, dy, dz in ((1, 0, 0), (0, 1, 0), (0, 0, 1)):
            nb = (ix + dx, iy + dy, iz + dz)
            if nb in idx_grid:
                nacl_bonds.append((i0, idx_grid[nb], 1))
    for lod, hi in (("lod0", True), ("lod1", False)):
        mb = build_molecule_from_atoms(nacl_atoms, nacl_bonds, scale_m_per_angstrom=0.048, hi=hi)
        p = MOD_DIR / f"mol_nacl_ionic_lattice_{lod}.obj"
        v, t = mb.save_obj(p)
        if lod == "lod0":
            manifest["molecular_models"].append({
                "id": "mol_nacl_ionic_lattice",
                "license": "CC0 / Rock-salt FCC lattice",
                "atom_count": len(nacl_atoms), "bond_count": len(nacl_bonds),
                "lod0_obj": p.relative_to(REPO).as_posix(), "lod0_triangles": t,
            })

    # 3. Build 14 Lab Instruments & Molar State Meshes
    inst_records = build_instrument_objs()
    by_id = {}
    for aid, title_vi, lod, p, v, t in inst_records:
        rec = by_id.setdefault(aid, {"id": aid, "title_vi": title_vi, "license": "CC0 / Gemini Procedural MR-01"})
        rec[f"{lod}_path"] = p.relative_to(REPO).as_posix()
        rec[f"{lod}_triangles"] = t
        rec[f"{lod}_sha256"] = sha256_file(p)
    manifest["lab_instruments_and_states"] = list(by_id.values())

    out_manifest = DATA_DIR / "chemistry-g13-2-manifest.json"
    out_manifest.write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"[G13.2-PY] Built {len(manifest['real_downloaded_assets'])} CC0 FBXs, "
          f"{len(manifest['molecular_models'])} 3D molecular models, "
          f"{len(manifest['lab_instruments_and_states'])} lab instruments & visual states -> {out_manifest.name}")


if __name__ == "__main__":
    main()
