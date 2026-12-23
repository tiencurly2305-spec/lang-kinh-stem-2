# -*- coding: utf-8 -*-
"""
G13.3 Physics, Mathematics & Extended Subjects (English, History, Astronomy) 3D Asset Pipeline.
- Stages 7 real CC0 1.0 Poly Haven FBX models (retro_multimeter, seadogs_compass, lightbulb_01,
  measuring_tape_01, pocket_watch, binoculars, book_encyclopedia_set_01)
- Generates 10 Physics LOD0/LOD1 OBJs (including V04 EM Wave with strictly IN-PHASE orthogonal E and B!)
- Generates 7 Mathematics LOD0/LOD1 OBJs (polyhedra, Oxyz planes, 2D parabola, 3D surface, 3D vectors,
  pyramid cross-section, solids of revolution)
- Generates 2 Extended Subject LOD0/LOD1 OBJs (K02 History tactical relief table, K03 Solar System diorama)
- Generates the 50-lesson / 150-question DRAFT curriculum JSON dataset separating Anatomy from Cell/DNA.
"""
import hashlib
import json
import math
import shutil
from pathlib import Path

REPO = Path(r"c:\Users\Tien\Documents\Lang-Kinh-STEM\01-Unity\STEM-Collaboration\Gemini")
SCRATCH_DL = Path(r"C:\Users\Tien\.gemini\antigravity\brain\9dbe87b7-d42a-4f32-9816-d54c7e3e0b28\scratch\g13_downloads_chem_phys")
PM_DIR = REPO / "Assets" / "External" / "Gemini" / "PhysicsMathMR"
MOD_DIR = PM_DIR / "Models_G13_3"
CC0_DIR = PM_DIR / "CC0_PolyHaven_G13_3"
DATA_DIR = PM_DIR / "Data"
CURR_DIR = REPO / "Assets" / "External" / "Gemini" / "CurriculumG13" / "Data"


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


class MeshBuilder:
    def __init__(self):
        self.verts = []
        self.tris = []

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
        for f in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (2, 3, 7, 6), (0, 4, 7, 3), (1, 2, 6, 5)):
            self.add_quad(g, idx[f[0]], idx[f[1]], idx[f[2]], idx[f[3]])

    def add_sphere(self, g, cx, cy, cz, r, lat=10, lon=16):
        top = self.add_v(cx, cy + r, cz)
        bot = self.add_v(cx, cy - r, cz)
        rings = []
        for i in range(1, lat):
            phi = math.pi * i / lat
            y = cy + r * math.cos(phi)
            rr = r * math.sin(phi)
            rings.append([self.add_v(cx + rr * math.cos(2 * math.pi * j / lon), y, cz + rr * math.sin(2 * math.pi * j / lon)) for j in range(lon)])
        for j in range(lon):
            jn = (j + 1) % lon
            self.add_tri(g, top, rings[0][jn], rings[0][j])
            self.add_tri(g, bot, rings[-1][j], rings[-1][jn])
        for i in range(len(rings) - 1):
            for j in range(lon):
                jn = (j + 1) % lon
                self.add_quad(g, rings[i][j], rings[i][jn], rings[i + 1][jn], rings[i + 1][j])

    def add_lathe(self, g, prof, segs=20, cx=0.0, cz=0.0, cap_b=True, cap_t=True):
        rings = []
        for r, y in prof:
            rings.append([self.add_v(cx + r * math.cos(2 * math.pi * s / segs), y, cz + r * math.sin(2 * math.pi * s / segs)) for s in range(segs)])
        for ri in range(len(rings) - 1):
            for s in range(segs):
                sn = (s + 1) % segs
                self.add_quad(g, rings[ri][s], rings[ri][sn], rings[ri + 1][sn], rings[ri + 1][s])
        if cap_b and prof[0][0] > 1e-5:
            cb = self.add_v(cx, prof[0][1], cz)
            for s in range(segs):
                self.add_tri(g, cb, rings[0][(s + 1) % segs], rings[0][s])
        if cap_t and prof[-1][0] > 1e-5:
            ct = self.add_v(cx, prof[-1][1], cz)
            for s in range(segs):
                self.add_tri(g, ct, rings[-1][s], rings[-1][(s + 1) % segs])

    def add_rod(self, g, p0, p1, radius, segs=8):
        dx, dy, dz = p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2]
        L = math.sqrt(dx * dx + dy * dy + dz * dz)
        if L < 1e-6:
            return
        ux, uy, uz = dx / L, dy / L, dz / L
        ax, ay, az = (0.0, 1.0, 0.0) if abs(uy) < 0.9 else (1.0, 0.0, 0.0)
        vx, vy, vz = uy * az - uz * ay, uz * ax - ux * az, ux * ay - uy * ax
        vl = math.sqrt(vx * vx + vy * vy + vz * vz)
        vx, vy, vz = vx / vl, vy / vl, vz / vl
        wx, wy, wz = uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx
        r0, r1 = [], []
        for s in range(segs):
            ang = 2 * math.pi * s / segs
            ca, sa = math.cos(ang) * radius, math.sin(ang) * radius
            ox, oy, oz = vx * ca + wx * sa, vy * ca + wy * sa, vz * ca + wz * sa
            r0.append(self.add_v(p0[0] + ox, p0[1] + oy, p0[2] + oz))
            r1.append(self.add_v(p1[0] + ox, p1[1] + oy, p1[2] + oz))
        for s in range(segs):
            sn = (s + 1) % segs
            self.add_quad(g, r0[s], r0[sn], r1[sn], r1[s])

    def add_arrow(self, g, p0, p1, shaft_r=0.004, head_r=0.010, segs=8):
        dx, dy, dz = p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2]
        L = math.sqrt(dx * dx + dy * dy + dz * dz)
        if L < 1e-4:
            return
        hl = min(0.028, L * 0.28)
        pm = (p1[0] - dx * hl / L, p1[1] - dy * hl / L, p1[2] - dz * hl / L)
        self.add_rod(g, p0, pm, shaft_r, segs=segs)
        # Cone tip
        ux, uy, uz = dx / L, dy / L, dz / L
        ax, ay, az = (0.0, 1.0, 0.0) if abs(uy) < 0.9 else (1.0, 0.0, 0.0)
        vx, vy, vz = uy * az - uz * ay, uz * ax - ux * az, ux * ay - uy * ax
        vl = math.sqrt(vx * vx + vy * vy + vz * vz)
        vx, vy, vz = vx / vl, vy / vl, vz / vl
        wx, wy, wz = uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx
        tip = self.add_v(*p1)
        ring = []
        for s in range(segs):
            ang = 2 * math.pi * s / segs
            ca, sa = math.cos(ang) * head_r, math.sin(ang) * head_r
            ring.append(self.add_v(pm[0] + vx * ca + wx * sa, pm[1] + vy * ca + wy * sa, pm[2] + vz * ca + wz * sa))
        for s in range(segs):
            self.add_tri(g, tip, ring[s], ring[(s + 1) % segs])

    def add_helix(self, g, cx, cz, y0, y1, radius, turns, wire_r, steps_per_turn=18, segs=6):
        total = int(turns * steps_per_turn)
        pts = []
        for i in range(total + 1):
            t = i / total
            ang = 2 * math.pi * turns * t
            pts.append((cx + radius * math.cos(ang), y0 + (y1 - y0) * t, cz + radius * math.sin(ang)))
        for i in range(len(pts) - 1):
            self.add_rod(g, pts[i], pts[i + 1], wire_r, segs=segs)

    def add_surface_grid(self, g, nx, nz, fn_xyz):
        grid = []
        for ix in range(nx + 1):
            row = []
            for iz in range(nz + 1):
                u, v = ix / nx, iz / nz
                row.append(self.add_v(*fn_xyz(u, v)))
            grid.append(row)
        for ix in range(nx):
            for iz in range(nz):
                a, b, c, d = grid[ix][iz], grid[ix + 1][iz], grid[ix + 1][iz + 1], grid[ix][iz + 1]
                self.add_quad(g, a, b, c, d)
                self.add_quad(g + "_Back", a, d, c, b)

    def save_obj(self, path: Path):
        lines = [f"# Lang Kinh STEM 2.0 G13.3 - {path.name}"]
        for x, y, z in self.verts:
            lines.append(f"v {x:.5f} {y:.5f} {z:.5f}")
        cur_g = None
        for g, a, b, c in self.tris:
            if g != cur_g:
                lines.append(f"o {g}\ng {g}")
                cur_g = g
            lines.append(f"f {a + 1} {b + 1} {c + 1}")
        path.write_text("\n".join(lines) + "\n", encoding="utf-8")
        return len(self.verts), len(self.tris)


def build_all_g13_3_meshes():
    records = []

    def emit(aid, domain, title_vi, fn):
        rec = {"id": aid, "domain": domain, "title_vi": title_vi, "license": "CC0 / Gemini Procedural MR-01"}
        for lod, hi in (("lod0", True), ("lod1", False)):
            mb = fn(hi)
            p = MOD_DIR / f"{aid}_{lod}.obj"
            v, t = mb.save_obj(p)
            rec[f"{lod}_path"] = p.relative_to(REPO).as_posix()
            rec[f"{lod}_triangles"] = t
            rec[f"{lod}_sha256"] = sha256_file(p)
        records.append(rec)

    # --- PHYSICS (10 MODELS) ---
    # 1. Bar & Horseshoe Magnet Set
    def fn_magnets(hi):
        mb = MeshBuilder()
        mb.add_box("Pole_North_Bar", -0.045, 0.015, -0.04, 0.07, 0.024, 0.028)
        mb.add_box("Pole_South_Bar", 0.025, 0.015, -0.04, 0.07, 0.024, 0.028)
        # U-Magnet
        mb.add_box("Pole_North_U", -0.04, 0.015, 0.045, 0.08, 0.022, 0.020)
        mb.add_box("Pole_South_U", -0.04, 0.015, 0.105, 0.08, 0.022, 0.020)
        mb.add_box("Yoke_Neutral_U", -0.09, 0.015, 0.075, 0.022, 0.022, 0.080)
        return mb
    emit("phys_magnet_set", "physics", "Bộ nam châm thẳng & nam châm chữ U (N/S)", fn_magnets)

    # 2. Solenoid Induction Coil (Faraday V03)
    def fn_coil(hi):
        mb = MeshBuilder()
        mb.add_box("Coil_BaseBoard", 0.0, 0.008, 0.0, 0.22, 0.016, 0.14)
        mb.add_lathe("Coil_BobbinTube", [(0.036, 0.02), (0.036, 0.16)], segs=20 if hi else 10, cap_b=False, cap_t=False)
        mb.add_helix("Copper_SolenoidWinding", 0.0, 0.0, 0.028, 0.152, 0.041, turns=10 if hi else 6, wire_r=0.0032, steps_per_turn=16 if hi else 8)
        mb.add_box("Pole_North_Plunger", 0.0, 0.20, 0.0, 0.022, 0.055, 0.022)
        mb.add_box("Pole_South_Plunger", 0.0, 0.255, 0.0, 0.022, 0.055, 0.022)
        return mb
    emit("phys_solenoid_induction_coil", "physics", "Cuộn dây cảm ứng điện từ Faraday & nam châm trượt", fn_coil)

    # 3. Step-Up / Step-Down Transformer
    def fn_transformer(hi):
        mb = MeshBuilder()
        mb.add_box("Transformer_Base", 0.0, 0.01, 0.0, 0.24, 0.02, 0.14)
        mb.add_box("Core_BottomYoke", 0.0, 0.035, 0.0, 0.18, 0.03, 0.036)
        mb.add_box("Core_TopYoke", 0.0, 0.185, 0.0, 0.18, 0.03, 0.036)
        mb.add_box("Core_LeftLimb", -0.072, 0.11, 0.0, 0.036, 0.12, 0.036)
        mb.add_box("Core_RightLimb", 0.072, 0.11, 0.0, 0.036, 0.12, 0.036)
        mb.add_helix("Copper_PrimaryN1", -0.072, 0.0, 0.06, 0.16, 0.032, turns=6, wire_r=0.0035, steps_per_turn=14 if hi else 8)
        mb.add_helix("Copper_SecondaryN2", 0.072, 0.0, 0.055, 0.165, 0.032, turns=11 if hi else 7, wire_r=0.0026, steps_per_turn=14 if hi else 8)
        return mb
    emit("phys_transformer_core", "physics", "Máy biến áp lõi thép lá U-I (cuộn sơ cấp N1 & thứ cấp N2)", fn_transformer)

    # 4. DC Electric Motor Model
    def fn_motor(hi):
        mb = MeshBuilder()
        mb.add_box("Motor_Base", 0.0, 0.01, 0.0, 0.24, 0.02, 0.16)
        mb.add_box("Pole_North_Stator", -0.082, 0.075, 0.0, 0.035, 0.10, 0.09)
        mb.add_box("Pole_South_Stator", 0.082, 0.075, 0.0, 0.035, 0.10, 0.09)
        mb.add_rod("Rotor_Shaft", (0.0, 0.075, -0.075), (0.0, 0.075, 0.075), 0.004, segs=12 if hi else 6)
        mb.add_box("Copper_ArmatureCoil_A", -0.036, 0.075, 0.0, 0.010, 0.008, 0.085)
        mb.add_box("Copper_ArmatureCoil_B", 0.036, 0.075, 0.0, 0.010, 0.008, 0.085)
        mb.add_box("Copper_CommutatorSplit", 0.0, 0.075, 0.058, 0.018, 0.018, 0.020)
        return mb
    emit("phys_dc_electric_motor", "physics", "Mô hình động cơ điện một chiều (Stato, Rôto, Cổ góp)", fn_motor)

    # 5. Spring-Mass Harmonic Oscillator
    def fn_spring(hi):
        mb = MeshBuilder()
        mb.add_box("Stand_Base", 0.0, 0.01, 0.0, 0.18, 0.02, 0.18)
        mb.add_lathe("Stand_Post", [(0.007, 0.02), (0.007, 0.44)], segs=16 if hi else 8, cx=-0.06, cz=0.0)
        mb.add_box("Stand_TopArm", -0.025, 0.43, 0.0, 0.09, 0.014, 0.02)
        mb.add_helix("Steel_HelicalSpring", 0.01, 0.0, 0.22, 0.42, 0.018, turns=9 if hi else 6, wire_r=0.0022, steps_per_turn=14 if hi else 8)
        mb.add_lathe("Copper_HangingMass", [(0.024, 0.16), (0.024, 0.215)], segs=20 if hi else 10, cx=0.01, cz=0.0)
        mb.add_box("Scale_RulerBar", -0.032, 0.24, 0.025, 0.016, 0.30, 0.004)
        return mb
    emit("phys_spring_mass_stand", "physics", "Con lắc lò xo treo thẳng đứng & thước đo biên độ", fn_spring)

    # 6. Modular DC Circuit Kit
    def fn_circuit(hi):
        mb = MeshBuilder()
        mb.add_box("Circuit_BoardBase", 0.0, 0.008, 0.0, 0.28, 0.016, 0.20)
        mb.add_box("Battery_CellHolder", -0.085, 0.028, 0.045, 0.075, 0.026, 0.048)
        mb.add_box("KnifeSwitch_Base", 0.0, 0.020, 0.055, 0.055, 0.010, 0.032)
        mb.add_rod("Copper_KnifeBlade", (-0.018, 0.026, 0.055), (0.022, 0.044, 0.055), 0.003, segs=8)
        mb.add_helix("Copper_RheostatCoil", 0.075, -0.045, 0.024, 0.024, 0.014, turns=1, wire_r=0.003)
        mb.add_box("Resistor_CeramicBody", -0.06, 0.024, -0.05, 0.065, 0.018, 0.022)
        mb.add_sphere("Glass_IndicatorLamp", 0.085, 0.038, 0.045, 0.018, lat=10 if hi else 6, lon=14 if hi else 8)
        return mb
    emit("phys_modular_circuit_kit", "physics", "Bộ lắp mạch điện một chiều (Nguồn, Khóa K, Điện trở, Đèn)", fn_circuit)

    # 7. Optics Bench: Prism, Converging Biconvex & Diverging Biconcave Lenses
    def fn_optics(hi):
        s = 24 if hi else 12
        mb = MeshBuilder()
        mb.add_box("Optical_RailBase", 0.0, 0.008, 0.0, 0.34, 0.016, 0.10)
        # Equilateral triangular glass prism
        r = 0.032
        p_bot = [mb.add_v(-0.11 + r * math.cos(2 * math.pi * k / 3), 0.016, r * math.sin(2 * math.pi * k / 3)) for k in range(3)]
        p_top = [mb.add_v(-0.11 + r * math.cos(2 * math.pi * k / 3), 0.086, r * math.sin(2 * math.pi * k / 3)) for k in range(3)]
        mb.add_tri("Glass_Prism60", p_bot[0], p_bot[2], p_bot[1])
        mb.add_tri("Glass_Prism60", p_top[0], p_top[1], p_top[2])
        for k in range(3):
            kn = (k + 1) % 3
            mb.add_quad("Glass_Prism60", p_bot[k], p_bot[kn], p_top[kn], p_top[k])
        # Biconvex lens (converging) at x = 0
        mb.add_sphere("Glass_BiconvexLens", 0.0, 0.062, 0.0, 0.036, lat=12 if hi else 6, lon=s)
        # Biconcave lens frame + rim at x = +0.11
        mb.add_lathe("Glass_BiconcaveLens", [(0.036, 0.028), (0.020, 0.062), (0.036, 0.096)], segs=s, cx=0.11, cz=0.0)
        return mb
    emit("phys_optics_bench_kit", "physics", "Bộ quang hình: Lăng kính tán sắc, Thấu kính hội tụ & phân kì", fn_optics)

    # 8. V04 3D Electromagnetic Wave — STRICTLY IN-PHASE ORTHOGONAL E (vertical Y) and B (horizontal Z)!
    def fn_emwave(hi):
        mb = MeshBuilder()
        mb.add_arrow("Axis_PropagationX", (-0.22, 0.08, 0.0), (0.24, 0.08, 0.0), shaft_r=0.003, head_r=0.009)
        n_samples = 32 if hi else 16
        amp = 0.068
        for i in range(n_samples + 1):
            t = i / n_samples
            x = -0.20 + 0.40 * t
            phase = 2.0 * math.pi * 1.5 * t  # 1.5 wavelengths, E and B STRICTLY IN PHASE (sin(phase) for both!)
            val = amp * math.sin(phase)
            if abs(val) > 0.008:
                mb.add_arrow("Electric_E_Vector", (x, 0.08, 0.0), (x, 0.08 + val, 0.0), shaft_r=0.0022, head_r=0.0055, segs=6)
                mb.add_arrow("Magnetic_B_Vector", (x, 0.08, 0.0), (x, 0.08, val), shaft_r=0.0022, head_r=0.0055, segs=6)
        return mb
    emit("phys_em_wave_3d", "physics", "Sóng điện từ 3D (V04: E vuông góc B và CÙNG PHA theo phương truyền)", fn_emwave)

    # 9. Nuclear Fission U-235
    def fn_fission(hi):
        mb = MeshBuilder()
        lat, lon = (10, 14) if hi else (6, 9)
        mb.add_sphere("Neutron_Incident", -0.14, 0.08, 0.0, 0.012, lat=lat, lon=lon)
        mb.add_arrow("Path_Incident", (-0.125, 0.08, 0.0), (-0.045, 0.08, 0.0), 0.0025, 0.006)
        mb.add_sphere("Nucleus_U235", 0.0, 0.08, 0.0, 0.036, lat=lat, lon=lon)
        mb.add_sphere("Daughter_Ba141", 0.11, 0.125, 0.0, 0.026, lat=lat, lon=lon)
        mb.add_sphere("Daughter_Kr92", 0.11, 0.035, 0.0, 0.022, lat=lat, lon=lon)
        for idx, ny in enumerate((0.155, 0.08, 0.005)):
            mb.add_sphere(f"Neutron_Emitted_{idx}", 0.185, ny, 0.0, 0.010, lat=lat, lon=lon)
        return mb
    emit("phys_nuclear_fission_u235", "physics", "Phản ứng phân hạch hạt nhân U-235 & dây chuyền nơtron", fn_fission)

    # 10. Mechanical Wave Interference Surface
    def fn_wave(hi):
        n = 36 if hi else 18
        mb = MeshBuilder()
        def f(u, v):
            x, z = (u - 0.5) * 0.28, (v - 0.5) * 0.28
            r1 = math.sqrt((x + 0.055) ** 2 + z ** 2)
            r2 = math.sqrt((x - 0.055) ** 2 + z ** 2)
            y = 0.04 + 0.009 * (math.cos(75.0 * r1) + math.cos(75.0 * r2))
            return (x, y, z)
        mb.add_surface_grid("Wave_InterferenceSurface", n, n, f)
        return mb
    emit("phys_mechanical_wave_ripple", "physics", "Mặt giao thoa sóng cơ hai nguồn kết hợp", fn_wave)

    # --- MATHEMATICS (7 MODELS) ---
    # 1. Polyhedra Set
    def fn_polyhedra(hi):
        mb = MeshBuilder()
        # Pyramid S.ABCD
        s = mb.add_v(-0.08, 0.12, 0.0)
        b = [mb.add_v(-0.13, 0.0, -0.05), mb.add_v(-0.03, 0.0, -0.05), mb.add_v(-0.03, 0.0, 0.05), mb.add_v(-0.13, 0.0, 0.05)]
        mb.add_quad("Pyramid_SABCD", b[0], b[3], b[2], b[1])
        for k in range(4):
            mb.add_tri("Pyramid_SABCD", s, b[k], b[(k + 1) % 4])
        # Triangular Prism
        mb.add_lathe("Prism_Hexagonal", [(0.048, 0.0), (0.048, 0.11)], segs=6, cx=0.08, cz=0.0)
        return mb
    emit("math_polyhedra_set", "mathematics", "Bộ khối đa diện: Hình chóp tứ giác đều S.ABCD & Lăng trụ", fn_polyhedra)

    # 2. Coordinate Planes Oxyz + Point M Projections
    def fn_planes(hi):
        mb = MeshBuilder()
        mb.add_box("Plane_Oxy", 0.07, 0.001, 0.07, 0.18, 0.002, 0.18)
        mb.add_box("Plane_Oyz", 0.0, 0.09, 0.07, 0.002, 0.18, 0.18)
        mb.add_box("Plane_Ozx", 0.07, 0.09, 0.0, 0.18, 0.18, 0.002)
        mb.add_arrow("Axis_Ox", (0, 0, 0), (0.20, 0, 0), 0.003, 0.008)
        mb.add_arrow("Axis_Oy", (0, 0, 0), (0, 0.20, 0), 0.003, 0.008)
        mb.add_arrow("Axis_Oz", (0, 0, 0), (0, 0, 0.20), 0.003, 0.008)
        mb.add_sphere("Point_M", 0.11, 0.12, 0.09, 0.011, lat=8, lon=12)
        return mb
    emit("math_coordinate_planes_oxyz", "mathematics", "Hệ mặt phẳng tọa độ (Oxy), (Oyz), (Ozx) và hình chiếu điểm M", fn_planes)

    # 3. 2D Parabola Graph y = a(x-h)^2 + k (T02-T04)
    def fn_parabola(hi):
        mb = MeshBuilder()
        mb.add_arrow("Axis_2D_Ox", (-0.16, 0.04, 0.0), (0.16, 0.04, 0.0), 0.0025, 0.007)
        mb.add_arrow("Axis_2D_Oy", (0.0, 0.0, 0.0), (0.0, 0.24, 0.0), 0.0025, 0.007)
        n = 36 if hi else 18
        pts = []
        for i in range(n + 1):
            x = -0.11 + 0.22 * (i / n)
            y = 0.04 + 12.0 * (x - 0.02) ** 2 + 0.02
            pts.append((x, y, 0.0))
        for i in range(len(pts) - 1):
            mb.add_rod("Curve_Parabola", pts[i], pts[i + 1], 0.0038, segs=8 if hi else 5)
        mb.add_sphere("Vertex_I", 0.02, 0.06, 0.0, 0.008, lat=8, lon=12)
        return mb
    emit("math_parabola_2d_grid", "mathematics", "Đồ thị hàm số bậc hai y = a(x - h)^2 + k & đỉnh I(h, k)", fn_parabola)

    # 4. 3D Surface Graph z = x^2 - y^2 (Hyperbolic Paraboloid Saddle)
    def fn_surf3d(hi):
        n = 30 if hi else 15
        mb = MeshBuilder()
        def f(u, v):
            x, z = (u - 0.5) * 0.24, (v - 0.5) * 0.24
            y = 0.08 + 3.2 * (x * x - z * z)
            return (x, y, z)
        mb.add_surface_grid("Surface_HyperbolicParaboloid", n, n, f)
        return mb
    emit("math_surface_3d_graph", "mathematics", "Đồ thị mặt yên ngựa 3D z = x^2 - y^2", fn_surf3d)

    # 5. 3D Vectors u, v, u+v and Cross Product u x v
    def fn_vectors(hi):
        mb = MeshBuilder()
        o = (0.0, 0.02, 0.0)
        u = (0.14, 0.02, 0.02)
        v = (0.03, 0.02, 0.13)
        uv = (0.17, 0.02, 0.15)
        n = (0.0, 0.17, 0.0)
        mb.add_arrow("Vector_U", o, u, 0.004, 0.010)
        mb.add_arrow("Vector_V", o, v, 0.004, 0.010)
        mb.add_arrow("Vector_Sum_UV", o, uv, 0.0035, 0.009)
        mb.add_arrow("Vector_Cross_UxV", o, n, 0.0045, 0.011)
        return mb
    emit("math_vectors_3d_operations", "mathematics", "Tổ hợp vectơ không gian u, v, u + v và tích có hướng [u, v]", fn_vectors)

    # 6. Pyramid Cross-Section with Intersecting Plane (T05)
    def fn_pyr_sec(hi):
        mb = MeshBuilder()
        s = (0.0, 0.18, 0.0)
        base = [(-0.08, 0.0, -0.08), (0.08, 0.0, -0.08), (0.08, 0.0, 0.08), (-0.08, 0.0, 0.08)]
        for k in range(4):
            mb.add_rod("Pyramid_WireEdge", base[k], base[(k + 1) % 4], 0.0025)
            mb.add_rod("Pyramid_WireEdge", s, base[k], 0.0025)
        # Tilted cross section polygon
        ts = [0.42, 0.56, 0.64, 0.50]
        sec = []
        for k, t in enumerate(ts):
            bx, by, bz = base[k]
            sec.append(mb.add_v(bx * (1 - t), s[1] * t, bz * (1 - t)))
        mb.add_quad("CrossSection_Polygon", sec[0], sec[1], sec[2], sec[3])
        mb.add_quad("CrossSection_Polygon_Back", sec[0], sec[3], sec[2], sec[1])
        return mb
    emit("math_pyramid_cross_section", "mathematics", "Thiết diện hình chóp S.ABCD cắt bởi mặt phẳng (alpha)", fn_pyr_sec)

    # 7. Solids of Revolution (Cylinder, Cone, Sphere)
    def fn_rev(hi):
        s = 24 if hi else 12
        mb = MeshBuilder()
        mb.add_lathe("Solid_Cylinder", [(0.038, 0.0), (0.038, 0.10)], segs=s, cx=-0.11, cz=0.0)
        mb.add_lathe("Solid_Cone", [(0.042, 0.0), (0.0005, 0.11)], segs=s, cx=0.0, cz=0.0)
        mb.add_sphere("Solid_Sphere", 0.11, 0.045, 0.0, 0.042, lat=12 if hi else 7, lon=s)
        return mb
    emit("math_solids_of_revolution", "mathematics", "Ba khối tròn xoay cơ bản: Hình trụ, Hình nón, Mặt cầu", fn_rev)

    # --- EXTENDED SUBJECTS (K02 HISTORY, K03 ASTRONOMY) ---
    def fn_history(hi):
        n = 28 if hi else 14
        mb = MeshBuilder()
        mb.add_box("Diorama_TableFrame", 0.0, 0.01, 0.0, 0.30, 0.02, 0.22)
        def f(u, v):
            x, z = (u - 0.5) * 0.28, (v - 0.5) * 0.20
            valley = 0.022 + 0.026 * (math.sin(x * 16.0) ** 2) * (0.4 + abs(z) * 5.0)
            return (x, valley, z)
        mb.add_surface_grid("Terrain_ReliefMap", n, n, f)
        for ix in (-0.06, -0.02, 0.02, 0.06):
            mb.add_rod("Marker_StakePin", (ix, 0.02, 0.0), (ix, 0.055, 0.0), 0.003, segs=6)
        return mb
    emit("ext_history_terrain_diorama", "history", "Sa bàn địa hình & mốc diễn biến lịch sử (K02)", fn_history)

    def fn_astro(hi):
        lat, lon = (12, 18) if hi else (7, 11)
        mb = MeshBuilder()
        mb.add_sphere("Star_Sun", -0.14, 0.08, 0.0, 0.042, lat=lat, lon=lon)
        planets = [("Planet_Mercury", -0.07, 0.007), ("Planet_Venus", -0.04, 0.011), ("Planet_Earth", 0.0, 0.012),
                   ("Planet_Mars", 0.04, 0.009), ("Planet_Jupiter", 0.10, 0.024), ("Planet_Saturn", 0.17, 0.020)]
        for pn, px, pr in planets:
            mb.add_sphere(pn, px, 0.08, 0.0, pr, lat=lat, lon=lon)
        mb.add_lathe("Ring_Saturn", [(0.026, 0.08), (0.038, 0.081)], segs=20 if hi else 10, cx=0.17, cz=0.0, cap_b=False, cap_t=False)
        return mb
    emit("ext_astronomy_solar_scale", "astronomy", "Mô hình Hệ Mặt Trời trực quan (kèm cảnh báo tỉ lệ minh họa K03)", fn_astro)

    return records


def build_50_lessons_150_questions():
    """
    Generates 50 structured STEM & Extended lessons and 150 verified multiple-choice questions
    explicitly tagged status='draft' per 00-QUY-UOC-R13.md & NGHIEM-THU #31.
    Strictly separates Biology Anatomy/Organs from Cell/Molecular Genetics.
    """
    specs = [
        # BIOLOGY - ANATOMY & PHYSIOLOGY (7 lessons — strictly separated from Cell/DNA!)
        ("BIO-A01", "biology", "anatomy_organ", 11, "Hệ tuần hoàn & Cấu tạo Tim người 4 buồng", "Heart_Anatomy_MR01",
         [("Thành cơ tâm thất trái dày nhất trong bốn buồng tim vì:", ["Nhận máu từ tĩnh mạch chủ", "Bơm máu áp suất cao đi nuôi toàn cơ thể (vòng tuần hoàn lớn)", "Chứa máu nghèo O2", "Không có van bán nguyệt"], 1, "Tâm thất trái bơm máu vào động mạch chủ đi khắp cơ thể nên thành cơ dày nhất."),
          ("Van hai lá (van nhĩ thất trái) ngăn cách hai cấu trúc nào?", ["Tâm nhĩ trái và tâm thất trái", "Tâm nhĩ phải và tâm thất phải", "Tâm thất trái và động mạch chủ", "Tâm thất phải và động mạch phổi"], 0, "Van hai lá ngăn dòng máu trào ngược từ tâm thất trái lên tâm nhĩ trái khi tâm thất co."),
          ("Động mạch phổi dẫn loại máu nào rời khỏi tim?", ["Máu giàu O2 từ tâm thất trái", "Máu nghèo O2 từ tâm thất phải lên phổi trao đổi khí", "Máu giàu O2 từ tĩnh mạch phổi", "Huyết tương không hồng cầu"], 1, "Tâm thất phải bơm máu giàu CO2 qua động mạch phổi tới phế nang.")]),
        ("BIO-A02", "biology", "anatomy_organ", 11, "Hệ hô hấp & Phân thùy Phổi người", "MR01_Bio_LungCompleteHRA",
         [("Phổi phải của người bình thường gồm mấy thùy chính?", ["2 thùy", "3 thùy (trên, giữa, dưới)", "4 thùy bằng nhau", "1 thùy duy nhất"], 1, "Phổi phải có 3 thùy; phổi trái có 2 thùy do nhường vị trí cho mỏm tim."),
          ("Trao đổi khí O2 và CO2 tại phế nang diễn ra theo cơ chế nào?", ["Vận chuyển chủ động tốn ATP", "Khuếch tán thụ động theo chênh lệch phân áp khí", "Thực bào", "Thẩm thấu nước"], 1, "O2 và CO2 khuếch tán qua màng phế nang - mao mạch từ nơi phân áp cao sang nơi phân áp thấp."),
          ("Cấu trúc sụn khí quản hình chữ C có vai trò gì?", ["Tiết enzyme tiêu hóa", "Giữ đường dẫn khí không bị xẹp và cho phép thực quản phía sau giãn khi nuốt", "Co thắt đóng kín phổi", "Tạo hồng cầu"], 1, "Vòng sụn hở phía sau giúp khí quản luôn thông thoáng mà không cản trở thực quản.")]),
        ("BIO-A03", "biology", "anatomy_organ", 11, "Hệ bài tiết & Cấu tạo Thận lọc máu", "MR01_Bio_KidneyLeft",
         [("Đơn vị chức năng cơ bản của thận là:", ["Phế nang", "Nephron (đơn vị thận)", "Tiểu thùy gan", "Nơron"], 1, "Mỗi quả thận chứa khoảng 1 triệu nephron gồm cầu thận và hệ ống thận."),
          ("Nước tiểu đầu được hình thành tại đâu?", ["Bể thận", "Nang Bowman qua màng lọc cầu thận", "Bàng quang", "Niệu đạo"], 1, "Huyết tương lọc qua mao mạch cầu thận vào nang Bowman tạo dịch lọc cầu thận (nước tiểu đầu)."),
          ("Chất nào bình thường KHÔNG đi qua màng lọc cầu thận ở người khỏe mạnh?", ["Ion Na+", "Glucozơ", "Tế bào máu và phân tử protein kích thước lớn", "Urê"], 2, "Màng lọc cầu thận giữ lại tế bào máu và đại phân tử protein huyết tương.")]),
        ("BIO-A04", "biology", "anatomy_organ", 11, "Gan, Hệ mạch cửa gan & Chuyển hóa", "MR01_Bio_Liver",
         [("Tĩnh mạch cửa gan dẫn máu từ đâu về gan?", ["Từ phổi về gan", "Từ ống tiêu hóa và lách giàu chất dinh dưỡng hấp thu về gan xử lí", "Từ não về gan", "Từ thận về tim"], 1, "Hệ tĩnh mạch cửa đưa máu từ ruột về gan để điều hòa glucozơ và khử độc trước khi về tuần hoàn chung."),
          ("Gan dự trữ đường glucozơ dư thừa dưới dạng nào?", ["Tinh bột", "Glycogen", "Xenlulozơ", "Chitin"], 1, "Dưới tác dụng của insulin, gan tổng hợp glucozơ thành glycogen dự trữ."),
          ("Dịch mật do tế bào gan tiết ra có vai trò chính nào trong tiêu hóa?", ["Thủy phân tinh bột", "Nhũ tương hóa lipit giúp tăng diện tích tiếp xúc cho enzyme lipaza", "Phân giải ADN", "Hấp thu vitamin C"], 1, "Muối mật nhũ tương hóa chất béo tại tá tràng.")]),
        ("BIO-A05", "biology", "anatomy_organ", 11, "Hệ thần kinh trung ương: Não bộ & Tủy sống", "MR01_Bio_BrainAllen",
         [("Vùng nào của não bộ đóng vai trò chính điều hòa thăng bằng và phối hợp vận động tinh?", ["Tiểu não", "Hành não", "Đồi thị", "Thể chai"], 0, "Tiểu não phối hợp cử động chính xác và giữ thăng bằng cơ thể."),
          ("Cung phản xạ tủy sống điển hình gồm các thành phần theo thứ tự:", ["Thụ quan → Nơron hướng tâm → Trung ương tủy → Nơron li tâm → Cơ quan đáp ứng", "Cơ → Nơron hướng tâm → Thụ quan", "Vỏ thị giác → Tuyến tụy", "Tâm nhĩ → Tâm thất"], 0, "Xung thần kinh truyền từ thụ quan qua rễ sau vào tủy sống rồi qua rễ trước tới cơ đáp ứng."),
          ("Thùy chẩm của vỏ đại não là trung khu phân tích cảm giác nào?", ["Thính giác", "Thị giác", "Khứu giác", "Vận động lời nói"], 1, "Vùng thị giác sơ cấp nằm ở thùy chẩm.")]),
        ("BIO-A06", "biology", "anatomy_organ", 11, "Cơ quan thụ cảm Thị giác & Khúc xạ mắt", "MR01_Bio_EyeLeft",
         [("Bộ phận nào của mắt thay đổi độ cong để điều tiết tiêu cự nhìn vật xa - gần?", ["Giác mạc", "Thể thủy tinh", "Củng mạc", "Điểm mù"], 1, "Cơ thể mi co giãn làm thay đổi độ phồng của thể thủy tinh."),
          ("Ảnh thật của vật trên võng mạc ở mắt chính thị có đặc điểm:", ["Cùng chiều, lớn hơn vật", "Ngược chiều và thu nhỏ trên võng mạc", "Ảnh ảo sau võng mạc", "Không phụ thuộc khoảng cách"], 1, "Hệ quang học của mắt hoạt động tương tự thấu kính hội tụ tạo ảnh thật ngược chiều trên võng mạc."),
          ("Tế bào nón trên võng mạc phụ trách chức năng chính nào?", ["Nhìn trong ánh sáng rất yếu không màu", "Thu nhận ánh sáng mạnh, độ phân giải cao và phân biệt màu sắc", "Tiết thủy dịch", "Điều khiển đồng tử"], 1, "Tế bào nón tập trung ở điểm vàng giúp nhìn rõ chi tiết và màu sắc.")]),
        ("BIO-A07", "biology", "anatomy_dissection", 11, "Hệ xương & Thực hành giải phẫu mô hình ảo an toàn", "MR01_Bio_DissectionKit",
         [("Trong thực hành giải phẫu mô hình Sinh học MR, dụng cụ giải phẫu ảo được phép dùng cho phạm vi nào?", ["Đưa vào cắt phân tử ADN", "Chỉ dùng cho mô hình cơ quan / cơ thể giải phẫu (S05), tách hẳn khỏi bài tế bào và ADN", "Dùng trộn axit hóa học", "Dùng đo dòng điện"], 1, "Quy chuẩn sư phạm tách riêng thực hành giải phẫu cơ quan khỏi mô hình phân tử ADN/tế bào."),
          ("Khung xương chậu ở người thích nghi với dáng đứng thẳng nhờ đặc điểm nào?", ["Hẹp và dài như thú bốn chân", "Mở rộng dạng chậu nâng đỡ nội tạng và truyền trọng lực xuống khớp háng", "Không khớp với cột sống", "Cấu tạo hoàn toàn bằng sụn"], 1, "Xương chậu bè rộng giúp giữ thăng bằng trọng tâm khi đi bằng hai chân."),
          ("Tủy xương đỏ ở đầu xương xốp đảm nhận chức năng sinh học nào?", ["Tạo tế bào máu (hồng cầu, bạch cầu, tiểu cầu)", "Dự trữ khí O2", "Lọc huyết tương", "Dẫn truyền xung thần kinh"], 0, "Tủy đỏ là cơ quan tạo máu chính của cơ thể.")]),

        # BIOLOGY - CELL & MOLECULAR GENETICS (6 lessons — strictly separated from Dissection!)
        ("BIO-M08", "biology", "cell_biology", 10, "Cấu trúc Tế bào thực vật nhân thực", "MR01_Bio_PlantCell",
         [("Bào quan nào có ở tế bào thực vật thực hiện quang hợp mà tế bào động vật không có?", ["Ti thể", "Lục lạp", "Bộ máy Golgi", "Ribôxôm"], 1, "Lục lạp chứa diệp lục chuyển hóa quang năng thành hóa năng."),
          ("Thành tế bào thực vật cấu tạo chủ yếu từ:", ["Peptidoglycan", "Xenlulozơ", "Phospholipid kép không vách", "Collagen"], 1, "Sợi xenlulozơ tạo độ bền cơ học và quy định hình dạng tế bào thực vật."),
          ("Không bào trung tâm lớn ở tế bào thực vật trưởng thành giúp:", ["Điều hòa áp suất thẩm thấu (sức trương) và dự trữ chất hòa tan", "Nhân đôi ADN nhân", "Tổng hợp vỏ virus", "Co rút sợi cơ"], 0, "Không bào trung tâm duy trì áp suất trương nước của tế bào thực vật.")]),
        ("BIO-M09", "biology", "cell_biology", 10, "Ti thể & Hô hấp tế bào hiếu khí", "MR01_Bio_PlantCell",
         [("Màng trong ti thể gấp nếp tạo các mào (cristae) nhằm:", ["Giảm thể tích chất nền", "Tăng diện tích bề mặt gắn chuỗi chuyền electron tổng hợp ATP", "Ngăn O2 đi vào", "Lưu trữ tinh bột"], 1, "Diện tích màng trong lớn giúp tối ưu hóa quá trình photphorin hóa oxi hóa."),
          ("Giai đoạn đường phân diễn ra ở vị trí nào trong tế bào nhân thực?", ["Bào tương (tế bào chất)", "Chất nền lục lạp", "Nhân con", "Không bào"], 0, "Đường phân biến đổi 1 glucozơ thành 2 axit piruvic tại bào tương."),
          ("Chất nhận electron cuối cùng trong chuỗi chuyền electron hô hấp hiếu khí là:", ["CO2", "O2 (tạo H2O)", "NAD+", "Axit lactic"], 1, "O2 nhận electron và H+ tạo thành phân tử nước.")]),
        ("BIO-M10", "biology", "molecular_genetics", 12, "Cấu trúc xoắn kép ADN & Chạc chữ Y nhân đôi", "MR01_Bio_DnaReplicationFork",
         [("Nguyên tắc bổ sung trong cấu trúc ADN mạch kép B-DNA là:", ["A liên kết với U bằng 2 liên kết hiđrô", "A liên kết với T bằng 2 liên kết hiđrô; G liên kết với X bằng 3 liên kết hiđrô", "A liên kết với G", "T liên kết với X"], 1, "A=T (2 liên kết H) và G≡X (3 liên kết H) giữ đường kính xoắn kép ổn định ~20 Å."),
          ("Tại chạc chữ Y tái bản ADN, mạch mới luôn được ADN pôlimeraza kéo dài theo chiều:", ["3' → 5'", "5' → 3'", "Ngẫu nhiên hai chiều trên cùng một đoạn mồi", "Từ giữa ra hai đầu không cần mồi"], 1, "ADN pôlimeraza chỉ gắn nuclêôtit mới vào đầu 3'-OH tự do nên mạch mới luôn tổng hợp chiều 5' → 3'."),
          ("Các đoạn Okazaki được tổng hợp trên mạch nào rồi được nối lại bởi ligaza?", ["Mạch khuôn 3' → 5' (mạch dẫn đầu)", "Mạch khuôn 5' → 3' (mạch ra chậm / gián đoạn)", "Mạch mARN trưởng thành", "Mạch tARN"], 1, "Trên mạch khuôn 5' → 3', mạch mới tổng hợp ngược chiều mở xoắn nên hình thành từng đoạn Okazaki.")]),
        ("BIO-M11", "biology", "molecular_genetics", 12, "Cấu trúc không gian tARN (1EHZ) & Dịch mã", "MR01_Bio_tRNA_1EHZ",
         [("Phân tử tARN thực tế trong không gian 3D (như cấu trúc tinh thể 1EHZ) gấp cuộn thành dạng đặc trưng nào?", ["Đường thẳng cứng", "Chữ L ngược 3D từ cấu trúc bậc hai thùy ba lá, một đầu gắn axit amin (3'-CCA), một đầu mang bộ ba đối mã (anticodon)", "Mặt cầu đặc", "Ống rỗng"], 1, "Cấu trúc 3D tinh thể học tia X cho thấy tARN gấp dạng chữ L giúp khớp đồng thời vào ribôxôm và mARN."),
          ("Bộ ba mở đầu trên mARN ở sinh vật nhân thực là:", ["5'-UAA-3'", "5'-AUG-3'", "5'-UGA-3'", "5'-UAG-3'"], 1, "5'-AUG-3' mã hóa mở đầu Methionine ở nhân thực (fMet ở nhân sơ)."),
          ("Ribôxôm dịch chuyển trên mARN trong quá trình dịch mã theo chiều:", ["5' → 3'", "3' → 5'", "Hai chiều luân phiên", "Không di chuyển"], 0, "Ribôxôm đọc các codon trên mARN từ đầu 5' tới bộ ba kết thúc ở đầu 3'.")]),
        ("BIO-M12", "biology", "molecular_genetics", 12, "Nhiễm sắc thể kì giữa & Phân bào", "MR01_Bio_Chromosome",
         [("Nhiễm sắc thể co xoắn cực đại và xếp trên mặt phẳng xích đạo ở kì nào của nguyên phân?", ["Kì đầu", "Kì giữa", "Kì sau", "Kì cuối"], 1, "Ở kì giữa, NST kép đóng xoắn cực đại giúp quan sát hình thái rõ nhất."),
          ("Hai crômatit chị em trong một NST kép đính với nhau tại cấu trúc nào?", ["Đầu mút telomere", "Tâm động (centromere)", "Lỗ màng nhân", "Trung thể"], 1, "Tâm động là vị trí gắn thoi phân bào và liên kết hai crômatit chị em."),
          ("Đơn vị cấu trúc cơ bản gồm 8 phân tử histon được quấn quanh bởi ~146 cặp nuclêôtit gọi là:", ["Nuclêôxôm", "Ôpêron", "Polixôm", "Plasmit"], 0, "Chuỗi nuclêôxôm là mức xoắn cơ bản đầu tiên của chất nhiễm sắc nhân thực.")]),
        ("BIO-M13", "biology", "cell_biology", 10, "Kính hiển vi & Chuyển đổi thang đo Sinh học", "CC0_Bio_Microscope",
         [("Khi chuyển thang quan sát trên giao diện Sinh học từ Cơ quan (cm–dm) xuống Tế bào (µm) và ADN (nm), hệ thống phải:", ["Giữ nguyên cùng tỉ lệ mét mà không báo", "Hiển thị rõ thông báo thay đổi mô hình và tỉ lệ thang đo hiển thị", "Đặt dao mổ cạnh ADN", "Tắt toàn bộ nhãn"], 1, "Chuyển cấp độ từ vĩ mô sang vi mô phải thông báo đổi tỉ lệ hiển thị để học sinh không hiểu sai kích thước thực."),
          ("Kích thước đường kính vòng xoắn kép B-DNA xấp xỉ bằng:", ["2 mm", "2 nm (20 Å)", "2 µm", "2 cm"], 1, "Đường kính xoắn kép B-DNA là 2.0 nm, bước xoắn 3.4 nm gồm 10 cặp bazơ."),
          ("Độ phóng đại tổng của kính hiển vi quang học bằng:", ["Độ phóng đại thị kính cộng vật kính", "Tích độ phóng đại của thị kính và vật kính", "Hiệu hai tiêu cự", "Bình phương khẩu độ"], 1, "M_tổng = M_thị kính × M_vật kính.")]),

        # CHEMISTRY — MR OPEN LAB & MOLAR ENGINE (11 lessons)
        ("CHEM-01", "chemistry", "molar_reaction", 10, "Phản ứng tạo kết tủa Fe(OH)3 & Chất phản ứng giới hạn", "MR01_Chem_VolumetricFlaskTwoHand",
         [("Trộn dung dịch chứa 0.04 mol FeCl3 với dung dịch chứa 0.09 mol NaOH. Số mol kết tủa Fe(OH)3 thu được là:", ["0.04 mol", "0.03 mol (NaOH là chất giới hạn theo tỉ lệ 1:3)", "0.09 mol", "0.13 mol"], 1, "FeCl3 + 3NaOH → Fe(OH)3↓ + 3NaCl; ξ = min(0.04/1, 0.09/3) = 0.03 mol."),
          ("Màu sắc đặc trưng của kết tủa Fe(OH)3 lắng dưới đáy cốc là:", ["Trắng phớt xanh", "Nâu đỏ", "Xanh lam tươi", "Vàng nhạt"], 1, "Sắt(III) hiđroxit Fe(OH)3 là kết tủa keo màu nâu đỏ không tan trong nước."),
          ("Nếu bình chỉ chứa nước cất (số mol FeCl3 = 0), hệ mô phỏng chuẩn khoa học phải:", ["Vẫn phát hiệu ứng kết tủa giả", "Không sinh kết tủa (ξ = 0), giữ dung dịch trong suốt", "Tự sinh khí H2", "Báo nổ"], 1, "Hiệu ứng kết tủa và bọt khí chỉ được dẫn động bởi số mol phản ứng thực ξ > 0.")]),
        ("CHEM-02", "chemistry", "molar_reaction", 10, "Rót dung dịch đa cấu tử & Bảo toàn nguyên tố", "MR01_Chem_GraduatedCylinder100ml",
         [("Một cốc chứa hỗn hợp đồng nhất 80 mL gồm 0.08 mol HCl và 0.04 mol NaCl. Khi rót sang cốc nhận đúng 20 mL (1/4 thể tích), lượng chất chuyển sang là:", ["0.08 mol HCl và 0 mol NaCl", "0.02 mol HCl và 0.01 mol NaCl (tỉ lệ thuận phân số thể tích 20/80)", "Toàn bộ chất tan", "Chỉ nước nguyên chất"], 1, "Dung dịch đồng thể chia từng cấu tử hòa tan theo đúng phân số thể tích f = ΔV / V_nguồn."),
          ("Khi rót 40 mL dung dịch vào ống nghiệm chỉ còn trống 15 mL, thể tích tràn ra ngoài là:", ["0 mL", "25 mL kèm đúng phân số mol chất tan tương ứng bị tràn", "55 mL", "Tự tăng dung tích ống nghiệm"], 1, "Bình nhận chỉ nhận tối đa phần dung tích trống 15 mL; 25 mL dư và số mol tương ứng được ghi nhận vào lượng tràn."),
          ("Khi phóng to (zoom) mô hình cốc trên bàn MR gấp 2 lần để quan sát vạch chia, thể tích hóa học thực bên trong:", ["Tăng gấp 8 lần", "Giữ nguyên không đổi (bất biến với thao tác zoom hiển thị)", "Giảm một nửa", "Về 0 mL"], 1, "Thao tác phóng to hiển thị không làm thay đổi trạng thái vật lí - hóa học (số mol, thể tích mL) của hệ.")]),
        ("CHEM-03", "chemistry", "molar_reaction", 11, "Chuẩn độ Trung hòa Axit - Bazơ với Buret", "MR01_Chem_BuretteWithStand",
         [("Chuẩn độ 25.0 mL dung dịch HCl bằng dung dịch NaOH 0.100 M có phenolphthalein, tại điểm tương đương hết 20.0 mL NaOH. Nồng độ HCl là:", ["0.080 M", "0.125 M", "0.100 M", "0.200 M"], 0, "n_HCl = n_NaOH = 0.0200 × 0.100 = 0.00200 mol → C_HCl = 0.00200 / 0.0250 = 0.080 M."),
          ("Phenolphthalein trong môi trường axit HCl dư có màu gì?", ["Hồng đậm", "Không màu", "Xanh tím", "Đỏ gạch"], 1, "Phenolphthalein không màu ở pH < 8.2 và chuyển hồng khi dư nhẹ bazơ."),
          ("Khi đọc thể tích dung dịch trong suốt trên buret hoặc ống đong, mắt phải đặt ngang vị trí nào?", ["Đỉnh mép trên thành ống", "Đáy mặt khum lõm (meniscus) của cột chất lỏng", "Nhìn xiên từ trên xuống", "Đáy khóa buret"], 1, "Đặt mắt ngang đáy mặt khum giúp tránh sai số thị sai.")]),
        ("CHEM-04", "chemistry", "molar_reaction", 10, "Kim loại tác dụng với Axit & Sự thoát khí H2", "MR01_Chem_State_GasBubbles",
         [("Cho 0.05 mol Zn vào dung dịch chứa 0.08 mol HCl. Số mol khí H2 thoát ra là:", ["0.05 mol", "0.04 mol (HCl giới hạn theo Zn + 2HCl → ZnCl2 + H2↑)", "0.08 mol", "0.02 mol"], 1, "ξ = min(0.05/1, 0.08/2) = 0.04 mol H2."),
          ("Nếu thay Zn bằng lá Cu nguyên chất vào dung dịch HCl loãng nguội không có oxi:", ["Sủi bọt H2 mãnh liệt", "Không xảy ra phản ứng giải phóng H2 vì Cu đứng sau H trong dãy điện hóa", "Tạo kết tủa đen", "Tạo CuSO4"], 1, "E°(Cu2+/Cu) = +0.34 V > 0 V nên Cu không khử được H+ trong HCl loãng."),
          ("Dấu hiệu trực quan chỉ xuất hiện khi phản ứng Zn + 2HCl thực sự có ξ > 0 là:", ["Cột bọt khí H2 thoát lên từ dung dịch và khối lượng Zn rắn giảm", "Dung dịch hóa tím KMnO4", "Xuất hiện kết tủa BaSO4", "Nhiệt độ giảm xuống -20°C"], 0, "Khí H2 không màu thoát ra dưới dạng bọt khí tỉ lệ với số mol ξ.")]),
        ("CHEM-05", "chemistry", "molar_reaction", 12, "Chuẩn độ Oxi hóa - Khử KMnO4 & FeSO4 trong môi trường H2SO4", "MR01_Chem_BuretteWithStand",
         [("Trong phản ứng chuẩn độ FeSO4 bằng KMnO4 trong môi trường H2SO4 loãng, hệ số tỉ lượng n(FeSO4) : n(KMnO4) là:", ["1 : 1", "5 : 1 (10FeSO4 + 2KMnO4 + 8H2SO4 → 5Fe2(SO4)3 + 2MnSO4 + K2SO4 + 8H2O)", "2 : 5", "3 : 1"], 1, "Fe2+ nhường 1e, Mn+7 nhận 5e nên tỉ lệ mol FeSO4 : KMnO4 = 5 : 1."),
          ("Nếu trộn FeSO4 và KMnO4 nhưng THIẾU môi trường axit H2SO4, hệ mô phỏng ba cấu tử sẽ báo trạng thái nào?", ["Phản ứng hoàn toàn sang Mn2+ không màu như có axit", "Thiếu điều kiện môi trường axit H2SO4 cho phương trình chuẩn độ Mn2+", "Nổ bình", "Biến thành vàng"], 1, "Động cơ phản ứng phân biệt rõ trạng thái thiếu chất xúc tác / môi trường (missing_condition)."),
          ("Màu tím đặc trưng của dung dịch KMnO4 là do ion nào gây ra?", ["K+", "MnO4-", "Mn2+", "SO4^2-"], 1, "Ion pemanganat MnO4- có màu tím đậm; khi bị khử về Mn2+ trong axit thì gần như không màu.")]),
        ("CHEM-06", "chemistry", "molar_reaction", 10, "Nhận biết Ion Sunfat & Clorua bằng kết tủa trắng", "MR01_Chem_State_PrecipitateLayer",
         [("Thuốc thử đặc trưng để nhận biết ion SO4^2- trong dung dịch axit loãng là:", ["Dung dịch BaCl2 tạo kết tủa trắng BaSO4 bền trong axit mạnh", "Dung dịch NaCl", "Quỳ tím", "Khí O2"], 0, "Ba2+ + SO4^2- → BaSO4↓ trắng không tan trong HCl/HNO3 loãng."),
          ("Ion Ag+ tác dụng với ion Cl- tạo kết tủa nào?", ["AgCl kết tủa trắng", "AgNO3 tan", "NaCl kết tủa nâu", "CuCl2 kết tủa đỏ"], 0, "Ag+ + Cl- → AgCl↓ trắng."),
          ("Khi người học trộn ngẫu nhiên 4 chất chưa có dữ liệu nhiệt động kiểm chứng trong kho, hệ thống phải:", ["Tự bịa màu xanh đỏ", "Thông báo rõ 'Chưa đủ dữ liệu kiểm chứng cho tổ hợp đa chất này' và giữ nguyên số mol", "Xóa bình", "Đóng ứng dụng"], 1, "Nguyên tắc trung thực khoa học: ghi rõ insufficient_data thay vì suy đoán phản ứng sai.")]),
        ("CHEM-07", "chemistry", "lab_technique", 10, "Quy trình Hai tay Mở nắp chai, Cân phân tích & Pha dung dịch chuẩn", "MR01_Chem_DigitalBalance",
         [("Trong thao tác hai tay MR với chai hóa chất (H13-25), sau khi tay phải vặn mở nắp chai, học sinh làm gì để rảnh tay thao tác tiếp?", ["Giữ khư khư nắp không được buông", "Đặt nắp lên mặt bàn thí nghiệm (vùng neo nắp) để giải phóng tay thứ hai rồi nghiêng chai rót", "Ném nắp ra xa", "Đặt nắp vào trong ngọn lửa"], 1, "Đặt nắp lên mặt bàn giúp rảnh tay cầm cốc hoặc ống nhỏ giọt đúng thao tác phòng thí nghiệm."),
          ("Nút Trừ bì (Tare) trên cân phân tích điện tử 0.01 g dùng để:", ["Tăng khối lượng mẫu gấp đôi", "Đưa chỉ số hiển thị về 0.00 g sau khi đặt cốc/giấy cân rỗng, chỉ đo khối lượng hóa chất thêm vào", "Đo nhiệt độ sôi", "Đo pH"], 1, "Tare loại bỏ khối lượng bì của vật chứa."),
          ("Dụng cụ nào có độ chính xác cao nhất để pha đúng 250.0 mL dung dịch nồng độ mol chuẩn?", ["Cốc mỏ (beaker) 250 mL", "Bình định mức 250 mL có vạch ngấn cổ hẹp và nút nhám", "Bát sứ", "Chai tia nước cất"], 1, "Bình định mức có cổ hẹp giúp sai số thể tích rất nhỏ (±0.15 mL).")]),
        ("CHEM-08", "chemistry", "molecular_structure", 10, "Liên kết Cộng hóa trị phân cực & Không phân cực (H2O, CO2, N2)", "MR01_Chem_Mol_H2O_Water",
         [("Phân tử H2O có góc liên kết H–O–H xấp xỉ 104.5° và tính phân cực mạnh vì:", ["Ba nguyên tử thẳng hàng", "Nguyên tử O có độ âm điện lớn và còn 2 cặp electron riêng đẩy hai liên kết O–H tạo dạng góc", "Là liên kết ion", "Không có cặp electron riêng"], 1, "Hình học dạng chữ V làm tổng mômen lưỡng cực của hai liên kết O–H khác 0."),
          ("Phân tử CO2 (O=C=O) có liên kết C=O phân cực nhưng toàn phân tử không phân cực vì:", ["Không có nguyên tử O", "Cấu trúc thẳng hàng đối xứng 180° làm hai vectơ lưỡng cực triệt tiêu nhau", "Có liên kết ba", "Chứa ion kim loại"], 1, "Hai mômen lưỡng cực C→O ngược hướng và bằng độ lớn nên tổng bằng 0."),
          ("Phân tử khí nitơ N2 rất bền về mặt hóa học ở nhiệt độ thường do có:", ["Liên kết đơn yếu", "Liên kết ba cộng hóa trị bền vững N≡N (năng lượng liên kết ~945 kJ/mol)", "Liên kết hiđrô", "Mạng tinh thể kim loại"], 1, "Liên kết ba N≡N gồm 1 liên kết σ và 2 liên kết π rất bền.")]),
        ("CHEM-09", "chemistry", "molecular_structure", 10, "Mạng tinh thể Ion NaCl & Lai hóa tứ diện CH4", "MR01_Chem_Mol_NaCl_IonicLattice",
         [("Trong mạng tinh thể muối ăn NaCl lập phương tâm diện, mỗi ion Na+ được bao quanh gần nhất bởi bao nhiêu ion Cl- ngược dấu?", ["2 ion Cl-", "6 ion Cl- theo 6 hướng trục bát diện", "1 ion Cl- riêng lẻ", "12 ion Na+"], 1, "Số phối trí của Na+ và Cl- trong mạng tinh thể NaCl đều bằng 6."),
          ("Phân tử mêtan CH4 (PubChem CID 297) có hình học không gian dạng:", ["Vuông phẳng 90°", "Tứ diện đều góc liên kết ~109.5° (lai hóa sp3)", "Thẳng hàng 180°", "Tháp tam giác dẹt"], 1, "4 cặp electron liên kết C–H hướng về 4 đỉnh tứ diện đều."),
          ("Vì sao NaCl rắn không dẫn điện nhưng NaCl nóng chảy hoặc hòa tan trong nước lại dẫn điện?", ["Vì NaCl rắn không chứa ion", "Ở trạng thái rắn các ion Na+ và Cl- bị giữ cố định tại nút mạng; khi nóng chảy/hòa tan các ion chuyển động tự do", "Vì nước biến thành kim loại", "Vì sinh ra electron tự do bền"], 1, "Dòng điện trong chất điện li là dòng dịch chuyển có hướng của các ion tự do.")]),
        ("CHEM-10", "chemistry", "molecular_structure", 11, "Vòng thơm Benzen C6H6 & Nhóm chức Ancol C2H5OH", "MR01_Chem_Mol_C6H6_Benzene",
         [("Sáu nguyên tử cacbon trong phân tử benzen C6H6 (CID 241) có đặc điểm cấu trúc nào?", ["Gấp khúc ba chiều như xiclohexan", "Đồng phẳng tạo lục giác đều với hệ electron π liên hợp đều khắp vòng (độ dài C–C ~1.39 Å)", "Có 3 liên kết ba", "Mạch hở"], 1, "Hệ 6 electron π giải tỏa đều làm 6 liên kết C–C trong benzen hoàn toàn tương đương."),
          ("Nhóm chức quyết định phản ứng của etanol C2H5OH (CID 702) với kim loại Na giải phóng H2 là:", ["Nhóm metyl -CH3", "Nhóm hiđroxyl -OH có nguyên tử H linh động", "Vòng benzen", "Nhóm cacbonyl"], 1, "2C2H5OH + 2Na → 2C2H5ONa + H2↑."),
          ("Nhiệt độ sôi của C2H5OH (78.3°C) cao hơn hẳn đimetyl ete CH3OCH3 (-24°C, cùng phân tử khối 46) là nhờ:", ["Liên kết hiđrô liên phân tử giữa các nhóm -OH của etanol", "Liên kết ion", "Khối lượng mol khác nhau", "Phản ứng hạt nhân"], 0, "Liên kết hiđrô liên phân tử làm tăng năng lượng cần để tách các phân tử etanol khi bay hơi.")]),
        ("CHEM-11", "chemistry", "molecular_structure", 12, "Cacbohiđrat Glucozơ, Saccarozơ & Hợp chất dị vòng Cafein", "MR01_Chem_Mol_C6H12O6_Glucose",
         [("Trong tinh thể và dung dịch nước, D-glucozơ C6H12O6 (CID 5793) tồn tại chủ yếu ở dạng nào?", ["Chỉ dạng mạch hở thẳng", "Dạng vòng 6 cạnh (piranozơ α và β) cân bằng với lượng rất nhỏ dạng mạch hở anđehit", "Vòng benzen thơm", "Mạng ion"], 1, "Nhóm -OH ở C5 cộng nội phân tử vào nhóm C=O ở C1 tạo vòng bán axetal 6 cạnh bền."),
          ("Phân tử saccarozơ C12H22O11 (CID 5988) được cấu tạo từ:", ["Hai gốc β-glucozơ", "Một gốc α-glucozơ và một gốc β-fructozơ liên kết qua nguyên tử oxi (C1–O–C2), không còn nhóm -OH hemiaxetal tự do", "Ba gốc axit amin", "Tinh bột phân nhánh"], 1, "Do liên kết ở cả hai cacbon anome nên saccarozơ không có tính khử (không tráng bạc trực tiếp)."),
          ("Phân tử cafein C8H10N4O2 (CID 2519) thuộc nhóm hợp chất hữu cơ nào?", ["Hiđrocacbon no", "Ancaloit khung purin dị vòng chứa 4 nguyên tử nitơ", "Polime tổng hợp", "Axit béo"], 1, "Cafein có khung xanthin/purin gồm hai vòng dị vòng ngưng tụ chứa 4 nguyên tử N.")]),

        # PHYSICS (11 lessons)
        ("PHYS-01", "physics", "mechanics", 11, "Dao động điều hòa của Con lắc đơn", "MR01_Phys_TriplePendulum",
         [("Chu kì dao động nhỏ (góc lệch α0 ≤ 10°) của con lắc đơn chiều dài l tại nơi có gia tốc trọng trường g là:", ["T = 2π√(g/l)", "T = 2π√(l/g) (không phụ thuộc khối lượng vật nặng m)", "T = √(l/g)", "T = 2π√(m/l)"], 1, "Với biên độ góc nhỏ, con lắc đơn dao động điều hòa với T = 2π√(l/g)."),
          ("Nếu tăng chiều dài dây treo con lắc đơn lên gấp 4 lần tại cùng một vị trí, chu kì dao động nhỏ sẽ:", ["Tăng gấp 4 lần", "Tăng gấp 2 lần", "Giảm 2 lần", "Không đổi"], 1, "T tỉ lệ với √l nên l tăng 4 lần thì T tăng √4 = 2 lần."),
          ("Khi vật nặng con lắc đơn đi qua vị trí cân bằng (thấp nhất):", ["Thế năng cực đại, động năng bằng 0", "Tốc độ và động năng đạt cực đại, thế năng trọng trường cực tiểu", "Gia tốc hướng tâm bằng 0", "Lực căng dây bằng 0"], 1, "Tại vị trí cân bằng v = v_max nên W_đ cực đại, W_t cực tiểu.")]),
        ("PHYS-02", "physics", "mechanics", 11, "Con lắc lò xo & Bảo toàn cơ năng", "MR01_Phys_SpringMassOscillator",
         [("Chu kì dao động điều hòa của con lắc lò xo độ cứng k gắn vật khối lượng m là:", ["T = 2π√(m/k)", "T = 2π√(k/m)", "T = 2π√(l/g)", "T = k/m"], 0, "ω = √(k/m) → T = 2π/ω = 2π√(m/k)."),
          ("Cơ năng của con lắc lò xo dao động điều hòa biên độ A (bỏ qua ma sát) bằng:", ["W = kA / 2", "W = ½ kA² (tỉ lệ với bình phương biên độ)", "W = mgA", "Biến thiên tuần hoàn theo thời gian"], 1, "Khi không có ma sát, cơ năng W = W_đ + W_t = ½ kA² = hằng số."),
          ("Tại vị trí biên x = ±A, độ lớn lực đàn hồi hồi phục tác dụng lên vật:", ["Bằng 0", "Đạt cực đại F_max = kA và hướng về vị trí cân bằng", "Hướng ra xa vị trí cân bằng", "Không phụ thuộc k"], 1, "F_hp = -kx nên tại biên độ lớn |F_hp| = kA cực đại.")]),
        ("PHYS-03", "physics", "waves", 11, "Giao thoa Sóng cơ hai nguồn kết hợp", "MR01_Phys_WaveInterference3D",
         [("Điều kiện để hai nguồn sóng cơ tạo được hệ vân giao thoa ổn định là hai nguồn phải:", ["Khác tần số", "Cùng phương, cùng tần số và có hiệu số pha không đổi theo thời gian (hai nguồn kết hợp)", "Có biên độ bằng 0", "Truyền trong chân không"], 1, "Hai nguồn kết hợp giữ hiệu pha ổn định tại mọi điểm giao thoa."),
          ("Với hai nguồn kết hợp cùng pha S1, S2 bước sóng λ, điểm M dao động với biên độ cực đại khi hiệu đường đi d2 - d1 bằng:", ["(k + ½)λ", "kλ (với k ∈ Z)", "kλ / 4", "(2k + 1)λ / 4"], 1, "Hai sóng tới M cùng pha tăng cường lẫn nhau khi d2 - d1 = kλ."),
          ("Khoảng cách giữa hai cực đại giao thoa liên tiếp nằm trên đoạn thẳng nối hai nguồn S1S2 bằng:", ["λ", "λ / 2", "2λ", "λ / 4"], 1, "Trên đường nối hai nguồn giống sóng dừng, hai bụng liên tiếp cách nhau λ/2.")]),
        ("PHYS-04", "physics", "electromagnetism", 11, "Từ trường của Nam châm thẳng, Nam châm chữ U & La bàn", "MR01_Phys_MagnetSet",
         [("Bên ngoài một thanh nam châm vĩnh cửu, các đường sức từ có chiều quy ước:", ["Đi ra từ cực Nam (S) và đi vào cực Bắc (N)", "Đi ra từ cực Bắc (N) và đi vào cực Nam (S), là những đường cong khép kín", "Cắt nhau tại trung điểm", "Chỉ là đường thẳng vô hạn"], 1, "Đường sức từ là đường cong kín, bên ngoài nam châm đi ra Bắc vào Nam."),
          ("Từ trường trong lòng giữa hai nhánh thẳng song song của nam châm chữ U gần như là:", ["Từ trường bằng 0", "Từ trường đều (các đường sức từ gần song song và cách đều nhau)", "Từ trường xoáy biến thiên", "Điện trường tĩnh"], 1, "Giữa hai cực đối diện phẳng của nam châm chữ U, đường sức từ gần đều."),
          ("Kim cực Bắc của la bàn đặt tự do tại một điểm trong từ trường sẽ định hướng theo:", ["Ngược chiều vectơ cảm ứng từ B", "Cùng hướng với vectơ cảm ứng từ B tại điểm đó", "Vuông góc với B", "Hướng thẳng đứng lên trời"], 1, "Chiều của B tại một điểm là chiều từ cực Nam sang cực Bắc của kim nam châm thử nằm cân bằng.")]),
        ("PHYS-05", "physics", "electromagnetism", 12, "Cảm ứng điện từ Faraday & Định luật Lenz (V03)", "MR01_Phys_InductionCoil",
         [("Theo định luật Faraday, độ lớn suất điện động cảm ứng xuất hiện trong cuộn dây tỉ lệ với:", ["Độ lớn từ thông Φ cực đại", "Tốc độ biến thiên từ thông |ΔΦ / Δt| qua mạch kín", "Điện trở dây dẫn", "Khối lượng thanh nam châm đứng yên"], 1, "e_c = -N · dΦ/dt; nam châm đứng yên thì dΦ/dt = 0 nên không có dòng cảm ứng."),
          ("Theo định luật Lenz, dòng điện cảm ứng trong cuộn dây kín có chiều sao cho từ trường do nó sinh ra:", ["Luôn cùng chiều từ trường nam châm", "Chống lại nguyên nhân (sự biến thiên từ thông) đã sinh ra nó", "Làm tăng tốc nam châm mãi mãi", "Triệt tiêu trọng lực"], 1, "Khi đưa cực Bắc lại gần làm Φ tăng, từ trường cảm ứng hướng ngược lại để chống sự tăng đó."),
          ("Nếu giữ cả nam châm và cuộn dây đứng yên đối với nhau thì kim điện kế nối với cuộn dây:", ["Lệch cực đại", "Chỉ số 0 (không có dòng điện cảm ứng)", "Quay tròn liên tục", "Đảo chiều 50 Hz"], 1, "Từ thông không biến thiên (ΔΦ = 0) nên suất điện động cảm ứng bằng 0.")]),
        ("PHYS-06", "physics", "electromagnetism", 12, "Nguyên lí Máy biến áp lõi thép U-I", "MR01_Phys_Transformer",
         [("Máy biến áp lí tưởng có số vòng cuộn sơ cấp N1 và thứ cấp N2 hoạt động theo hệ thức điện áp hiệu dụng:", ["U2 / U1 = N1 / N2", "U2 / U1 = N2 / N1", "U2 / U1 = (N2 / N1)²", "U2 = U1 + N2"], 1, "Cùng từ thông biến thiên qua mỗi vòng dây nên điện áp tỉ lệ thuận với số vòng dây."),
          ("Vì sao lõi máy biến áp được ghép từ nhiều lá thép kĩ thuật điện mỏng sơn cách điện thay vì một khối thép đặc?", ["Cho nhẹ hơn", "Để giảm dòng điện xoáy Foucault gây nóng lõi và hao phí năng lượng", "Để chặn từ thông", "Để dẫn điện sang cuộn thứ cấp"], 1, "Các lá thép cách điện cắt đứt đường khép kín của dòng Foucault."),
          ("Nếu nối cuộn sơ cấp máy biến áp vào nguồn điện MỘT CHIỀU không đổi (ắc quy ổn định), điện áp xoay chiều đầu ra thứ cấp sẽ:", ["Tăng gấp đôi", "Bằng 0 V sau trạng thái quá độ ban đầu (máy biến áp không biến đổi điện áp một chiều không đổi)", "Tăng theo N2/N1 ổn định", "Phát sóng vô tuyến"], 1, "Dòng một chiều ổn định tạo từ thông không đổi (dΦ/dt = 0) nên cuộn thứ cấp không có suất điện động cảm ứng.")]),
        ("PHYS-07", "physics", "electromagnetism", 12, "Động cơ điện một chiều & Lực từ Lorentz/Ampère", "MR01_Phys_ElectricMotorDC",
         [("Bộ phận cổ góp bán khuyên và chổi quét trong động cơ điện một chiều có vai trò:", ["Tăng điện áp nguồn", "Đảo chiều dòng điện trong khung dây mỗi nửa vòng quay để ngẫu lực từ luôn giữ khung quay theo một chiều", "Làm phanh dừng khung", "Biến nhiệt thành ánh sáng"], 1, "Cổ góp đổi chiều dòng qua khung đúng lúc khung vượt mặt phẳng trung hòa."),
          ("Độ lớn lực từ tác dụng lên đoạn dây dẫn thẳng chiều dài l mang dòng điện I đặt vuông góc với từ trường đều B là:", ["F = B / (Il)", "F = B · I · l", "F = 0", "F = B²Il"], 1, "F = BIl·sin90° = BIl."),
          ("Động cơ điện biến đổi dạng năng lượng chính nào?", ["Cơ năng thành hóa năng", "Điện năng thành cơ năng quay của rôto", "Quang năng thành hạt nhân", "Nhiệt năng thành tĩnh điện"], 1, "Công của lực từ trên khung dây mang dòng điện chuyển hóa điện năng thành cơ năng.")]),
        ("PHYS-08", "physics", "circuits", 11, "Định luật Ohm & Mạch điện một chiều", "MR01_Phys_ModularCircuitKit",
         [("Theo định luật Ohm cho toàn mạch gồm nguồn (E, r) nối với mạch ngoài điện trở R, cường độ dòng điện là:", ["I = E / R", "I = E / (R + r)", "I = E · (R + r)", "I = U / r"], 1, "Tổng trở toàn mạch bằng tổng điện trở ngoài R và điện trở trong r của nguồn."),
          ("Để đo hiệu điện thế hai đầu bóng đèn và cường độ dòng điện qua đèn bằng đồng hồ đo điện:", ["Mắc vôn kế nối tiếp, ampe kế song song", "Mắc ampe kế nối tiếp với đèn và mắc vôn kế song song với hai đầu đèn", "Mắc cả hai song song với khóa K mở", "Mắc vôn kế nối tiếp nguồn"], 1, "Ampe kế có điện trở rất nhỏ mắc nối tiếp; vôn kế có điện trở rất lớn mắc song song."),
          ("Khi hai điện trở R1 = 6 Ω và R2 = 3 Ω mắc song song, điện trở tương đương R_tđ bằng:", ["9 Ω", "2 Ω", "4.5 Ω", "18 Ω"], 1, "R_tđ = (R1·R2)/(R1 + R2) = 18 / 9 = 2 Ω.")]),
        ("PHYS-09", "physics", "optics", 11, "Tán sắc qua Lăng kính & Thấu kính mỏng", "MR01_Phys_OpticsPrismLensKit",
         [("Khi chiếu chùm ánh sáng trắng hẹp qua lăng kính thủy tinh, tia màu nào bị lệch về phía đáy lăng kính nhiều nhất?", ["Tia đỏ", "Tia tím (do chiết suất của thủy tinh đối với ánh sáng tím lớn nhất)", "Tia lục", "Tất cả lệch bằng nhau"], 1, "Chiết suất n_tím > n_đỏ nên góc lệch D_tím > D_đỏ."),
          ("Công thức thấu kính mỏng xác định quan hệ giữa tiêu cự f, khoảng cách vật d và ảnh d' là:", ["1/f = 1/d + 1/d'", "f = d + d'", "1/f = d · d'", "f = d - d'"], 0, "Với quy ước dấu chuẩn, 1/f = 1/d + 1/d'."),
          ("Thấu kính phân kì (hai mặt lõm trong không khí) luôn cho ảnh của một vật thật có tính chất:", ["Ảnh thật, ngược chiều", "Ảnh ảo, cùng chiều và nhỏ hơn vật", "Ảnh thật lớn hơn vật", "Không tạo ảnh"], 1, "Với f < 0 và d > 0, ta luôn có d' < 0 và |d'| < d (ảnh ảo cùng chiều nhỏ hơn vật).")]),
        ("PHYS-10", "physics", "electromagnetism", 12, "Sóng điện từ 3D trong chân không (V04)", "MR01_Phys_EmWave3D",
         [("Trong sóng điện từ phẳng truyền trong chân không dọc theo trục +Ox, hai vectơ cường độ điện trường E và cảm ứng từ B có quan hệ pha như thế nào?", ["Vuông pha nhau (lệch π/2)", "Ngược pha nhau (lệch π)", "Dao động CÙNG PHA tại mọi điểm và vuông góc phương nhau tạo tam diện thuận (E, B, v)", "Không dao động"], 2, "Hệ phương trình Maxwell cho sóng phẳng chứng minh E và B vuông góc về phương nhưng dao động CÙNG PHA (cùng đạt cực đại và bằng 0 đồng thời)."),
          ("Sóng điện từ thuộc loại sóng nào và có truyền được trong chân không không?", ["Sóng dọc, không truyền trong chân không", "Sóng ngang, truyền được trong chân không với tốc độ c ≈ 3×10^8 m/s", "Sóng âm cao tần", "Sóng cơ học"], 1, "E và B đều vuông góc với phương truyền v nên sóng điện từ là sóng ngang và truyền trong chân không."),
          ("Bước sóng λ của sóng điện từ tần số f truyền trong chân không được tính bởi:", ["λ = c · f", "λ = c / f", "λ = f / c", "λ = c² / f"], 1, "λ = c·T = c / f.")]),
        ("PHYS-11", "physics", "nuclear", 12, "Phản ứng Phân hạch hạt nhân U-235", "MR01_Phys_NuclearFission",
         [("Phản ứng phân hạch dây chuyền của hạt nhân U-235 thường được kích hoạt khi U-235 hấp thụ hạt nào?", ["Một electron chậm", "Một nơtron nhiệt (nơtron chậm)", "Một nguyên tử heli trung hòa", "Phân tử H2O"], 1, "U-235 bắt nơtron chậm tạo U-236 kích thích rồi vỡ thành hai hạt nhân trung bình và 2–3 nơtron mới."),
          ("Năng lượng tỏa ra trong phản ứng phân hạch bắt nguồn từ độ hụt khối theo hệ thức Einstein:", ["E = ½ mv²", "ΔE = Δm · c² (tổng khối lượng nghỉ các hạt sau phản ứng nhỏ hơn trước phản ứng)", "E = mgh", "E = UIt"], 1, "Độ giảm khối lượng nghỉ Δm chuyển thành động năng các mảnh phân hạch và tia gamma theo ΔE = Δm·c²."),
          ("Trong lò phản ứng hạt nhân điện nguyên tử, thanh điều khiển chứa Bo hoặc Cađimi dùng để:", ["Tăng tốc nơtron", "Hấp thụ bớt nơtron dư nhằm giữ hệ số nhân nơtron k = 1 (phản ứng dây chuyền có điều khiển)", "Đốt cháy than đá", "Tạo từ trường siêu dẫn"], 1, "Khi k = 1, công suất lò phản ứng được duy trì ổn định và an toàn.")]),

        # MATHEMATICS (11 lessons)
        ("MATH-01", "mathematics", "spatial_geometry", 11, "Khối chóp tứ giác đều S.ABCD & Đường cao", "MR01_Math_PolyhedraSet",
         [("Trong hình chóp tứ giác đều S.ABCD, chân đường cao hạ từ đỉnh S xuống mặt phẳng đáy (ABCD) trùng với:", ["Đỉnh A", "Tâm O (giao điểm hai đường chéo AC và BD của hình vuông đáy)", "Trung điểm cạnh AB", "Trọng tâm tam giác SAB"], 1, "Vì SA = SB = SC = SD nên hình chiếu của S cách đều A, B, C, D tức là tâm O của hình vuông đáy."),
          ("Thể tích khối chóp có diện tích đáy B và chiều cao h được tính theo công thức:", ["V = B · h", "V = ⅓ B · h", "V = ½ B · h", "V = 4/3 B · h"], 1, "Thể tích mọi khối chóp bằng một phần ba tích diện tích đáy và chiều cao."),
          ("Cho hình chóp tứ giác đều có cạnh đáy a = 6 và chiều cao h = 4. Độ dài trung đoạn (đường cao mặt bên) bằng:", ["5", "7", "√20", "10"], 0, "Khoảng cách từ tâm đáy O đến cạnh đáy là a/2 = 3; trung đoạn d = √(h² + (a/2)²) = √(16 + 9) = 5.")]),
        ("MATH-02", "mathematics", "spatial_geometry", 11, "Thiết diện của Hình chóp cắt bởi mặt phẳng (T05)", "MR01_Math_PyramidCrossSection",
         [("Khi cắt hình chóp tứ giác S.ABCD bởi một mặt phẳng (α) cắt cả 4 cạnh bên SA, SB, SC, SD, thiết diện thu được là hình gì?", ["Tam giác", "Tứ giác", "Ngũ giác", "Đường tròn"], 1, "Mặt phẳng cắt 4 mặt bên theo 4 đoạn giao tuyến khép kín tạo thành một tứ giác."),
          ("Nếu mặt phẳng (α) song song với mặt đáy của hình chóp và đi qua trung điểm đường cao (tỉ số k = 1/2), diện tích thiết diện bằng bao nhiêu phần diện tích đáy?", ["1/2 diện tích đáy", "1/4 diện tích đáy (tỉ lệ với k²)", "1/8 diện tích đáy", "Bằng diện tích đáy"], 1, "Thiết diện song song đáy đồng dạng với đáy theo tỉ số k = 1/2 nên tỉ số diện tích bằng k² = 1/4."),
          ("Giao tuyến của hai mặt phẳng phân biệt có điểm chung trong không gian là:", ["Một điểm duy nhất", "Một đường thẳng duy nhất đi qua mọi điểm chung của hai mặt phẳng", "Một đường tròn", "Hai đường thẳng chéo nhau"], 1, "Tiên đề hình học không gian: hai mặt phẳng phân biệt có điểm chung thì cắt nhau theo một đường thẳng.")]),
        ("MATH-03", "mathematics", "spatial_geometry", 11, " Thiết diện Hình lập phương & Quan hệ vuông góc", "MR01_Math_CubeCrossSection",
         [("Một mặt phẳng cắt khối lập phương có thể tạo thành thiết diện có số cạnh tối đa là bao nhiêu?", ["4 cạnh", "6 cạnh (lục giác khi mặt phẳng cắt cả 6 mặt của hình lập phương)", "8 cạnh", "5 cạnh"], 1, "Hình lập phương có 6 mặt phẳng biên nên một mặt phẳng cắt tối đa 6 mặt tạo thiết diện lục giác."),
          ("Độ dài đường chéo chính của hình lập phương cạnh a bằng:", ["a√2", "a√3", "2a", "3a"], 1, "d = √(a² + a² + a²) = a√3."),
          ("Trong hình lập phương ABCD.A'B'C'D', đường thẳng AA' vuông góc với mặt phẳng nào?", ["(ACC'A')", "(ABCD) và (A'B'C'D')", "(ABB'A')", "(ADD'A')"], 1, "Cạnh bên AA' vuông góc với hai mặt đáy (ABCD) và (A'B'C'D').")]),
        ("MATH-04", "mathematics", "spatial_geometry", 12, "Khối tròn xoay: Hình trụ, Hình nón & Mặt cầu", "MR01_Math_SolidsOfRevolution",
         [("Quay một tam giác vuông quanh một cạnh góc vuông cố định một vòng 360° tạo thành khối tròn xoay nào?", ["Khối trụ", "Khối nón tròn xoay", "Khối cầu", "Khối lăng trụ"], 1, "Cạnh góc vuông cố định là trục, cạnh huyền quét mặt xung quanh hình nón."),
          ("Thể tích khối cầu bán kính R được tính bởi công thức:", ["V = 4πR²", "V = (4/3)πR³", "V = πR²h", "V = ⅓ πR³"], 1, "Diện tích mặt cầu là 4πR², thể tích khối cầu là (4/3)πR³."),
          ("Diện tích xung quanh của hình nón có bán kính đáy r và độ dài đường sinh l là:", ["S_xq = 2πrl", "S_xq = πrl", "S_xq = πr²l", "S_xq = ⅓ πr²l"], 1, "Khai triển mặt xung quanh hình nón là hình quạt tròn bán kính l, cung 2πr nên S_xq = ½ · l · 2πr = πrl.")]),
        ("MATH-05", "mathematics", "analytic_3d", 12, "Hệ trục tọa độ Oxyz & Hình chiếu lên mặt phẳng tọa độ", "MR01_Math_CoordinatePlanesOxyz",
         [("Trong không gian Oxyz, hình chiếu vuông góc của điểm M(3; -4; 5) lên mặt phẳng (Oxy) có tọa độ là:", ["(0; 0; 5)", "(3; -4; 0)", "(3; 0; 5)", "(0; -4; 5)"], 1, "Chiếu vuông góc lên (Oxy) giữ nguyên x, y và cho cao độ z = 0."),
          ("Khoảng cách từ điểm M(x0; y0; z0) đến mặt phẳng tọa độ (Oyz) (phương trình x = 0) bằng:", ["x0", "|x0|", "√(y0² + z0²)", "|z0|"], 1, "Khoảng cách từ M đến mặt phẳng x = 0 bằng giá trị tuyệt đối hoành độ |x0|."),
          ("Độ dài đoạn thẳng nối gốc tọa độ O(0;0;0) với điểm A(1; 2; 2) bằng:", ["5", "3", "√5", "9"], 1, "OA = √(1² + 2² + 2²) = √9 = 3.")]),
        ("MATH-06", "mathematics", "analytic_3d", 12, "Phép toán Vectơ 3D & Tích có hướng [u, v]", "MR01_Math_Vectors3D",
         [("Tích có hướng [u, v] của hai vectơ không cùng phương u và v là một vectơ có hướng:", ["Nằm trong mặt phẳng chứa u và v", "Vuông góc với cả hai vectơ u và v theo quy tắc tam diện thuận", "Luôn cùng hướng với u + v", "Bằng 0"], 1, "Vectơ tích có hướng n = [u, v] vuông góc với mặt phẳng xác định bởi u và v."),
          ("Hai vectơ khác vectơ-không u và v vuông góc với nhau khi và chỉ khi tích vô hướng u · v bằng:", ["1", "0", "-1", "|u|·|v|"], 1, "u · v = |u||v|cos90° = 0."),
          ("Diện tích hình bình hành dựng trên hai vectơ chung gốc u và v bằng:", ["|u · v|", "Độ dài vectơ tích có hướng |[u, v]|", "½ |[u, v]|", "|u| + |v|"], 1, "|[u, v]| = |u||v|sin(u, v) chính là diện tích hình bình hành tạo bởi u, v.")]),
        ("MATH-07", "mathematics", "functions", 10, "Đồ thị Hàm số bậc hai y = a(x - h)² + k (T02–T04)", "MR01_Math_Parabola2DGraph",
         [("Đồ thị parabol y = a(x - h)² + k (với a ≠ 0) có tọa độ đỉnh I và trục đối xứng là:", ["I(-h; k), x = -h", "I(h; k), đường thẳng x = h", "I(k; h), y = k", "I(0; a), x = 0"], 1, "Biểu thức bình phương (x - h)² đạt GTNN bằng 0 tại x = h nên đỉnh là I(h; k)."),
          ("Khi kéo thanh trượt đổi dấu hệ số a từ a > 0 sang a < 0 (giữ nguyên h, k), đồ thị parabol thay đổi thế nào?", ["Tịnh tiến sang phải", "Đổi bề lõm từ hướng lên trên sang úp xuống dưới qua đỉnh I(h; k)", "Biến thành đường thẳng", "Không đổi"], 1, "Hệ số a quyết định bề lõm và độ mở của parabol."),
          ("Khi người học dùng hai tay phóng to khung lưới đồ thị 3D trên bàn MR, tọa độ toán học của đỉnh I(h; k):", ["Tự nhân theo hệ số zoom", "Giữ nguyên giá trị toán học (h; k) trên hệ trục (bất biến với phép zoom khung nhìn)", "Trở về (0;0)", "Đổi dấu"], 1, "Zoom thay đổi kích thước hiển thị không gian nhưng giữ nguyên hệ số hàm số và tọa độ đỉnh.")]),
        ("MATH-08", "mathematics", "functions", 12, "Mặt bậc hai 3D & Mặt yên ngựa Hyperbolic Paraboloid", "MR01_Math_Surface3DGraph",
         [("Mặt cong 3D có phương trình z = x² - y² tại điểm gốc O(0; 0; 0) có tính chất hình học đặc trưng nào?", ["Đạt cực đại toàn cục", "Là điểm yên ngựa (cực tiểu theo lát cắt y = 0 nhưng cực đại theo lát cắt x = 0)", "Là mặt cầu đóng", "Là mặt phẳng"], 1, "Theo hướng trục Ox mặt cong cong lên (z = x²), theo hướng trục Oy cong xuống (z = -y²) tạo hình yên ngựa."),
          ("Giao tuyến của mặt z = x² + y² (paraboloid tròn xoay) với mặt phẳng nằm ngang z = 4 là:", ["Đường thẳng", "Đường tròn x² + y² = 4 bán kính R = 2", "Hypebol", "Không có điểm chung"], 1, "Thay z = 4 vào phương trình mặt được đường tròn bán kính 2 trên mặt phẳng z = 4."),
          ("Vectơ pháp tuyến của mặt phẳng 2x - 3y + z - 5 = 0 trong không gian Oxyz là:", ["n = (2; -3; 1)", "n = (2; 3; -5)", "n = (-3; 1; -5)", "n = (1; 1; 1)"], 0, "Mặt phẳng Ax + By + Cz + D = 0 có vectơ pháp tuyến n = (A; B; C).")]),
        ("MATH-09", "mathematics", "analytic_3d", 12, "Phương trình Mặt cầu trong Oxyz", "MR01_Math_SolidsOfRevolution",
         [("Mặt cầu (S): (x - 1)² + (y + 2)² + (z - 3)² = 16 có tâm I và bán kính R là:", ["I(-1; 2; -3), R = 16", "I(1; -2; 3), R = 4", "I(1; -2; 3), R = 16", "I(1; 2; 3), R = 4"], 1, "Đối chiếu (x - a)² + (y - b)² + (z - c)² = R² được I(1; -2; 3) và R = √16 = 4."),
          ("Nếu khoảng cách d từ tâm mặt cầu I đến mặt phẳng (P) nhỏ hơn bán kính R (d < R), giao của (P) và mặt cầu là:", ["Tập rỗng", "Đường tròn bán kính r = √(R² - d²)", "Một điểm tiếp xúc duy nhất", "Hình vuông"], 1, "Theo định lí Pythagore trong tam giác vuông tạo bởi tâm cầu, tâm đường tròn giao tuyến và điểm trên giao tuyến: r = √(R² - d²)."),
          ("Mặt phẳng tiếp xúc với mặt cầu tâm I bán kính R tại tiếp điểm H luôn:", ["Đi qua tâm I", "Vuông góc với bán kính IH tại tiếp điểm H (d(I, P) = R)", "Cắt cầu theo đường tròn lớn", "Song song mọi trục"], 1, "Tiếp diện vuông góc với bán kính tại tiếp điểm.")]),
        ("MATH-10", "mathematics", "analytic_3d", 12, "Phương trình Đường thẳng trong không gian Oxyz", "MR01_Math_OxyzAxes",
         [("Đường thẳng d có phương trình tham số x = 1 + 2t, y = -3 + t, z = 4 - 5t có một vectơ chỉ phương là:", ["u = (1; -3; 4)", "u = (2; 1; -5)", "u = (2; -3; -5)", "u = (1; 1; 1)"], 1, "Hệ số của tham số t là tọa độ vectơ chỉ phương u = (2; 1; -5)."),
          ("Hai đường thẳng không đồng phẳng trong không gian Oxyz được gọi là:", ["Hai đường thẳng song song", "Hai đường thẳng chéo nhau (không cắt nhau và không song song)", "Hai đường thẳng trùng nhau", "Hai đường thẳng tiếp xúc"], 1, "Hai đường thẳng không cùng nằm trong bất kì mặt phẳng nào là hai đường thẳng chéo nhau."),
          ("Góc α giữa hai đường thẳng có vectơ chỉ phương u1, u2 thỏa mãn:", ["cos α = (u1 · u2) / (|u1||u2|) có thể âm", "cos α = |u1 · u2| / (|u1||u2|) (với 0° ≤ α ≤ 90°)", "sin α = |u1 · u2|", "α luôn bằng 180°"], 1, "Góc giữa hai đường thẳng luôn không tù (0° ≤ α ≤ 90°) nên cos α lấy trị tuyệt đối tử số.")]),
        ("MATH-11", "mathematics", "spatial_geometry", 11, "Góc nhị diện & Khoảng cách trong không gian", "MR01_Math_PolyhedraSet",
         [("Khoảng cách từ điểm S đến mặt phẳng (ABCD) được đo bằng độ dài đoạn nào?", ["Đoạn nối S tới đỉnh bất kì", "Đoạn vuông góc SH hạ từ S xuống mặt phẳng (ABCD)", "Đường chéo mặt đáy", "Trung bình cộng các cạnh bên"], 1, "Đoạn vuông góc là đoạn ngắn nhất từ điểm đến mặt phẳng."),
          ("Lăng trụ đứng có các cạnh bên mang tính chất hình học nào?", ["Nghiêng 45° với đáy", "Vuông góc với hai mặt đáy nên độ dài cạnh bên bằng chiều cao lăng trụ", "Cắt nhau tại một đỉnh", "Không bằng nhau"], 1, "Lăng trụ đứng có cạnh bên vuông góc mặt đáy, các mặt bên là hình chữ nhật."),
          ("Thể tích khối lăng trụ có diện tích đáy B và chiều cao h là:", ["V = ⅓ B · h", "V = B · h", "V = ½ B · h", "V = 2B · h"], 1, "Thể tích lăng trụ bằng tích diện tích đáy nhân chiều cao.")]),

        # EXTENDED SUBJECTS: ENGLISH, HISTORY, ASTRONOMY & INTERDISCIPLINARY (10 lessons -> Total = 13 + 11 + 11 + 15? Wait: 7+6=13 Bio + 11 Chem + 11 Phys + 11 Math = 46! Let's add 4 Extended lessons = EXACTLY 50 LESSONS & 150 QUESTIONS!)
        ("EXT-EN01", "english", "stem_vocabulary", 11, "English for STEM: Cardiovascular & Lab Equipment Terminology (K01)", "CC0_Ext_EncyclopediaBooks",
         [("Thuật ngữ tiếng Anh chuẩn của 'Tâm thất trái' trên mô hình giải phẫu Tim NIH 3D là:", ["Right Atrium", "Left Ventricle", "Superior Vena Cava", "Pulmonary Valve"], 1, "Left Ventricle = Tâm thất trái (khóa nút giải phẫu VH_M_heart_left_ventricle)."),
          ("Trong phòng thực hành Hóa học tiếng Anh, dụng cụ 'Graduated Cylinder' tương ứng với:", ["Đèn cồn", "Ống đong chia vạch đo thể tích chất lỏng", "Bình tam giác", "Kẹp gỗ"], 1, "Graduated cylinder = ống đong chia vạch; Erlenmeyer flask = bình tam giác."),
          ("Cụm từ 'Conservation of Elements / Mass' trong phương trình phản ứng có nghĩa là:", ["Sự bay hơi dung môi", "Định luật bảo toàn nguyên tố / khối lượng", "Sự tăng nhiệt độ", "Phản ứng chưa kiểm chứng"], 1, "Conservation = sự bảo toàn.")]),
        ("EXT-HI02", "history", "vietnam_history", 11, "Sa bàn Chiến dịch Điện Biên Phủ 1954 & Địa hình lòng chảo (K02)", "MR01_Ext_HistoryTerrainDiorama",
         [("Chiến dịch Điện Biên Phủ năm 1954 toàn thắng vào ngày tháng năm nào?", ["19/08/1945", "07/05/1954", "30/04/1975", "02/09/1945"], 1, "Chiều ngày 07/05/1954, lá cờ Quyết chiến Quyết thắng tung bay trên nóc hầm tướng De Castries."),
          ("Phương châm tác chiến chiến lược được Đại tướng Võ Nguyên Giáp quyết định chuyển đổi tại Điện Biên Phủ là:", ["Đánh nhanh, thắng nhanh sang Đánh chắc, tiến chắc", "Phòng ngự bị động", "Rút toàn bộ pháo binh về đồng bằng", "Chỉ đánh ban ngày"], 0, "Quyết định chuyển sang 'Đánh chắc, tiến chắc' bảo đảm thắng lợi chắc chắn trước tập đoàn cứ điểm."),
          ("Đặc điểm địa hình nổi bật của Mường Thanh (Điện Biên Phủ) trên sa bàn 3D là:", ["Đồng bằng ven biển", "Thung lũng lòng chảo rộng lớn được bao bọc bởi các dãy núi cao hiểm trở", "Đảo san hô giữa đại dương", "Sa mạc cát"], 1, "Địa hình lòng chảo giúp quân ta bố trí trận địa pháo trên sườn núi khống chế sân bay và khu trung tâm.")]),
        ("EXT-HI03", "history", "vietnam_history", 10, "Chiến thắng Bạch Đằng & Nghệ thuật lợi dụng thủy triều (K02)", "MR01_Ext_HistoryTerrainDiorama",
         [("Năm 938, vị anh hùng dân tộc nào lãnh đạo trận Bạch Đằng đánh tan quân Nam Hán, mở ra thời kì độc lập tự chủ lâu dài?", ["Lý Thường Kiệt", "Ngô Quyền", "Quang Trung", "Lê Lợi"], 1, "Chiến thắng Bạch Đằng năm 938 của Ngô Quyền chấm dứt hơn một thiên niên kỉ Bắc thuộc."),
          ("Yếu tố tự nhiên then chốt được tận dụng trong trận địa cọc ngầm trên sông Bạch Đằng là:", ["Gió mùa khô", "Quy luật lên - xuống chênh lệch lớn của thủy triều cửa sông", "Băng tuyết tan", "Nhật thực"], 1, "Khi triều lên nhử thuyền giặc vượt bãi cọc ngầm; khi triều rút nhanh thuyền giặc mắc cọc và bị phản công."),
          ("Năm 1288, Hưng Đạo Đại Vương Trần Quốc Tuấn tiếp tục lập chiến công tiêu diệt đoàn thuyền lương Ô Mã Nhi trên sông Bạch Đằng trong cuộc kháng chiến chống:", ["Quân Tống", "Quân Nguyên - Mông lần thứ ba", "Quân Minh", "Quân Thanh"], 1, "Chiến thắng Bạch Đằng tháng 4/1288 đập tan ý chí xâm lược của quân Nguyên - Mông lần thứ ba.")]),
        ("EXT-AS04", "astronomy", "solar_system", 10, "Hệ Mặt Trời & Chú thích tỉ lệ khoảng cách thiên văn (K03)", "MR01_Ext_SolarSystemAnnotated",
         [("Thứ tự 4 hành tinh đất đá vòng trong tính từ Mặt Trời ra ngoài là:", ["Trái Đất, Sao Hỏa, Sao Thủy, Sao Kim", "Sao Thủy, Sao Kim, Trái Đất, Sao Hỏa", "Sao Mộc, Sao Thổ, Sao Thiên Vương, Sao Hải Vương", "Sao Kim, Trái Đất, Sao Thủy, Sao Thổ"], 1, "Bốn hành tinh nhóm Trái Đất theo thứ tự khoảng cách tăng dần: Thủy, Kim, Địa, Hỏa."),
          ("Vì sao mô hình Hệ Mặt Trời đặt trên bàn học MR bắt buộc phải gắn nhãn chú thích 'Tỉ lệ kích thước và khoảng cách mang tính minh họa'?", ["Vì hành tinh không hình cầu", "Vì nếu giữ đúng tỉ lệ thực (1 AU ≈ 107 lần đường kính Mặt Trời), khi Mặt Trời to 10 cm thì Trái Đất chỉ ~0.9 mm cách xa 10.7 m và Sao Hải Vương cách hơn 320 m", "Vì Mặt Trời nhỏ hơn Trái Đất", "Vì quỹ đạo là hình vuông"], 1, "Ghi rõ chú thích phi tỉ lệ thực giúp học sinh không hiểu lầm các hành tinh nằm sát nhau."),
          ("Đơn vị thiên văn (1 AU) được định nghĩa xấp xỉ bằng:", ["Khoảng cách từ Trái Đất đến Mặt Trăng (~384,400 km)", "Khoảng cách trung bình từ Trái Đất đến Mặt Trời (~149.6 triệu km)", "1 năm ánh sáng", "Bán kính Sao Mộc"], 1, "1 AU = 149,597,870.7 km.")]),
    ]

    assert len(specs) == 50, f"Expected 50 lessons, got {len(specs)}"
    lessons = []
    q_total = 0
    for idx, (lid, subj, dom, grade, title_vi, prefab_id, qlist) in enumerate(specs, start=1):
        questions = []
        for qi, (stem, opts, ans_idx, expl) in enumerate(qlist, start=1):
            q_total += 1
            questions.append({
                "question_id": f"{lid}-Q{qi}",
                "status": "draft",
                "stem_vi": stem,
                "options_vi": opts,
                "correct_index": ans_idx,
                "explanation_vi": expl,
            })
        lessons.append({
            "lesson_index": idx,
            "lesson_id": lid,
            "status": "draft",
            "subject": subj,
            "domain": dom,
            "grade": grade,
            "title_vi": title_vi,
            "primary_prefab": prefab_id,
            "modes": ["3D", "Kiến thức", "Mô phỏng", "Kiểm tra"],
            "questions": questions,
        })

    assert q_total == 150, f"Expected 150 questions, got {q_total}"
    payload = {
        "schema": "lang-kinh-stem-r13-curriculum-v1",
        "status": "draft",
        "editorial_notice_vi": "Dữ liệu học liệu và ngân hàng câu hỏi gắn nhãn DRAFT theo 00-QUY-UOC-R13.md, phục vụ tích hợp kỹ thuật và chờ hội đồng giáo viên nghiệm thu chính thức.",
        "lesson_count": len(lessons),
        "question_count": q_total,
        "biology_separation_verified": True,
        "lessons": lessons,
    }
    CURR_DIR.mkdir(parents=True, exist_ok=True)
    out_p = CURR_DIR / "curriculum-50lessons-150questions-draft.json"
    out_p.write_text(json.dumps(payload, indent=2, ensure_ascii=False), encoding="utf-8")
    return out_p, len(lessons), q_total


def main():
    for d in (MOD_DIR, CC0_DIR, DATA_DIR, CURR_DIR):
        d.mkdir(parents=True, exist_ok=True)

    manifest = {
        "checkpoint": "G13.3",
        "module": "Physics_Mathematics_Extended_SystemUI_50Lessons",
        "real_downloaded_cc0_assets": [],
        "procedural_lod_models": [],
    }

    # 1. Stage 7 Poly Haven CC0 Physics/Extended FBX models
    cc0_ids = [
        "retro_multimeter", "seadogs_compass", "lightbulb_01",
        "measuring_tape_01", "pocket_watch", "binoculars", "book_encyclopedia_set_01"
    ]
    for aid in cc0_ids:
        src_dir = SCRATCH_DL / "polyhaven" / aid
        if src_dir.exists():
            dst_dir = CC0_DIR / aid
            if dst_dir.exists():
                shutil.rmtree(dst_dir)
            shutil.copytree(src_dir, dst_dir)
            fbxs = list(dst_dir.glob("*.fbx"))
            if fbxs:
                f = fbxs[0]
                manifest["real_downloaded_cc0_assets"].append({
                    "id": aid,
                    "source_url": f"https://polyhaven.com/a/{aid}",
                    "license": "CC0 1.0 Universal (Public Domain)",
                    "unity_path": f.relative_to(REPO).as_posix(),
                    "bytes": f.stat().st_size,
                    "sha256": sha256_file(f),
                })

    # 2. Build 19 Physics, Math & Extended Subject LOD0/LOD1 OBJs
    manifest["procedural_lod_models"] = build_all_g13_3_meshes()

    # 3. Build 50-lesson / 150-question DRAFT dataset
    curr_path, n_les, n_q = build_50_lessons_150_questions()
    manifest["curriculum_draft"] = {
        "path": curr_path.relative_to(REPO).as_posix(),
        "status": "draft",
        "lessons": n_les,
        "questions": n_q,
        "sha256": sha256_file(curr_path),
    }

    out_m = DATA_DIR / "physics-math-g13-3-manifest.json"
    out_m.write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"[G13.3-PY] Staged {len(manifest['real_downloaded_cc0_assets'])} CC0 FBXs, "
          f"built {len(manifest['procedural_lod_models'])} LOD0/LOD1 3D models, "
          f"and {n_les} lessons / {n_q} DRAFT questions!")


if __name__ == "__main__":
    main()
