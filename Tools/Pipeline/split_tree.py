"""把 AI 导出的 hero tree OBJ（里面并排 4 棵）切成单棵，并按高度分三段材质。
- 高度归一化到 1.0（脚底在 y=0），方便 Unity 里按米缩放
- 四边形三角化
- 无 UV 无材质，所以按"离地高度"分三个 usemtl 组：根 / 苔干 / 枯枝
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from artpath import map_asset, map_in, map_out, map_prev  # noqa: E402

import numpy as np

SRC = map_asset(r"E:\unityhud\ZombieForestVR\Assets\SourceModels\hero_tree_4in1.obj")
OUT_DIR = map_out(r"E:\unityhud\ZombieForestVR\Assets\Resources\Tree")
OUT_OBJ = os.path.join(OUT_DIR, "hero_tree_single.obj")
OUT_MTL = os.path.join(OUT_DIR, "hero_tree_single.mtl")


class UnionFind:
    def __init__(self, n):
        self.p = list(range(n))

    def find(self, a):
        while self.p[a] != a:
            self.p[a] = self.p[self.p[a]]
            a = self.p[a]
        return a

    def union(self, a, b):
        ra, rb = self.find(a), self.find(b)
        if ra != rb:
            self.p[rb] = ra


def load(path):
    verts, faces = [], []
    for line in open(path, encoding="utf-8", errors="ignore"):
        if line.startswith("v "):
            verts.append([float(x) for x in line.split()[1:4]])
        elif line.startswith("f "):
            idx = [int(tok.split("/")[0]) - 1 for tok in line.split()[1:]]
            faces.append(idx)
    return np.array(verts), faces


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    V, F = load(SRC)
    print("原始: %d 顶点 %d 面" % (len(V), len(F)))

    uf = UnionFind(len(V))
    for f in F:
        for i in range(1, len(f)):
            uf.union(f[0], f[i])

    groups = {}
    for fi, f in enumerate(F):
        groups.setdefault(uf.find(f[0]), []).append(fi)

    # 4 棵树在图上是等距并排的，直接按 X 范围四等分最稳。
    # （按连通块聚类会被苔须/枝梢这些独立小块带偏，导致把两棵树各切一半拼在一起）
    x0, x1 = V[:, 0].min(), V[:, 0].max()
    band = (x1 - x0) / 4.0
    pick = 0                      # 第 1 棵 = 正面视角，最宽
    lo, hi = x0 + pick * band, x0 + (pick + 1) * band
    keep = [fi for fi, f in enumerate(F)
            if lo <= np.mean([V[i][0] for i in f]) < hi]
    print("X %.3f..%.3f，每棵带宽 %.3f，取第 %d 棵：%d 面" % (x0, x1, band, pick + 1, len(keep)))

    # 重新索引顶点
    used = sorted({i for fi in keep for i in F[fi]})
    remap = {old: new for new, old in enumerate(used)}
    sub_v = V[used]
    sub_f = [[remap[i] for i in F[fi]] for fi in keep]

    # 归一化：高度 1.0，脚底 y=0，XZ 居中
    mn = sub_v.min(axis=0)
    mx = sub_v.max(axis=0)
    height = mx[1] - mn[1]
    scale = 1.0 / height
    center_x = (mn[0] + mx[0]) * 0.5
    center_z = (mn[2] + mx[2]) * 0.5
    sub_v = (sub_v - np.array([center_x, mn[1], center_z])) * scale
    print("归一化后尺寸 %.3f x %.3f x %.3f" % tuple(sub_v.max(0) - sub_v.min(0)))

    # 按面心高度分三段
    tri_groups = {0: [], 1: [], 2: []}
    for f in sub_f:
        cy = np.mean([sub_v[i][1] for i in f])
        g = 0 if cy < 0.10 else (1 if cy < 0.55 else 2)
        # 三角化（扇形）
        for k in range(1, len(f) - 1):
            tri_groups[g].append((f[0], f[k], f[k + 1]))

    with open(OUT_OBJ, "w", encoding="utf-8") as fo:
        fo.write("# single hero tree, height=1, 3 material groups\n")
        fo.write("mtllib hero_tree_single.mtl\n")
        for v in sub_v:
            fo.write("v %.5f %.5f %.5f\n" % (v[0], v[1], v[2]))
        for g in range(3):
            fo.write("usemtl m%d\n" % g)
            for t in tri_groups[g]:
                fo.write("f %d %d %d\n" % (t[0] + 1, t[1] + 1, t[2] + 1))

    with open(OUT_MTL, "w", encoding="utf-8") as fm:
        fm.write("# 根 / 苔干 / 枯枝\n")
        for g, (name, rgb) in enumerate([
            ("m0_roots", (0.20, 0.15, 0.10)),
            ("m1_moss", (0.33, 0.36, 0.18)),
            ("m2_dry", (0.46, 0.39, 0.28)),
        ]):
            fm.write("newmtl m%d\n" % g)
            fm.write("Kd %.3f %.3f %.3f\n" % rgb)
            fm.write("Ka 0.0 0.0 0.0\nKs 0.0 0.0 0.0\nNs 10\nillum 1\n\n")

    total = sum(len(v) for v in tri_groups.values())
    print("输出 %d 三角面（根 %d / 干 %d / 枝 %d）→ %s"
          % (total, len(tri_groups[0]), len(tri_groups[1]), len(tri_groups[2]), OUT_OBJ))


if __name__ == "__main__":
    main()
