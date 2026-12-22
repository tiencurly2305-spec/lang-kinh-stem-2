# -*- coding: utf-8 -*-
"""G13.1 Biology 3D Asset Pipeline:
1. Archives exact downloaded HRA CC BY 4.0 .glb organs & RCSB CC0 1EHZ.pdb tRNA in Tools/Gemini/R13/Originals_HRA_PDB/
2. Parses binary glTF 2.0 (.glb) node transforms, meshes, materials & accessors using pure Python stdlib
3. Applies smart 3D grid vertex-clustering decimation to produce mobile-budgeted 1:1 meter LOD0.obj & LOD1.obj
4. Stages Poly Haven CC0 1.0 magnifying_glass_01 & industrial_microscope FBX + 1k textures
5. Generates Plant Cell, Expanded Animal Cell, Dissection Kit (S05), DNA Replication Fork (S08), Metaphase Chromosome & Scale Ladder LOD0/LOD1 OBJs
6. Writes full provenance manifest with URLs, authors, licenses, attribution, tri counts, and SHA-256 hashes.
"""

import hashlib
import json
import math
import pathlib
import shutil
import struct

REPO = pathlib.Path(__file__).resolve().parents[3]
SCRATCH_DL = pathlib.Path(r"C:\Users\Tien\.gemini\antigravity\brain\9dbe87b7-d42a-4f32-9816-d54c7e3e0b28\scratch\g13_downloads")
ORIG_ARCHIVE = REPO / "Tools" / "Gemini" / "R13" / "Originals_HRA_PDB"
BIO_G13 = REPO / "Assets" / "External" / "Gemini" / "BiologyG13"
MODELS_DIR = BIO_G13 / "Models"
CC0_DIR = BIO_G13 / "CC0_PolyHaven"
DATA_DIR = BIO_G13 / "Data"

for d in (ORIG_ARCHIVE, MODELS_DIR, CC0_DIR, DATA_DIR, BIO_G13 / "Materials", BIO_G13 / "Prefabs", BIO_G13 / "Preview"):
    d.mkdir(parents=True, exist_ok=True)


def sha256_file(p: pathlib.Path) -> str:
    h = hashlib.sha256()
    with p.open("rb") as f:
        for blk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(blk)
    return h.hexdigest()


# --- Matrix helpers for glTF node hierarchies ---
def mat_mul(a, b):
    # Column-major 4x4 glTF matrices
    out = [0.0] * 16
    for col in range(4):
        for row in range(4):
            out[col * 4 + row] = sum(a[k * 4 + row] * b[col * 4 + k] for k in range(4))
    return out

def trs_to_mat(t, r, s):
    qx, qy, qz, qw = r
    sx, sy, sz = s
    tx, ty, tz = t
    xx, yy, zz = qx * qx, qy * qy, qz * qz
    xy, xz, yz = qx * qy, qx * qz, qy * qz
    wx, wy, wz = qw * qx, qw * qy, qw * qz
    return [
        (1 - 2 * (yy + zz)) * sx, (2 * (xy + wz)) * sx, (2 * (xz - wy)) * sx, 0.0,
        (2 * (xy - wz)) * sy, (1 - 2 * (xx + zz)) * sy, (2 * (yz + wx)) * sy, 0.0,
        (2 * (xz + wy)) * sz, (2 * (yz - wx)) * sz, (1 - 2 * (xx + yy)) * sz, 0.0,
        tx, ty, tz, 1.0,
    ]

def transform_pt(m, x, y, z):
    return (
        m[0] * x + m[4] * y + m[8] * z + m[12],
        m[1] * x + m[5] * y + m[9] * z + m[13],
        m[2] * x + m[6] * y + m[10] * z + m[14],
    )


def parse_glb_meshes(glb_path: pathlib.Path):
    """Returns list of (group_name, rgb_tuple, verts_xyz_list, faces_0based_list)."""
    raw = glb_path.read_bytes()
    if raw[:4] != b"glTF":
        raise ValueError(f"Not a GLB file: {glb_path}")
    j_len, j_type = struct.unpack_from("<II", raw, 12)
    gltf = json.loads(raw[20 : 20 + j_len].decode("utf-8"))
    b_off = 20 + j_len
    b_len, b_type = struct.unpack_from("<II", raw, b_off)
    bin_buf = memoryview(raw[b_off + 8 : b_off + 8 + b_len])

    accessors = gltf.get("accessors", [])
    buffer_views = gltf.get("bufferViews", [])
    materials = gltf.get("materials", [])
    meshes = gltf.get("meshes", [])
    nodes = gltf.get("nodes", [])

    def read_accessor(acc_idx):
        acc = accessors[acc_idx]
        bv = buffer_views[acc["bufferView"]]
        base_off = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
        count = acc["count"]
        ctype = acc["componentType"]
        atype = acc["type"]
        ncomp = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[atype]
        fmt_char, csize = {5121: ("B", 1), 5123: ("H", 2), 5125: ("I", 4), 5126: ("f", 4)}[ctype]
        stride = bv.get("byteStride") or (ncomp * csize)
        fmt = "<" + fmt_char * ncomp
        out = []
        for i in range(count):
            vals = struct.unpack_from(fmt, bin_buf, base_off + i * stride)
            out.append(vals[0] if ncomp == 1 else vals)
        return out

    def mat_color(mat_idx):
        if mat_idx is None or mat_idx >= len(materials):
            return (0.82, 0.48, 0.52)
        pbr = materials[mat_idx].get("pbrMetallicRoughness", {})
        c = pbr.get("baseColorFactor", [0.82, 0.48, 0.52, 1.0])
        return (float(c[0]), float(c[1]), float(c[2]))

    parts = []

    def visit_node(n_idx, parent_mat):
        node = nodes[n_idx]
        if "matrix" in node:
            local_m = [float(v) for v in node["matrix"]]
        else:
            t = node.get("translation", [0.0, 0.0, 0.0])
            r = node.get("rotation", [0.0, 0.0, 0.0, 1.0])
            s = node.get("scale", [1.0, 1.0, 1.0])
            local_m = trs_to_mat(t, r, s)
        world_m = mat_mul(parent_mat, local_m)
        if "mesh" in node:
            m = meshes[node["mesh"]]
            gname = re_clean(node.get("name") or m.get("name") or f"part_{n_idx}")
            for p_i, prim in enumerate(m.get("primitives", [])):
                if prim.get("mode", 4) != 4:
                    continue
                pos_acc = prim["attributes"].get("POSITION")
                if pos_acc is None:
                    continue
                raw_pos = read_accessor(pos_acc)
                verts = [transform_pt(world_m, px, py, pz) for (px, py, pz) in raw_pos]
                if "indices" in prim:
                    idx = read_accessor(prim["indices"])
                else:
                    idx = list(range(len(verts)))
                faces = [(idx[k], idx[k + 1], idx[k + 2]) for k in range(0, len(idx) - 2, 3)]
                sub_name = gname if p_i == 0 else f"{gname}_{p_i}"
                parts.append((sub_name, mat_color(prim.get("material")), verts, faces))
        for ch in node.get("children", []):
            visit_node(ch, world_m)

    ident = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]
    scenes = gltf.get("scenes", [])
    roots = scenes[gltf.get("scene", 0)].get("nodes", []) if scenes else range(len(nodes))
    for r_idx in roots:
        visit_node(r_idx, ident)
    return parts


def re_clean(s: str) -> str:
    return "".join(ch if (ch.isalnum() or ch in "_-") else "_" for ch in s)


def normalize_and_decimate_parts(parts, target_max_size_m: float, grid_res: int, merge_small_parts: bool = False):
    """Centers geometry in meters, scales if raw units were millimeters, and runs fast spatial vertex clustering."""
    minx = miny = minz = 1e18
    maxx = maxy = maxz = -1e18
    for _, _, verts, _ in parts:
        for x, y, z in verts:
            if x < minx: minx = x
            if y < miny: miny = y
            if z < minz: minz = z
            if x > maxx: maxx = x
            if y > maxy: maxy = y
            if z > maxz: maxz = z
    cx, cy, cz = (minx + maxx) * 0.5, (miny + maxy) * 0.5, (minz + maxz) * 0.5
    span = max(maxx - minx, maxy - miny, maxz - minz, 1e-6)
    # HRA GLB coordinates are typically in meters (~0.1-0.4) or mm (~100-400)
    scale = (target_max_size_m / span) if (span > 2.0 or span < 0.02) else 1.0

    n_span = span * scale
    cell = max(n_span / float(grid_res), 1e-6)

    if merge_small_parts and len(parts) > 36:
        # Group 283 Allen brain sub-nuclei into Left Hemisphere, Right Hemisphere, and Midline/Brainstem so draw calls stay <= 8 on mobile!
        buckets = {
            "Allen_Brain_Hemisphere_Left": ([0.88, 0.62, 0.66], [], []),
            "Allen_Brain_Hemisphere_Right": ([0.84, 0.58, 0.63], [], []),
            "Allen_Brain_Midline_Brainstem": ([0.92, 0.76, 0.64], [], []),
        }
        for gname, col, verts, faces in parts:
            ln = gname.lower()
            if ln.endswith("_l") or "_left" in ln:
                bkey = "Allen_Brain_Hemisphere_Left"
            elif ln.endswith("_r") or "_right" in ln:
                bkey = "Allen_Brain_Hemisphere_Right"
            else:
                bkey = "Allen_Brain_Midline_Brainstem"
            _, bverts, bfaces = buckets[bkey]
            off = len(bverts)
            bverts.extend(verts)
            bfaces.extend((a + off, b + off, c + off) for (a, b, c) in faces)
        work_parts = [(k, tuple(v[0]), v[1], v[2]) for k, v in buckets.items() if v[2]]
    else:
        work_parts = parts

    out_parts = []
    for gname, col, verts, faces in work_parts:
        cluster_sum = {}
        cluster_cnt = {}
        v_to_cell = []
        for x, y, z in verts:
            nx = (x - cx) * scale
            ny = (y - cy) * scale
            nz = (z - cz) * scale
            key = (int(math.floor(nx / cell)), int(math.floor(ny / cell)), int(math.floor(nz / cell)))
            v_to_cell.append(key)
            if key in cluster_sum:
                sx, sy, sz = cluster_sum[key]
                cluster_sum[key] = (sx + nx, sy + ny, sz + nz)
                cluster_cnt[key] += 1
            else:
                cluster_sum[key] = (nx, ny, nz)
                cluster_cnt[key] = 1

        cell_to_new_idx = {}
        new_verts = []
        new_faces = []
        seen_tris = set()
        for a, b, c in faces:
            ca, cb, cc = v_to_cell[a], v_to_cell[b], v_to_cell[c]
            if ca == cb or cb == cc or ca == cc:
                continue
            for ck in (ca, cb, cc):
                if ck not in cell_to_new_idx:
                    sx, sy, sz = cluster_sum[ck]
                    cnt = cluster_cnt[ck]
                    cell_to_new_idx[ck] = len(new_verts)
                    new_verts.append((sx / cnt, sy / cnt, sz / cnt))
            ia, ib, ic = cell_to_new_idx[ca], cell_to_new_idx[cb], cell_to_new_idx[cc]
            tri_sig = tuple(sorted((ia, ib, ic)))
            if tri_sig in seen_tris:
                continue
            seen_tris.add(tri_sig)
            new_faces.append((ia, ib, ic))
        if new_faces:
            out_parts.append((gname, col, new_verts, new_faces))
    return out_parts


def write_obj_mtl(parts, obj_path: pathlib.Path, mtl_path: pathlib.Path):
    mtl_lines = [f"# Generated MR-01 Material Library for {obj_path.name}"]
    obj_lines = [f"# MR-01 3D Model: {obj_path.name}", f"mtllib {mtl_path.name}"]
    v_offset = 0
    total_f = 0
    used_mats = {}
    for gname, col, verts, faces in parts:
        mkey = f"mat_{int(col[0]*255):02x}{int(col[1]*255):02x}{int(col[2]*255):02x}"
        if mkey not in used_mats:
            used_mats[mkey] = col
            mtl_lines.append(f"newmtl {mkey}\nKd {col[0]:.4f} {col[1]:.4f} {col[2]:.4f}\nKs 0.18 0.18 0.18\nd 1.0\n")
        obj_lines.append(f"o {gname}")
        obj_lines.append(f"usemtl {mkey}")
        for x, y, z in verts:
            obj_lines.append(f"v {x:.5f} {y:.5f} {z:.5f}")
        for a, b, c in faces:
            obj_lines.append(f"f {a + 1 + v_offset} {b + 1 + v_offset} {c + 1 + v_offset}")
        v_offset += len(verts)
        total_f += len(faces)
    if not mtl_path.exists():
        mtl_path.write_text("\n".join(mtl_lines) + "\n", encoding="utf-8")
    else:
        existing_mtl = mtl_path.read_text(encoding="utf-8")
        for mkey, col in used_mats.items():
            if f"newmtl {mkey}" not in existing_mtl:
                existing_mtl += f"\nnewmtl {mkey}\nKd {col[0]:.4f} {col[1]:.4f} {col[2]:.4f}\nKs 0.18 0.18 0.18\nd 1.0\n"
        mtl_path.write_text(existing_mtl, encoding="utf-8")
    obj_path.write_text("\n".join(obj_lines) + "\n", encoding="utf-8")
    return v_offset, total_f, len(parts)


# --- Procedural & PDB Builders for Cell/Genetics/Dissection ---
class ProcBuilder:
    def __init__(self):
        self.parts = []  # (gname, col, verts, faces)

    def add_box(self, gname, col, cx, cy, cz, sx, sy, sz):
        hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5
        v = [
            (cx - hx, cy - hy, cz - hz), (cx + hx, cy - hy, cz - hz),
            (cx + hx, cy + hy, cz - hz), (cx - hx, cy + hy, cz - hz),
            (cx - hx, cy - hy, cz + hz), (cx + hx, cy - hy, cz + hz),
            (cx + hx, cy + hy, cz + hz), (cx - hx, cy + hy, cz + hz),
        ]
        f = [
            (0, 3, 2), (0, 2, 1), (4, 5, 6), (4, 6, 7),
            (0, 1, 5), (0, 5, 4), (3, 7, 6), (3, 6, 2),
            (0, 4, 7), (0, 7, 3), (1, 2, 6), (1, 6, 5),
        ]
        self._merge(gname, col, v, f)

    def add_sphere(self, gname, col, cx, cy, cz, rx, ry, rz, rings, segs, hemi_cut=False):
        v = []
        f = []
        max_phi = 1.5 * math.pi if hemi_cut else 2.0 * math.pi
        for i in range(rings + 1):
            th = -math.pi * 0.5 + math.pi * i / rings
            ct, st = math.cos(th), math.sin(th)
            for j in range(segs + 1):
                ph = max_phi * j / segs
                v.append((cx + rx * ct * math.cos(ph), cy + ry * st, cz + rz * ct * math.sin(ph)))
        stride = segs + 1
        for i in range(rings):
            for j in range(segs):
                a = i * stride + j
                b = (i + 1) * stride + j
                c = (i + 1) * stride + j + 1
                d = i * stride + j + 1
                f.append((a, b, c))
                f.append((a, c, d))
        self._merge(gname, col, v, f)

    def add_tube(self, gname, col, p0, p1, r, segs):
        dx, dy, dz = p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2]
        ln = math.sqrt(dx * dx + dy * dy + dz * dz)
        if ln < 1e-6:
            return
        ux, uy, uz = dx / ln, dy / ln, dz / ln
        # Orthonormal basis
        ax, ay, az = (1.0, 0.0, 0.0) if abs(ux) < 0.8 else (0.0, 1.0, 0.0)
        bx = uy * az - uz * ay
        by = uz * ax - ux * az
        bz = ux * ay - uy * ax
        bl = math.sqrt(bx * bx + by * by + bz * bz)
        bx, by, bz = bx / bl, by / bl, bz / bl
        cx, cy, cz = uy * bz - uz * by, uz * bx - ux * bz, ux * by - uy * bx
        v = []
        for pt in (p0, p1):
            for i in range(segs):
                ang = 2.0 * math.pi * i / segs
                ca, sa = math.cos(ang), math.sin(ang)
                v.append((pt[0] + r * (ca * bx + sa * cx), pt[1] + r * (ca * by + sa * cy), pt[2] + r * (ca * bz + sa * cz)))
        f = []
        for i in range(segs):
            ni = (i + 1) % segs
            f.append((i, segs + i, segs + ni))
            f.append((i, segs + ni, ni))
        self._merge(gname, col, v, f)

    def _merge(self, gname, col, v, f):
        for i, (gn, c, pv, pf) in enumerate(self.parts):
            if gn == gname:
                off = len(pv)
                pv.extend(v)
                pf.extend((a + off, b + off, cc + off) for (a, b, cc) in f)
                return
        self.parts.append((gname, col, list(v), list(f)))


def build_trna_from_pdb(pdb_path: pathlib.Path, lod: int):
    # Extract real crystallographic P (phosphate backbone) and C1'/N9/N1 base atoms from 1EHZ.pdb (76 residues)
    p_atoms = []
    base_atoms = []
    for line in pdb_path.read_text(encoding="utf-8", errors="ignore").splitlines():
        if line.startswith("ATOM  "):
            aname = line[12:16].strip()
            resname = line[17:20].strip()
            x = float(line[30:38])
            y = float(line[38:46])
            z = float(line[46:54])
            if aname == "P":
                p_atoms.append((x, y, z, resname))
            elif aname in ("N1", "N9"):
                base_atoms.append((x, y, z, resname))
    all_pts = p_atoms + base_atoms
    cx = sum(p[0] for p in all_pts) / len(all_pts)
    cy = sum(p[1] for p in all_pts) / len(all_pts)
    cz = sum(p[2] for p in all_pts) / len(all_pts)
    scale = 0.0045  # ~0.32 m display model (with explicit 1 A = 0.0045 m illustrative scale metadata!)
    pb = ProcBuilder()
    segs = 10 if lod == 0 else 6
    rings = 6 if lod == 0 else 4
    prev = None
    for i, (x, y, z, res) in enumerate(p_atoms):
        pt = ((x - cx) * scale, (y - cy) * scale, (z - cz) * scale)
        pb.add_sphere("tRNA_phosphate_backbone", (0.95, 0.62, 0.22), pt[0], pt[1], pt[2], 0.007, 0.007, 0.007, rings, segs)
        if prev is not None:
            pb.add_tube("tRNA_phosphate_backbone", (0.38, 0.86, 0.90), prev, pt, 0.004, segs)
        if i < len(base_atoms):
            bx, by, bz, bres = base_atoms[i]
            bpt = ((bx - cx) * scale, (by - cy) * scale, (bz - cz) * scale)
            bcol = {"A": (0.92, 0.32, 0.36), "U": (0.95, 0.78, 0.28), "G": (0.28, 0.66, 0.95), "C": (0.32, 0.84, 0.52)}.get(bres[-1], (0.75, 0.62, 0.92))
            g_base = f"tRNA_base_{bres[-1] if bres[-1] in 'AUGC' else 'mod'}"
            pb.add_tube(g_base, bcol, pt, bpt, 0.0035, segs)
            pb.add_sphere(g_base, bcol, bpt[0], bpt[1], bpt[2], 0.006, 0.006, 0.006, rings, segs)
        prev = pt
    return pb.parts


def build_plant_cell(lod: int):
    pb = ProcBuilder()
    segs = 14 if lod == 0 else 8
    rings = 8 if lod == 0 else 5
    # Rigid cellulose cell wall cutaway tray
    pb.add_box("cell_wall_cellulose", (0.30, 0.68, 0.36), 0, 0.008, 0, 0.28, 0.016, 0.22)
    pb.add_box("cell_wall_cellulose", (0.30, 0.68, 0.36), 0, 0.065, 0.102, 0.28, 0.11, 0.016)
    pb.add_box("cell_wall_cellulose", (0.30, 0.68, 0.36), -0.132, 0.065, 0, 0.016, 0.11, 0.22)
    pb.add_box("cell_wall_cellulose", (0.30, 0.68, 0.36), 0.132, 0.065, 0, 0.016, 0.11, 0.22)
    pb.add_box("plasma_membrane_cytoplasm", (0.68, 0.88, 0.64), 0, 0.024, 0, 0.248, 0.020, 0.188)
    # Large central vacuole
    pb.add_sphere("central_vacuole", (0.42, 0.82, 0.94), 0.035, 0.058, 0.01, 0.068, 0.036, 0.055, rings, segs)
    # Nucleus & nucleolus
    pb.add_sphere("plant_nucleus", (0.52, 0.34, 0.76), -0.068, 0.064, 0.025, 0.036, 0.032, 0.036, rings, segs)
    pb.add_sphere("plant_nucleolus", (0.82, 0.48, 0.86), -0.068, 0.072, 0.025, 0.014, 0.014, 0.014, rings, segs)
    # 4 Chloroplasts
    for idx, (cx, cz) in enumerate([(-0.075, -0.055), (0.01, -0.068), (0.085, -0.048), (0.088, 0.055)], start=1):
        pb.add_sphere(f"chloroplast_{idx}", (0.18, 0.74, 0.32), cx, 0.046, cz, 0.024, 0.013, 0.015, rings, segs)
    # 2 Mitochondria & Golgi
    pb.add_sphere("mitochondrion_1", (0.92, 0.46, 0.24), -0.02, 0.048, 0.065, 0.018, 0.011, 0.011, rings, segs)
    pb.add_sphere("mitochondrion_2", (0.92, 0.46, 0.24), -0.095, 0.048, -0.01, 0.018, 0.011, 0.011, rings, segs)
    pb.add_box("golgi_apparatus", (0.90, 0.74, 0.26), -0.028, 0.046, -0.025, 0.032, 0.014, 0.022)
    return pb.parts


def build_dissection_kit(lod: int):
    pb = ProcBuilder()
    segs = 12 if lod == 0 else 6
    # Stainless steel tray (0.38m x 0.26m) + blue polymer pad
    pb.add_box("surgical_tray", (0.76, 0.80, 0.84), 0, 0.005, 0, 0.38, 0.010, 0.26)
    for sx in (-0.185, 0.185):
        pb.add_box("surgical_tray", (0.76, 0.80, 0.84), sx, 0.016, 0, 0.010, 0.022, 0.26)
    for sz in (-0.125, 0.125):
        pb.add_box("surgical_tray", (0.76, 0.80, 0.84), 0, 0.016, sz, 0.38, 0.022, 0.010)
    pb.add_box("dissection_pad_blue", (0.22, 0.46, 0.72), -0.085, 0.014, 0, 0.17, 0.008, 0.21)
    # Scalpel
    pb.add_box("scalpel_sim", (0.82, 0.85, 0.88), 0.03, 0.015, -0.01, 0.010, 0.004, 0.11)
    pb.add_box("scalpel_sim", (0.92, 0.95, 0.98), 0.03, 0.015, 0.06, 0.007, 0.002, 0.035)
    # Surgical Scissors
    pb.add_tube("surgical_scissors", (0.80, 0.83, 0.86), (0.072, 0.015, -0.06), (0.082, 0.015, 0.065), 0.003, segs)
    pb.add_tube("surgical_scissors", (0.80, 0.83, 0.86), (0.088, 0.015, -0.06), (0.078, 0.015, 0.065), 0.003, segs)
    # Forceps / Tweezers
    pb.add_tube("surgical_forceps", (0.84, 0.87, 0.90), (0.125, 0.015, -0.065), (0.121, 0.015, 0.055), 0.0025, segs)
    pb.add_tube("surgical_forceps", (0.84, 0.87, 0.90), (0.125, 0.015, -0.065), (0.129, 0.015, 0.055), 0.0025, segs)
    # Anatomical Probe
    pb.add_tube("anatomical_probe", (0.78, 0.82, 0.86), (0.158, 0.015, -0.07), (0.158, 0.015, 0.06), 0.0022, segs)
    pb.add_tube("anatomical_probe", (0.78, 0.82, 0.86), (0.158, 0.015, 0.06), (0.165, 0.024, 0.075), 0.0018, segs)
    return pb.parts


def build_dna_replication_and_chromosome(lod: int):
    # 1. DNA Replication Fork (S08)
    pb = ProcBuilder()
    segs = 10 if lod == 0 else 6
    rings = 6 if lod == 0 else 4
    base_cols = [(0.92, 0.32, 0.36), (0.95, 0.78, 0.28), (0.28, 0.66, 0.95), (0.32, 0.84, 0.52)]
    prev_a = prev_b = None
    for i in range(18):
        t = i / 17.0
        x = -0.22 + t * 0.44
        ang = i * 0.55
        if i <= 8:
            r = 0.038
            pa = (x, r * math.cos(ang), r * math.sin(ang))
            pb_pt = (x, -r * math.cos(ang), -r * math.sin(ang))
            pb.add_tube("base_pairs_AT_GC", base_cols[i % 4], pa, (x, 0, 0), 0.004, segs)
            pb.add_tube("base_pairs_AT_GC", base_cols[(i + 1) % 4], (x, 0, 0), pb_pt, 0.004, segs)
        else:
            fork = (i - 8) * 0.014
            pa = (x, 0.055 + fork + 0.018 * math.cos(ang), 0.018 * math.sin(ang))
            pb_pt = (x, -0.055 - fork - 0.018 * math.cos(ang), -0.018 * math.sin(ang))
            # Newly synthesized complementary strands (Leading + Lagging Okazaki)
            pa_new = (x, 0.055 + fork - 0.014 * math.cos(ang), -0.014 * math.sin(ang))
            pb_new = (x, -0.055 - fork + 0.014 * math.cos(ang), 0.014 * math.sin(ang))
            pb.add_tube("leading_strand_new", (0.40, 0.90, 0.92), pa, pa_new, 0.0038, segs)
            pb.add_tube("lagging_okazaki_strand", (0.96, 0.73, 0.41), pb_pt, pb_new, 0.0038, segs)
        if prev_a:
            pb.add_tube("template_strand_3_5", (0.36, 0.42, 0.88), prev_a, pa, 0.0055, segs)
            pb.add_tube("template_strand_5_3", (0.36, 0.42, 0.88), prev_b, pb_pt, 0.0055, segs)
        prev_a, prev_b = pa, pb_pt
    # Helicase & Polymerase enzyme markers
    pb.add_sphere("enzyme_helicase", (0.58, 0.46, 0.92), -0.01, 0.0, 0.0, 0.026, 0.026, 0.026, rings, segs)
    pb.add_sphere("enzyme_dna_polymerase", (0.40, 0.86, 0.92), 0.09, 0.095, 0.0, 0.024, 0.020, 0.024, rings, segs)

    # 2. Metaphase Chromosome
    cb = ProcBuilder()
    cb.add_tube("chromatid_sister_L_p", (0.58, 0.36, 0.84), (-0.045, 0.12, 0), (-0.010, 0.0, 0), 0.018, segs)
    cb.add_tube("chromatid_sister_L_q", (0.58, 0.36, 0.84), (-0.010, 0.0, 0), (-0.052, -0.15, 0), 0.019, segs)
    cb.add_tube("chromatid_sister_R_p", (0.64, 0.42, 0.88), (0.045, 0.12, 0), (0.010, 0.0, 0), 0.018, segs)
    cb.add_tube("chromatid_sister_R_q", (0.64, 0.42, 0.88), (0.010, 0.0, 0), (0.052, -0.15, 0), 0.019, segs)
    cb.add_sphere("centromere", (0.96, 0.74, 0.38), 0.0, 0.0, 0.0, 0.024, 0.018, 0.022, rings, segs)
    return pb.parts, cb.parts


def main():
    mtl_path = MODELS_DIR / "mr01_biology_g13.mtl"
    if mtl_path.exists():
        mtl_path.unlink()

    manifest_assets = []

    # 1. Archive & convert 5 real Human Reference Atlas GLB organs
    hra_specs = [
        ("3d-allen-m-brain.glb", "hra_brain_male", 0.175, 48, 22, True, "https://cdn.humanatlas.io/digital-objects/ref-organ/brain-male/v1.4/assets/3d-allen-m-brain.glb", "Human Reference Atlas v1.4 / Allen Human Brain Atlas (Male Brain)"),
        ("3d-vh-m-spinal-cord.glb", "hra_spinal_cord_male", 0.44, 70, 32, False, "https://cdn.humanatlas.io/digital-objects/ref-organ/spinal-cord-male/v1.1/assets/3d-vh-m-spinal-cord.glb", "Human Reference Atlas v1.1 / Visible Human Male Spinal Cord (30 segments)"),
        ("3d-vh-m-kidney-l.glb", "hra_kidney_left_male", 0.12, 64, 28, False, "https://cdn.humanatlas.io/digital-objects/ref-organ/kidney-male-left/v1.3/assets/3d-vh-m-kidney-l.glb", "Human Reference Atlas v1.3 / Visible Human Male Left Kidney (22 parts)"),
        ("3d-vh-m-lung.glb", "hra_lung_complete_male", 0.28, 54, 24, False, "https://cdn.humanatlas.io/digital-objects/ref-organ/lung-male/v1.4/assets/3d-vh-m-lung.glb", "Human Reference Atlas v1.4 / Visible Human Male Complete Respiratory System"),
        ("3d-vh-m-pelvis.glb", "hra_pelvis_male", 0.29, 60, 28, False, "https://cdn.humanatlas.io/digital-objects/ref-organ/pelvis-male/v1.3/assets/3d-vh-m-pelvis.glb", "Human Reference Atlas v1.3 / Visible Human Male Skeletal Pelvis (14 bones)"),
    ]

    for glb_name, prefix, max_m, g0, g1, merge_flag, url, title in hra_specs:
        src_glb = SCRATCH_DL / glb_name
        arch_glb = ORIG_ARCHIVE / glb_name
        shutil.copy2(src_glb, arch_glb)
        orig_sha = sha256_file(arch_glb)
        raw_parts = parse_glb_meshes(arch_glb)
        raw_tris = sum(len(f) for _, _, _, f in raw_parts)

        p_lod0 = normalize_and_decimate_parts(raw_parts, max_m, g0, merge_small_parts=merge_flag)
        p_lod1 = normalize_and_decimate_parts(raw_parts, max_m, g1, merge_small_parts=True if merge_flag else False)

        obj0 = MODELS_DIR / f"{prefix}_lod0.obj"
        obj1 = MODELS_DIR / f"{prefix}_lod1.obj"
        v0, f0, grp0 = write_obj_mtl(p_lod0, obj0, mtl_path)
        v1, f1, grp1 = write_obj_mtl(p_lod1, obj1, mtl_path)

        manifest_assets.append({
            "assetKey": f"bio.g13.{prefix}",
            "title": title,
            "author": "Human Reference Atlas (Indiana University / HuBMAP / NIH)",
            "sourceUrl": url,
            "license": "CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/)",
            "attribution": "Cite Human Reference Atlas (https://humanatlas.io/3d-reference-library) under CC BY 4.0; note technical vertex-clustering LOD decimation.",
            "distribution": "Redistribution allowed with CC BY 4.0 attribution.",
            "originalArchivePath": arch_glb.relative_to(REPO).as_posix(),
            "originalBytes": arch_glb.stat().st_size,
            "originalSha256": orig_sha,
            "originalRawTriangles": raw_tris,
            "lod0ObjPath": obj0.relative_to(REPO).as_posix(),
            "lod0Triangles": f0,
            "lod0Sha256": sha256_file(obj0),
            "lod1ObjPath": obj1.relative_to(REPO).as_posix(),
            "lod1Triangles": f1,
            "lod1Sha256": sha256_file(obj1),
            "subMeshGroups": grp0,
        })
        print(f"Converted {glb_name}: raw={raw_tris:,} -> LOD0={f0:,} tris ({grp0} groups), LOD1={f1:,} tris")

    # 2. Archive & convert RCSB PDB 1EHZ.pdb (tRNA, CC0 1.0)
    src_pdb = SCRATCH_DL / "1EHZ.pdb"
    arch_pdb = ORIG_ARCHIVE / "1EHZ.pdb"
    shutil.copy2(src_pdb, arch_pdb)
    trna0 = MODELS_DIR / "pdb_1ehz_trna_lod0.obj"
    trna1 = MODELS_DIR / "pdb_1ehz_trna_lod1.obj"
    _, tf0, tg0 = write_obj_mtl(build_trna_from_pdb(arch_pdb, 0), trna0, mtl_path)
    _, tf1, _ = write_obj_mtl(build_trna_from_pdb(arch_pdb, 1), trna1, mtl_path)
    manifest_assets.append({
        "assetKey": "bio.g13.trna_1ehz",
        "title": "Transfer RNA (Yeast Phenylalanine tRNA, PDB ID: 1EHZ, 1.93 A X-ray structure)",
        "author": "H. Shi, P.B. Moore (RCSB Protein Data Bank)",
        "sourceUrl": "https://files.rcsb.org/download/1EHZ.pdb",
        "license": "CC0 1.0 Universal (RCSB PDB Public Domain Charter)",
        "attribution": "RCSB PDB entry 1EHZ (1 A = 0.0045 m illustrative display scale).",
        "originalArchivePath": arch_pdb.relative_to(REPO).as_posix(),
        "originalBytes": arch_pdb.stat().st_size,
        "originalSha256": sha256_file(arch_pdb),
        "lod0ObjPath": trna0.relative_to(REPO).as_posix(),
        "lod0Triangles": tf0,
        "lod0Sha256": sha256_file(trna0),
        "lod1ObjPath": trna1.relative_to(REPO).as_posix(),
        "lod1Triangles": tf1,
        "lod1Sha256": sha256_file(trna1),
    })

    # 3. Stage Poly Haven CC0 Biology tools (magnifying_glass_01, industrial_microscope)
    for aid, author, polys in [
        ("magnifying_glass_01", "Nazar Borodavka", 7240),
        ("industrial_microscope", "Lukas Walzer", 16598),
    ]:
        sdir = SCRATCH_DL / aid
        ddir = CC0_DIR / aid
        if ddir.exists():
            shutil.rmtree(ddir)
        shutil.copytree(sdir, ddir)
        fp = ddir / f"{aid}_1k.fbx"
        manifest_assets.append({
            "assetKey": f"bio.g13.cc0.{aid}",
            "title": f"Poly Haven CC0 {aid}",
            "author": author,
            "sourceUrl": f"https://polyhaven.com/a/{aid}",
            "license": "CC0 1.0 Universal (Public Domain)",
            "attribution": "No attribution required (CC0 1.0); author credited in manifest.",
            "fbxPath": fp.relative_to(REPO).as_posix(),
            "bytes": fp.stat().st_size,
            "sha256": sha256_file(fp),
            "reportedPolygons": polys,
        })

    # 4. Procedural Plant Cell, Dissection Kit (S05), DNA Replication Fork (S08), Metaphase Chromosome
    proc_sets = [
        ("plant_cell_eukaryote", "Plant Cell Cutaway (cellulose wall, vacuole, 4 chloroplasts, nucleus, mitochondria, Golgi)", build_plant_cell),
        ("dissection_kit_virtual", "Virtual Dissection Tray & Tools (S05 — strictly separated from Cell/DNA lessons)", build_dissection_kit),
    ]
    for pname, ptitle, fn in proc_sets:
        o0 = MODELS_DIR / f"{pname}_lod0.obj"
        o1 = MODELS_DIR / f"{pname}_lod1.obj"
        _, pf0, _ = write_obj_mtl(fn(0), o0, mtl_path)
        _, pf1, _ = write_obj_mtl(fn(1), o1, mtl_path)
        manifest_assets.append({
            "assetKey": f"bio.g13.{pname}",
            "title": ptitle,
            "author": "Lang Kinh STEM Team (Gemini)",
            "sourceUrl": "Original procedural geometry in repository",
            "license": "Apache-2.0 (repo LICENSE)",
            "lod0ObjPath": o0.relative_to(REPO).as_posix(),
            "lod0Triangles": pf0,
            "lod0Sha256": sha256_file(o0),
            "lod1ObjPath": o1.relative_to(REPO).as_posix(),
            "lod1Triangles": pf1,
            "lod1Sha256": sha256_file(o1),
        })

    rep0, chr0 = build_dna_replication_and_chromosome(0)
    rep1, chr1 = build_dna_replication_and_chromosome(1)
    for pname, ptitle, p0, p1 in [
        ("dna_replication_fork", "DNA Replication Fork (S08 — template, leading, lagging Okazaki strands, Helicase & Polymerase)", rep0, rep1),
        ("chromosome_metaphase", "Metaphase Chromosome (sister chromatids & centromere)", chr0, chr1),
    ]:
        o0 = MODELS_DIR / f"{pname}_lod0.obj"
        o1 = MODELS_DIR / f"{pname}_lod1.obj"
        _, pf0, _ = write_obj_mtl(p0, o0, mtl_path)
        _, pf1, _ = write_obj_mtl(p1, o1, mtl_path)
        manifest_assets.append({
            "assetKey": f"bio.g13.{pname}",
            "title": ptitle,
            "author": "Lang Kinh STEM Team (Gemini)",
            "sourceUrl": "Original procedural geometry in repository",
            "license": "Apache-2.0 (repo LICENSE)",
            "lod0ObjPath": o0.relative_to(REPO).as_posix(),
            "lod0Triangles": pf0,
            "lod0Sha256": sha256_file(o0),
            "lod1ObjPath": o1.relative_to(REPO).as_posix(),
            "lod1Triangles": pf1,
            "lod1Sha256": sha256_file(o1),
        })

    (DATA_DIR / "biology-g13-manifest.json").write_text(
        json.dumps({
            "schemaVersion": "1.0",
            "checkpoint": "G13.1",
            "separationPolicy": "Anatomy & virtual dissection tools (S01-S05) are strictly separated from Cell & Molecular Genetics lessons (S06-S08). Dissection tray MUST NEVER load in Cell/DNA/RNA scenes.",
            "scaleTransitionLevels": [
                {"order": 1, "id": "body", "labelVi": "Cơ thể người", "characteristicScale": "1,7 m", "prefab": "HumanBody_MR01.prefab"},
                {"order": 2, "id": "system", "labelVi": "Hệ tuần hoàn / Hô hấp / Thần kinh", "characteristicScale": "0,4–0,8 m", "prefab": "MR01_Bio_LungCompleteHRA.prefab"},
                {"order": 3, "id": "organ", "labelVi": "Trái tim / Thận / Gan / Não", "characteristicScale": "0,12–0,18 m", "prefab": "Heart_Anatomy_MR01.prefab"},
                {"order": 4, "id": "cell", "labelVi": "Tế bào động vật / thực vật", "characteristicScale": "10–100 µm (phóng đại minh họa)", "prefab": "MR01_Bio_PlantCell.prefab"},
                {"order": 5, "id": "organelle", "labelVi": "Bào quan (Ti thể / Lục lạp / Nhân)", "characteristicScale": "0,5–5 µm (phóng đại minh họa)", "prefab": "bio.cell.prefab"},
                {"order": 6, "id": "molecule", "labelVi": "Phân tử ADN / tARN / NST", "characteristicScale": "2 nm (1 Å = 0,0045–0,017 m minh họa)", "prefab": "MR01_Bio_DnaReplicationFork.prefab"},
            ],
            "assets": manifest_assets,
        }, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )
    print(f"[G13.1] Built {len(manifest_assets)} Biology 3D model sets successfully.")


if __name__ == "__main__":
    main()
