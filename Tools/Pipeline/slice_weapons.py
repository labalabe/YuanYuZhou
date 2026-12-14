"""把武器设定稿切成可用的面片贴图。
两张图都是白底、多视图横竖排列：先按「有内容的行/列」自动找视图边界，
再逐块抠白底、裁边。"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from artpath import map_in, map_out, map_prev  # noqa: E402

import numpy as np
from PIL import Image
from scipy import ndimage

SRC = {
    "blade": map_in(r"C:\Users\沈煜科\Downloads\My_first_board_Energy_Blade_Orthographic_Model_Sheet_PPPNLXmm.jpg"),
    "cannon": map_in(r"C:\Users\沈煜科\Downloads\My_first_board_Plasma_Cannon_Orthographic_Model_Sheet_-tfmSNW8.jpg"),
}
OUT = map_out(r"E:\unityhud\ZombieForestVR\Assets\Resources\Weapons")
PREV = map_prev(r"E:\neat\hand_src")


def content_mask(img):
    a = np.asarray(img.convert("RGB")).astype(np.int16)
    mx = a.max(axis=2)
    mn = a.min(axis=2)
    # 有内容 = 不是亮灰白
    return ~((mx >= 226) & ((mx - mn) <= 26))


def bands(mask, min_size=12):
    """按行切出连续的视图带。"""
    rows = mask.any(axis=1)
    out, start = [], None
    for y, v in enumerate(rows):
        if v and start is None:
            start = y
        elif not v and start is not None:
            if y - start >= min_size:
                out.append((start, y))
            start = None
    if start is not None and len(rows) - start >= min_size:
        out.append((start, len(rows)))
    return out


def cut_white(img, thresh=228, gray_bright=215, gray_chroma=24):
    a = np.asarray(img.convert("RGB")).astype(np.int16)
    near_white = (a[:, :, 0] >= thresh) & (a[:, :, 1] >= thresh) & (a[:, :, 2] >= thresh)
    lab, _ = ndimage.label(near_white)
    border = set(lab[0, :]) | set(lab[-1, :]) | set(lab[:, 0]) | set(lab[:, -1])
    border.discard(0)
    bg = np.isin(lab, list(border))
    mx = a.max(axis=2)
    mn = a.min(axis=2)
    bg = bg | ((mx >= gray_bright) & ((mx - mn) <= gray_chroma))
    keep = ~bg
    keep = ndimage.binary_erosion(keep, structure=np.ones((3, 3), bool))
    alpha = np.where(keep, 255, 0).astype(np.uint8)
    return Image.fromarray(np.dstack([np.asarray(img.convert("RGB")), alpha]), "RGBA")


def trim(img, pad=2):
    bb = img.split()[-1].getbbox()
    if bb is None:
        return None
    l, t, r, b = bb
    return img.crop((max(0, l - pad), max(0, t - pad),
                     min(img.width, r + pad), min(img.height, b + pad)))


def checker(size, step=14):
    w, h = size
    yy, xx = np.mgrid[0:h, 0:w]
    c = np.where(((yy // step) + (xx // step)) % 2 == 0, 200, 150).astype(np.uint8)
    return Image.fromarray(np.dstack([c, c, c]), "RGB")


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(PREV, exist_ok=True)
    report = []

    for key, path in SRC.items():
        sheet = Image.open(path)
        mask = content_mask(sheet)
        bs = bands(mask)
        print("%s %dx%d 找到 %d 个横带" % (key, sheet.width, sheet.height, len(bs)))
        pieces = []
        for bi, (y0, y1) in enumerate(bs):
            strip = mask[y0:y1, :]
            cols = strip.any(axis=0)
            # 按列再切，处理同一行里并排的多个视图
            xs, start = [], None
            for x, v in enumerate(cols):
                if v and start is None:
                    start = x
                elif not v and start is not None:
                    if x - start >= 12:
                        xs.append((start, x))
                    start = None
            if start is not None:
                xs.append((start, len(cols)))
            for (x0, x1) in xs:
                cell = sheet.crop((x0, y0, x1, y1))
                cut = trim(cut_white(cell))
                if cut is None or cut.width < 30 or cut.height < 12:
                    continue
                pieces.append(cut)

        pieces.sort(key=lambda im: (im.height * im.width), reverse=True)
        for i, im in enumerate(pieces):
            name = "%s_v%d.png" % (key, i)
            im.save(os.path.join(OUT, name))
            report.append((name, im.width, im.height, im.width / im.height))

    for r in report:
        print("  %-14s %4dx%-4d 宽高比 %.2f" % r)

    # 预览
    for key in SRC:
        ims = [p for p in report if p[0].startswith(key)]
        H = 190
        total = sum(int(H * (w / h)) for _, w, h, _ in ims) + 10 * len(ims)
        canvas = Image.new("RGB", (max(total, 300), H + 20), (30, 30, 30))
        x = 0
        for name, w, h, _ in ims:
            im = Image.open(os.path.join(OUT, name))
            ww = int(H * (w / h))
            bg = checker((ww, H))
            bg.paste(im, (0, 0), im)
            canvas.paste(bg, (x, 10))
            x += ww + 10
        canvas.save(os.path.join(PREV, "weapons_%s_preview.png" % key))
    print("预览已保存")


if __name__ == "__main__":
    main()
