"""从僵尸阵容图切出三种僵尸的正面图（护林员 / 伐木工 / 背包客）。
阵容图上方一排是 6 个人形（正面+背面成对），取第 1、3、5 个（正面）。"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from artpath import map_in, map_out, map_prev  # noqa: E402

import numpy as np
from PIL import Image
from scipy import ndimage

SRC = map_in(r"E:\neat\zombie_src\z0.jpg")
OUT = map_out(r"E:\unityhud\ZombieForestVR\Assets\Resources\ZombieTypes")
PREV = map_prev(r"E:\neat\hand_src")


def cut_white(img, thresh=232, gray_bright=218, gray_chroma=24):
    a = np.asarray(img.convert("RGB")).astype(np.int16)
    nw = (a[:, :, 0] >= thresh) & (a[:, :, 1] >= thresh) & (a[:, :, 2] >= thresh)
    lab, _ = ndimage.label(nw)
    border = set(lab[0, :]) | set(lab[-1, :]) | set(lab[:, 0]) | set(lab[:, -1])
    border.discard(0)
    bg = np.isin(lab, list(border))
    mx = a.max(axis=2); mn = a.min(axis=2)
    bg = bg | ((mx >= gray_bright) & ((mx - mn) <= gray_chroma))
    keep = ~bg
    keep = ndimage.binary_erosion(keep, structure=np.ones((3, 3), bool))
    alpha = np.where(keep, 255, 0).astype(np.uint8)
    return Image.fromarray(np.dstack([np.asarray(img.convert("RGB")), alpha]), "RGBA")


def strip_lines(img):
    """去掉细长的横线（源图顶部的边框线会被抠图当成前景，飘在头顶上方）。"""
    a = np.asarray(img).copy()
    alpha = a[:, :, 3]
    # 先按行清理：贴图顶部若有一整行几乎全亮（边框线），直接抹掉。
    # 伐木工那条线和蘑菇/头连在一起，连通域过滤抓不到。
    W = alpha.shape[1]
    for y in range(min(15, alpha.shape[0])):
        if (alpha[y] > 0).sum() > W * 0.85:
            alpha[y, :] = 0

    lab, n = ndimage.label(alpha > 0)
    for i in range(1, n + 1):
        ys, xs = np.nonzero(lab == i)
        if len(ys) == 0:
            continue
        h = ys.max() - ys.min() + 1
        w = xs.max() - xs.min() + 1
        if h <= 6 and w >= 40 and len(ys) < w * 6:
            alpha[lab == i] = 0
    return Image.fromarray(a, "RGBA")

def trim(img, pad=2):
    bb = img.split()[-1].getbbox()
    if bb is None:
        return None
    l, t, r, b = bb
    return img.crop((max(0, l - pad), max(0, t - pad),
                     min(img.width, r + pad), min(img.height, b + pad)))


def normalize(img, target=150):
    a = np.asarray(img).astype(np.float32)
    m = a[:, :, 3] > 0
    lum = a[:, :, :3][m].mean()
    k = float(np.clip(target / max(lum, 1.0), 0.8, 1.3))
    a[:, :, :3] = np.clip(a[:, :, :3] * k, 0, 255)
    return Image.fromarray(a.astype(np.uint8), "RGBA")


def main():
    os.makedirs(OUT, exist_ok=True)
    sheet = Image.open(SRC)
    # 只取上方一排站立人形；下方是头像行，左边有边框线
    top = sheet.crop((16, 40, sheet.width - 16, 362))

    # 先用抠白底拿到 alpha，再用「哪些列有前景」找人形分界。
    # 直接按亮度判断会把整片灰色背景（220,221,215）当成内容。
    cut_top = cut_white(top)
    alpha = np.asarray(cut_top)[:, :, 3]
    mask = alpha > 0
    cols = mask.any(axis=0)

    groups, start = [], None
    for x, v in enumerate(cols):
        if v and start is None:
            start = x
        elif not v and start is not None:
            if x - start >= 30:
                groups.append((start, x))
            start = None
    if start is not None:
        groups.append((start, len(cols)))

    print("检测到 %d 组（每组是同一角色的正面+背面）: %s" % (len(groups), groups))

    # 每组中间挑一列"前景最少"的位置切开，左半边就是正面
    picks = []
    for (gx0, gx1) in groups:
        n = gx1 - gx0
        best_x, best_v = gx0 + n // 2, 10 ** 9
        for x in range(gx0 + int(n * 0.35), gx0 + int(n * 0.65)):
            v = int(mask[:, x].sum())
            if v < best_v:
                best_v, best_x = v, x
        picks.append((gx0, best_x))
    print("切分点: %s" % picks)
    names = ["zombie_ranger", "zombie_lumberjack", "zombie_hiker"]

    out = []
    for name, (x0, x1) in zip(names, picks):
        cell = cut_top.crop((max(0, x0 - 4), 0, min(top.width, x1 + 4), top.height))
        cut = trim(strip_lines(cell))
        cut = normalize(cut)
        cut.save(os.path.join(OUT, name + ".png"))
        out.append((name, cut))
        print("  %-18s %4dx%-4d 宽高比 %.2f" % (name, cut.width, cut.height,
                                                cut.height / cut.width))

    # 预览（棋盘格看透明）
    H = 320
    total = sum(int(H * im.width / im.height) for _, im in out) + 12 * len(out)
    canvas = Image.new("RGB", (max(total, 300), H + 20), (30, 30, 30))
    x = 0
    for _, im in out:
        w = int(H * im.width / im.height)
        yy, xx = np.mgrid[0:H, 0:w]
        c = np.where(((yy // 16) + (xx // 16)) % 2 == 0, 200, 150).astype(np.uint8)
        bg = Image.fromarray(np.dstack([c, c, c]), "RGB")
        bg.paste(im, (0, 0), im)
        canvas.paste(bg, (x, 10))
        x += w + 12
    canvas.save(os.path.join(PREV, "zombie_types_preview.png"))
    print("预览已保存")


if __name__ == "__main__":
    main()
