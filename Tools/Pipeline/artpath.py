# -*- coding: utf-8 -*-
"""素材管线的路径解析。

开发机上脚本直接写死 Windows 绝对路径；放进容器 / CI 时这些路径不存在，
所以统一由本模块做一次映射：

    ART_IN       输入素材目录（扁平的，按原文件名取）
    ART_OUT      Unity 资源输出根，对应 Assets/Resources
    ART_PREVIEW  预览图输出目录

三个变量都不设时原样返回，脚本行为与开发机完全一致。
"""
import os

WIN_OUT = r"E:\unityhud\ZombieForestVR\Assets\Resources"


def map_out(p):
    """映射到 Assets/Resources 下的路径（输出 / 项目内输入都走这里）。"""
    root = os.environ.get("ART_OUT")
    if not root:
        return p
    if p.lower().startswith(WIN_OUT.lower()):
        rel = os.path.relpath(p, WIN_OUT)
        return os.path.join(root, rel)
    return os.path.join(root, os.path.basename(p))


def map_in(p):
    """映射到外部输入素材（下载目录 / 临时目录）里的同名文件或目录。"""
    root = os.environ.get("ART_IN")
    if not root:
        return p
    return os.path.join(root, os.path.basename(p.rstrip("\\/")))


def map_prev(p):
    """映射预览图输出目录。"""
    root = os.environ.get("ART_PREVIEW")
    if not root:
        return p
    return os.path.join(root, os.path.basename(p.rstrip("\\/")))
