# -*- coding: utf-8 -*-
"""素材管线的路径解析。

开发机上脚本直接写死 Windows 绝对路径；放进容器 / CI 时这些路径不存在，
所以统一由本模块做一次映射：

    ART_IN       输入素材目录（扁平的，按原文件名取）
    ART_OUT      Unity 资源输出根，对应 Assets/Resources
    ART_PREVIEW  预览图输出目录

三个变量都不设时原样返回，脚本行为与开发机完全一致。

注意：容器是 Linux，`os.path.basename` / `os.path.relpath` **不把反斜杠当分隔符**，
直接传 Windows 路径会得到 "/art/in/E:\\neat\\cannon_src" 这种畸形结果。
所以这里一律先归一化成 POSIX 斜杠再运算，不依赖平台相关的 path 函数。
"""
import os

WIN_OUT = r"E:\unityhud\ZombieForestVR\Assets\Resources"
WIN_ASSETS = r"E:\unityhud\ZombieForestVR\Assets"


def _posix(p):
    """把 Windows 反斜杠统一成正斜杠，便于跨平台处理。"""
    return str(p).replace("\\", "/")


def _leaf(p):
    """取路径最后一段（文件名或目录名），跨平台安全。"""
    return _posix(p).rstrip("/").rsplit("/", 1)[-1]


def map_out(p):
    """映射到 Assets/Resources 下的路径（输出 / 项目内输入都走这里）。"""
    root = os.environ.get("ART_OUT")
    if not root:
        return p
    q = _posix(p)
    win = _posix(WIN_OUT)
    if q.lower().startswith(win.lower()):
        rel = q[len(win):].lstrip("/")
        return os.path.join(root, rel) if rel else root
    return os.path.join(root, _leaf(p))


def map_in(p):
    """映射到外部输入素材（下载目录 / 临时目录）里的同名文件或目录。"""
    root = os.environ.get("ART_IN")
    if not root:
        return p
    return os.path.join(root, _leaf(p))


def map_asset(p):
    """映射到 Assets 树下任意路径（例如 Assets/SourceModels 的原始模型）。

    ART_OUT 指向 `<...>/Assets/Resources`，取其上一级即 Assets 根。
    """
    root = os.environ.get("ART_OUT")
    if not root:
        return p
    assets_root = os.path.dirname(root.rstrip("/")) or root
    q = _posix(p)
    win = _posix(WIN_ASSETS)
    if q.lower().startswith(win.lower()):
        rel = q[len(win):].lstrip("/")
        return os.path.join(assets_root, rel) if rel else assets_root
    return os.path.join(assets_root, _leaf(p))


def map_prev(p):
    """映射预览图输出目录。"""
    root = os.environ.get("ART_PREVIEW")
    if not root:
        return p
    return os.path.join(root, _leaf(p))
