# 从多部件武器包 OBJ 中按连通域提取最大部件（顶部主枪），保留原始 v/vt/vn 索引。
import numpy as np
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components

src = r"E:\unityhud\ZombieForestVR\Assets\Resources\Weapons\ion_cannon.obj"
dst = r"E:\unityhud\ZombieForestVR\Assets\Resources\Weapons\ion_cannon_main.obj"

V, VT, VN, faces = [], [], [], []
with open(src, "r", encoding="utf-8", errors="ignore") as f:
    for line in f:
        if line.startswith("v "):
            p = line.split(); V.append((float(p[1]), float(p[2]), float(p[3])))
        elif line.startswith("vt "):
            p = line.split(); VT.append((float(p[1]), float(p[2])))
        elif line.startswith("vn "):
            p = line.split(); VN.append((float(p[1]), float(p[2]), float(p[3])))
        elif line.startswith("f "):
            tri = []
            for tok in line.split()[1:]:
                parts = tok.split("/")
                vi = int(parts[0])
                vti = int(parts[1]) if len(parts) > 1 and parts[1] else 0
                vni = int(parts[2]) if len(parts) > 2 and parts[2] else 0
                tri.append((vi, vti, vni))
            faces.append(tri)
print("src faces=%d verts=%d vt=%d vn=%d" % (len(faces), len(V), len(VT), len(VN)))

# 按量化位置合并顶点求连通域
Vnp = np.array(V)
q = np.round(Vnp, 4)
uniq, inv = np.unique(q, axis=0, return_inverse=True)
vi_arr = np.array([[t[0] - 1 for t in tri] for tri in faces])  # 0-based 原始顶点索引
fi = inv[vi_arr]  # 映射到唯一顶点
n = len(uniq)
r = np.concatenate([fi[:, 0], fi[:, 1], fi[:, 2], fi[:, 1], fi[:, 2], fi[:, 0]])
c = np.concatenate([fi[:, 1], fi[:, 2], fi[:, 0], fi[:, 0], fi[:, 1], fi[:, 2]])
A = coo_matrix((np.ones(len(r)), (r, c)), shape=(n, n)).tocsr()
nc, lab = connected_components(A, directed=False)
cnt = np.bincount(lab[fi[:, 0]])
main = int(np.argmax(cnt))
print("components=%d main=%d faces=%d" % (nc, main, cnt[main]))

keep = [faces[i] for i in range(len(faces)) if lab[fi[i, 0]] == main]

# 重新映射被引用到的顶点
used_v = sorted(set(t[0] for tri in keep for t in tri))
used_vt = sorted(set(t[1] for tri in keep for t in tri if t[1]))
used_vn = sorted(set(t[2] for tri in keep for t in tri if t[2]))
map_v = {o: i + 1 for i, o in enumerate(used_v)}
map_vt = {o: i + 1 for i, o in enumerate(used_vt)}
map_vn = {o: i + 1 for i, o in enumerate(used_vn)}

xs = [V[o - 1][0] for o in used_v]
ys = [V[o - 1][1] for o in used_v]
zs = [V[o - 1][2] for o in used_v]
cx, cz = (min(xs) + max(xs)) / 2.0, (min(zs) + max(zs)) / 2.0
y0 = min(ys)

with open(dst, "w", encoding="utf-8") as f:
    f.write("# Ion Cannon main gun (largest connected component)\n")
    for o in used_v:
        x, y, z = V[o - 1]
        f.write("v %.6f %.6f %.6f\n" % (x - cx, y - y0, z - cz))
    for o in used_vt:
        u, v = VT[o - 1]
        f.write("vt %.6f %.6f\n" % (u, v))
    for o in used_vn:
        f.write("vn %.6f %.6f %.6f\n" % VN[o - 1])
    for tri in keep:
        toks = []
        for vi, vti, vni in tri:
            a = map_v[vi]
            b = map_vt.get(vti, 0)
            cc = map_vn.get(vni, 0)
            toks.append("%d/%d/%d" % (a, b, cc))
        f.write("f " + " ".join(toks) + "\n")

print("wrote %s faces=%d size=(%.3f,%.3f,%.3f)" % (
    dst, len(keep), max(xs) - min(xs), max(ys) - y0, max(zs) - min(zs)))
