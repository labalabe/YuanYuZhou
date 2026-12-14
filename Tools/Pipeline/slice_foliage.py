"""把两张素材切成可用的植被贴图：
- 草：4x4 图集，每格 256px，抠白底、按内容裁边
- 树：三视图 4 棵，抠白底，取正面/侧面两张做交叉面片

抠图方式：从四边做连通域填充，只把「与边界相连的近白区域」判为背景，
这样植物内部的高光不会被误吃。
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from artpath import map_in, map_out, map_prev  # noqa: E402

import numpy as np
from PIL import Image
from scipy import ndimage

GRASS = map_in(r"C:\Users\沈煜科\.workbuddy\clipboard-images\clipboard-2026-12-12T15-12-27-029Z-42858582.jpg")
TREE = map_in(r"C:\Users\沈煜科\Downloads\My_first_board_Hero_Dead_Tree_Turnaround_Sheet_cn5t0uSU.jpg")
OUT = map_out(r"E:\unityhud\ZombieForestVR\Assets\Resources\Foliage")
PREVIEW = map_prev(r"E:\neat\hand_src")


def cut_white(img, thresh=236, gray_bright=238, gray_chroma=12):
    """抠掉与画面边界连通的近白区域，返回 RGBA。"""
    a = np.asarray(img.convert("RGB")).astype(np.int16)
    near_white = (a[:, :, 0] >= thresh) & (a[:, :, 1] >= thresh) & (a[:, :, 2] >= thresh)
    lab, n = ndimage.label(near_white)
    # 边界上出现过的连通域 = 背景
    border = set(lab[0, :]) | set(lab[-1, :]) | set(lab[:, 0]) | set(lab[:, -1])
    border.discard(0)
    bg = np.isin(lab, list(border))
    # 树冠内部会被枝条围出封闭的白块（与边界不连通），这些也要去掉。
    # 用更严的纯白阈值，避免误吃植物本身的高光。
    # 亮度高且几乎无彩度的像素也算背景：JPEG 压缩会把白底压成 240~250 的灰白，
    # 而植物本身是棕色/绿色，彩度足够高，不会被误吃。
    mx = a.max(axis=2)
    mn = a.min(axis=2)
    bg = bg | ((mx >= gray_bright) & ((mx - mn) <= gray_chroma))
    # JPEG 边缘是白底与植物的混合，抠完会留一圈发白的描边；
    # 腐蚀 1 像素把描边切掉，轮廓立刻变干净。
    keep = ~bg
    keep = ndimage.binary_erosion(keep, structure=np.ones((3, 3), bool))
    alpha = np.where(keep, 255, 0).astype(np.uint8)
    rgba = np.dstack([np.asarray(img.convert("RGB")), alpha])
    return Image.fromarray(rgba, "RGBA")


def trim(img, pad=3):
    bbox = img.split()[-1].getbbox()
    if bbox is None:
        return None
    l, t, r, b = bbox
    l = max(0, l - pad); t = max(0, t - pad)
    r = min(img.width, r + pad); b = min(img.height, b + pad)
    return img.crop((l, t, r, b))


def normalize(img, target=132):
    """把每丛草的平均亮度拉到同一水平，否则浅色那几丛会盖过整片草地。"""
    a = np.asarray(img).astype(np.float32)
    m = a[:, :, 3] > 0
    if not m.any():
        return img
    lum = a[:, :, :3][m].mean()
    k = float(np.clip(target / max(lum, 1.0), 0.70, 1.25))
    a[:, :, :3] = np.clip(a[:, :, :3] * k, 0, 255)
    return Image.fromarray(a.astype(np.uint8), "RGBA")

def checker(size, step=16):
    w, h = size
    yy, xx = np.mgrid[0:h, 0:w]
    c = np.where(((yy // step) + (xx // step)) % 2 == 0, 200, 150).astype(np.uint8)
    return Image.fromarray(np.dstack([c, c, c]), "RGB")


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(PREVIEW, exist_ok=True)

    # ---- 草：4x4 ----
    sheet = Image.open(GRASS)
    cw, ch = sheet.width // 4, sheet.height // 4
    grass, skipped = [], 0
    for r in range(4):
        for c in range(4):
            cell = sheet.crop((c * cw, r * ch, (c + 1) * cw, (r + 1) * ch))
            rgba = cut_white(cell)
            cut = trim(rgba)
            if cut is None:
                skipped += 1
                continue
            cut = normalize(cut)
            idx = len(grass)
            cut.save(os.path.join(OUT, "grass_%02d.png" % idx))
            grass.append(cut)
    print("草: 导出 %d 张，跳过 %d 张" % (len(grass), skipped))

    # ---- 树：4 列 ----
    tsheet = Image.open(TREE)
    tw = tsheet.width // 4
    trees = []
    for i in range(4):
        col = tsheet.crop((i * tw, 0, (i + 1) * tw, tsheet.height))
        rgba = cut_white(col, thresh=232, gray_bright=220, gray_chroma=25)
        cut = trim(rgba, pad=2)
        if cut is None:
            continue
        trees.append(cut)
    print("树: 提取 %d 棵" % len(trees))
    for name, im in (("tree_front", trees[0]), ("tree_side", trees[1])):
        im.save(os.path.join(OUT, name + ".png"))
        print("  %s %dx%d  高宽比 %.2f" % (name, im.width, im.height, im.height / im.width))

    # ---- 预览：拼一张对照图，底色用棋盘格看透明 ----
    tiles = grass[:8]
    th = 220
    sheet_w = sum(int(t.width * th / t.height) for t in tiles)
    prev = Image.new("RGB", (sheet_w, th * 2 + 20), (30, 30, 30))
    x = 0
    for t in tiles:
        w = int(t.width * th / t.height)
        bg = checker((w, th))
        bg.paste(t, (0, 0), t)
        prev.paste(bg, (x, 10))
        x += w
    prev.save(os.path.join(PREVIEW, "foliage_grass_preview.png"))

    th2 = 500
    widths = [int(t.width * th2 / t.height) for t in trees]
    tprev = Image.new("RGB", (sum(widths) + 40, th2 + 20), (30, 30, 30))
    x = 0
    for t, w in zip(trees, widths):
        bg = checker((w, th2))
        bg.paste(t, (0, 0), t)
        tprev.paste(bg, (x, 10))
        x += w + 10
    tprev.save(os.path.join(PREVIEW, "foliage_tree_preview.png"))
    print("预览已保存")


if __name__ == "__main__":
    main()
