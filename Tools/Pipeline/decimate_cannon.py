"""把 190 万三角的 PBR 离子炮减到 ~1 万面，并从原网格传回 UV / 法线。

减面用 fast_simplification 的四边形坍缩（只处理位置）。
UV 和法线按"最近的原始三角形"反算重心坐标再插值 —— 硬表面模型坍缩后
UV 接缝会合到同一个顶点，少量接缝处会有轻微拉伸，但整体能对上贴图。
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from artpath import map_in, map_out, map_prev  # noqa: E402

import numpy as np
from scipy.spatial import cKDTree
import fast_simplification
from PIL import Image

SRC = map_in(r"E:\neat\cannon_src")
OUT = map_out(r"E:\unityhud\ZombieForestVR\Assets\Resources\Weapons")
TARGET_RATIO = 0.992       # 保留 0.8%：100 万面 → 约 8000 面


def parse_obj(path):
    V, VT, VN = [], [], []
    faces_v, faces_vt, faces_vn = [], [], []
    for line in open(path, encoding="utf-8", errors="ignore"):
        if line.startswith("v "):
            V.append([float(x) for x in line.split()[1:4]])
        elif line.startswith("vt "):
            VT.append([float(x) for x in line.split()[1:3]])
        elif line.startswith("vn "):
            VN.append([float(x) for x in line.split()[1:4]])
        elif line.startswith("f "):
            vi, ti, ni = [], [], []
            for tok in line.split()[1:]:
                parts = tok.split("/")
                vi.append(int(parts[0]) - 1)
                ti.append(int(parts[1]) - 1 if len(parts) > 1 and parts[1] else 0)
                ni.append(int(parts[2]) - 1 if len(parts) > 2 and parts[2] else 0)
            for k in range(1, len(vi) - 1):          # 扇形三角化
                faces_v.append((vi[0], vi[k], vi[k + 1]))
                faces_vt.append((ti[0], ti[k], ti[k + 1]))
                faces_vn.append((ni[0], ni[k], ni[k + 1]))
    return (np.array(V, np.float64), np.array(VT, np.float64), np.array(VN, np.float64),
            np.array(faces_v, np.int64), np.array(faces_vt, np.int64), np.array(faces_vn, np.int64))


def closest_bary(p, a, b, c):
    """向量化：点 p 到三角形 abc 的最近点重心坐标。"""
    ab, ac = b - a, c - a
    ap = p - a
    d1 = (ab * ap).sum(1)
    d2 = (ac * ap).sum(1)
    bp = p - b
    d3 = (ab * bp).sum(1)
    d4 = (ac * bp).sum(1)
    cp = p - c
    d5 = (ab * cp).sum(1)
    d6 = (ac * cp).sum(1)

    vc = d1 * d4 - d3 * d2
    vb = d5 * d2 - d1 * d6
    va = d3 * d6 - d5 * d4

    u = np.zeros(len(p)); v = np.zeros(len(p)); w = np.zeros(len(p))

    m = (d1 <= 0) & (d2 <= 0); u[m] = 1
    m2 = (d3 >= 0) & (d4 <= d3); v[m2] = 1; u[m2] = 0
    m3 = (vc <= 0) & (d1 >= 0) & (d3 <= 0)
    t = d1 / np.where((d1 - d3) == 0, 1e-9, d1 - d3)
    u[m3] = 1 - t[m3]; v[m3] = t[m3]; w[m3] = 0
    m4 = (d6 >= 0) & (d5 <= d6); w[m4] = 1; u[m4] = 0; v[m4] = 0
    m5 = (vb <= 0) & (d2 >= 0) & (d6 <= 0)
    t2 = d2 / np.where((d2 - d6) == 0, 1e-9, d2 - d6)
    u[m5] = 1 - t2[m5]; w[m5] = t2[m5]; v[m5] = 0
    m6 = (va <= 0) & ((d4 - d3) >= 0) & ((d5 - d6) >= 0)
    t3 = (d4 - d3) / np.where(((d4 - d3) + (d5 - d6)) == 0, 1e-9, (d4 - d3) + (d5 - d6))
    v[m6] = 1 - t3[m6]; w[m6] = t3[m6]; u[m6] = 0

    rest = ~(m | m2 | m3 | m4 | m5 | m6)
    if rest.any():
        denom = va[rest] + vb[rest] + vc[rest]
        denom = np.where(np.abs(denom) < 1e-12, 1e-12, denom)
        vv = vb[rest] / denom
        ww = vc[rest] / denom
        v[rest] = vv; w[rest] = ww; u[rest] = 1 - vv - ww

    return u, v, w


def main():
    os.makedirs(OUT, exist_ok=True)
    print("解析 OBJ ...")
    V, VT, VN, F, FVT, FVN = parse_obj(os.path.join(SRC, "base.obj"))
    print("  顶点 %d  三角 %d  UV %d" % (len(V), len(F), len(VT)))

    print("减面 ...")
    v2, f2 = fast_simplification.simplify(V.astype(np.float32), F.astype(np.int32),
                                         target_reduction=TARGET_RATIO)
    v2 = v2.astype(np.float64); f2 = f2.astype(np.int64)
    print("  -> 顶点 %d  三角 %d" % (len(v2), len(f2)))

    print("建 KD 树（原始三角形重心）...")
    tri = V[F]                                  # (T,3,3)
    cent = tri.mean(axis=1)
    tree = cKDTree(cent)
    K = 10
    dist, idx = tree.query(v2, k=K)             # (Nv,K)

    uv = np.zeros((len(v2), 2), np.float64)
    nrm = np.zeros((len(v2), 3), np.float64)
    best_d = np.full(len(v2), np.inf)

    print("回传 UV / 法线 ...")
    for k in range(K):
        f_idx = idx[:, k]                        # 候选三角形
        a = tri[f_idx, 0]; b = tri[f_idx, 1]; c = tri[f_idx, 2]
        u, v, w = closest_bary(v2, a, b, c)
        q = (a * u[:, None] + b * v[:, None] + c * w[:, None])
        d = np.linalg.norm(q - v2, axis=1)

        better = d < best_d
        if better.any():
            best_d[better] = d[better]
            tuv = VT[FVT[f_idx[better]]]         # (n,3,2)
            tn = VN[FVN[f_idx[better]]]          # (n,3,3)
            uu = u[better][:, None]; vv = v[better][:, None]; ww = w[better][:, None]
            uv[better] = tuv[:, 0] * uu + tuv[:, 1] * vv + tuv[:, 2] * ww
            nrm[better] = tn[:, 0] * uu + tn[:, 1] * vv + tn[:, 2] * ww

    ln = np.linalg.norm(nrm, axis=1); ln[ln == 0] = 1
    nrm /= ln[:, None]
    print("  最大距离 %.4f（模型尺寸约 1.9）" % best_d.max())

    # 归一化朝向：Y 已经是高度方向（0..1.137），按原样输出，缩放交给 Unity
    out_obj = os.path.join(OUT, "plasma_cannon.obj")
    with open(out_obj, "w", encoding="utf-8") as fo:
        fo.write("# decimated plasma cannon (%d tris)\n" % len(f2))
        fo.write("mtllib plasma_cannon.mtl\n")
        for p in v2:
            fo.write("v %.5f %.5f %.5f\n" % (p[0], p[1], p[2]))
        for t in uv:
            fo.write("vt %.6f %.6f\n" % (t[0], 1.0 - t[1]))   # OBJ 的 v 方向翻一下
        for n in nrm:
            fo.write("vn %.4f %.4f %.4f\n" % (n[0], n[1], n[2]))
        fo.write("usemtl cannon\n")
        for f in f2:
            fo.write("f %d/%d/%d %d/%d/%d %d/%d/%d\n" % (
                f[0] + 1, f[0] + 1, f[0] + 1,
                f[1] + 1, f[1] + 1, f[1] + 1,
                f[2] + 1, f[2] + 1, f[2] + 1))
    print("输出 %s" % out_obj)

    # ---- 贴图：降采样 + 打包 metallic/smoothness ----
    def load(name, size):
        im = Image.open(os.path.join(SRC, name)).convert("RGB")
        return im.resize((size, size), Image.LANCZOS)

    load("texture_diffuse.png", 1024).save(os.path.join(OUT, "cannon_albedo.png"))
    load("texture_normal.png", 1024).save(os.path.join(OUT, "cannon_normal.png"))
    load("texture_emissive.png", 512).save(os.path.join(OUT, "cannon_emissive.png"))

    met = np.asarray(load("texture_metallic.png", 512)).astype(np.float32)
    rough = np.asarray(load("texture_roughness.png", 512)).astype(np.float32)
    packed = np.zeros((512, 512, 4), np.uint8)
    packed[:, :, 0] = met.mean(axis=2)                    # R = metallic
    packed[:, :, 3] = (255 - rough.mean(axis=2))          # A = smoothness
    Image.fromarray(packed, "RGBA").save(os.path.join(OUT, "cannon_smoothness.png"))

    with open(os.path.join(OUT, "plasma_cannon.mtl"), "w", encoding="utf-8") as fm:
        fm.write("newmtl cannon\nKd 1 1 1\nKa 0 0 0\nKs 0 0 0\nNs 20\nillum 1\n")
        fm.write("map_Kd cannon_albedo.png\n")
        fm.write("map_Bump cannon_normal.png\n")
        fm.write("map_Ke cannon_emissive.png\n")
    print("贴图已降采样：albedo 1024 / normal 1024 / emissive 512 / smoothness 512")


if __name__ == "__main__":
    main()
