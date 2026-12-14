"""把设定图的颜色投影到树上：给每个顶点算 UV，写回 OBJ。

模型没有 UV，之前只能按高度给三块纯色。这里做的是"三面投影烘焙"：
按顶点法线方向选正面 / 侧面 / 背面视图，把顶点投影到该视图上得到 UV。
图集先做颜色外扩（把白色背景替换成最近的树皮颜色），避免双线性采样吃到白边。
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from artpath import map_in, map_out, map_prev  # noqa: E402

import numpy as np
from PIL import Image
from scipy import ndimage

SHEET = map_in(r"E:\课程\尸潮森林\My_first_board_Hero_Dead_Tree_Turnaround_Sheet_cn5t0uSU.jpg")
SRC_OBJ = map_out(r"E:\unityhud\ZombieForestVR\Assets\Resources\Tree\hero_tree_single.obj")
OUT_DIR = map_out(r"E:\unityhud\ZombieForestVR\Assets\Resources\Tree")
OUT_OBJ = os.path.join(OUT_DIR, "hero_tree_uv.obj")
OUT_MTL = os.path.join(OUT_DIR, "hero_tree_uv.mtl")
OUT_ATLAS = os.path.join(OUT_DIR, "tree_atlas.png")


def key_out(img):
    """图集预处理：去掉背景 + 削掉轮廓亮边。

    设定图在树的轮廓上画了一圈偏亮的边（美术的边缘光）。模型的剪影比画宽一点，
    投影到边缘就会采到这圈亮边，渲染出来是一道道白条纹。这里把轮廓向内 3px
    的像素统一替换成"再往里 3px"的颜色，边缘就没有亮边可采了。
    """
    a = np.asarray(img.convert("RGB"))
    mx = a.max(axis=2)
    mn = a.min(axis=2)
    fg = ~((mx >= 226) & ((mx - mn) <= 26))

    inner = ndimage.binary_erosion(fg, structure=np.ones((3, 3), bool), iterations=3)
    if not inner.any():
        inner = fg

    ind = ndimage.distance_transform_edt(~inner, return_distances=False, return_indices=True)
    filled = a[ind[0], ind[1]]
    out = np.where(inner[:, :, None], a, filled)
    return Image.fromarray(out, "RGB"), inner


def view_boxes(fg):
    """4 棵树在图上不是等距的，按"列间空隙"分组比固定 320 等分可靠。"""
    H, W = fg.shape
    sub = fg[:int(H * 0.88), :]
    colsum = sub.sum(axis=0)
    active = colsum > max(3, colsum.max() * 0.02)

    # 连续有内容的列段
    segs, start = [], None
    for x, v in enumerate(active):
        if v and start is None:
            start = x
        elif not v and start is not None:
            if x - start >= 40:
                segs.append((start, x))
            start = None
    if start is not None and len(active) - start >= 40:
        segs.append((start, len(active)))

    # 段数超过 4 就合并最窄的几段（叶子会把一棵树切成多段）
    while len(segs) > 4:
        widths = [b - a for a, b in segs]
        i = widths.index(min(widths))
        if i == 0:
            segs[1] = (segs[0][0], segs[1][1]); segs.pop(0)
        elif i == len(segs) - 1:
            segs[-2] = (segs[-2][0], segs[-1][1]); segs.pop()
        else:
            segs[i - 1] = (segs[i - 1][0], segs[i + 1][1])
            segs.pop(i + 1); segs.pop(i)

    boxes = []
    for k, (x0, x1) in enumerate(segs[:4]):
        rows = fg[:int(H * 0.88), x0:x1].sum(axis=1)
        ry = np.nonzero(rows > max(2, rows.max() * 0.03))[0]
        boxes.append((x0, int(ry.min()), x1, int(ry.max())))

    # 不足 4 个视图就用实际数量
    while len(boxes) < 4:
        boxes.append(boxes[-1])
    return boxes


def load_obj(path):
    V, F = [], []
    for line in open(path, encoding="utf-8", errors="ignore"):
        if line.startswith("v "):
            V.append([float(x) for x in line.split()[1:4]])
        elif line.startswith("f "):
            F.append([int(t.split("/")[0]) - 1 for t in line.split()[1:]])
    return np.array(V, dtype=np.float64), F


def vertex_normals(V, F):
    N = np.zeros_like(V)
    for f in F:
        p0, p1, p2 = V[f[0]], V[f[1]], V[f[2]]
        n = np.cross(p1 - p0, p2 - p0)          # 面积加权 = 叉积模长
        for i in f:
            N[i] += n
    ln = np.linalg.norm(N, axis=1)
    ln[ln == 0] = 1.0
    return N / ln[:, None]


def main():
    sheet = Image.open(SHEET)
    W, H = sheet.size
    print("图集 %dx%d" % (W, H))

    filled, fg = key_out(sheet) if isinstance(key_out(sheet), tuple) else (None, None)
    filled.save(OUT_ATLAS)
    atlas = np.asarray(filled).astype(np.float32)
    boxes = view_boxes(fg)
    for k, b in enumerate(boxes):
        print("  视图%d 包围盒 x %d..%d  y %d..%d (%dx%d)" % (k, b[0], b[2], b[1], b[3],
                                                              b[2] - b[0], b[3] - b[1]))

    V, F = load_obj(SRC_OBJ)
    N = vertex_normals(V, F)
    print("模型 %d 顶点 %d 面" % (len(V), len(F)))

    mn, mx = V.min(axis=0), V.max(axis=0)
    sx = mx[0] - mn[0]
    sz = mx[2] - mn[2]

    vts = np.zeros((len(V), 2), np.float64)
    for i, (p, n) in enumerate(zip(V, N)):
        # 按法线选视图：朝向 +Z 用正面，-Z 用背面，±X 用两张侧面
        if abs(n[2]) >= abs(n[0]):
            view = 0 if n[2] >= 0 else 2
        else:
            view = 1 if n[0] >= 0 else 3

        if view == 0:
            u = (p[0] - mn[0]) / sx
        elif view == 2:
            u = 1.0 - (p[0] - mn[0]) / sx
        elif view == 1:
            u = (p[2] - mn[2]) / sz
        else:
            u = 1.0 - (p[2] - mn[2]) / sz
        vm = (p[1] - mn[1]) / (mx[1] - mn[1])          # 0=脚底 1=顶

        # 往视图中心收一点：模型轮廓和画的不完全重合，
        # 收到边缘就会采样到画里的亮边（表现为白条纹）
        u = 0.5 + (u - 0.5) * 0.90
        vm = 0.5 + (vm - 0.5) * 0.94

        x0, y0, x1, y1 = boxes[view]
        col = x0 + u * (x1 - x0)
        row = y1 - vm * (y1 - y0)                        # 脚底对应图片下方
        vts[i] = (col / W, 1.0 - row / H)

    # 采样检查：报告实际取到的平均颜色
    rgb = []
    for (u, v) in vts:
        x = int(np.clip(u * W, 0, W - 1))
        y = int(np.clip((1 - v) * H, 0, H - 1))
        rgb.append(atlas[y, x])
    rgb = np.array(rgb)
    mx_c = rgb.max(axis=1); mn_c = rgb.min(axis=1)
    bg_like = (mx_c >= 205) & ((mx_c - mn_c) <= 22)
    print("采样平均色 RGB %s，背景色占比 %.1f%%" % (np.round(rgb.mean(axis=0)), 100 * bg_like.mean()))

    with open(OUT_OBJ, "w", encoding="utf-8") as fo:
        fo.write("# hero tree with projected UVs from turnaround sheet\n")
        fo.write("mtllib hero_tree_uv.mtl\n")
        for v in V:
            fo.write("v %.5f %.5f %.5f\n" % (v[0], v[1], v[2]))
        for uv in vts:
            fo.write("vt %.6f %.6f\n" % (uv[0], uv[1]))
        fo.write("usemtl bark\n")
        for f in F:
            fo.write("f " + " ".join("%d/%d" % (i + 1, i + 1) for i in f) + "\n")

    with open(OUT_MTL, "w", encoding="utf-8") as fm:
        fm.write("newmtl bark\nKd 1 1 1\nKa 0 0 0\nKs 0 0 0\nNs 10\nillum 1\n")
        fm.write("map_Kd tree_atlas.png\n")

    print("输出 %s" % OUT_OBJ)


if __name__ == "__main__":
    main()
