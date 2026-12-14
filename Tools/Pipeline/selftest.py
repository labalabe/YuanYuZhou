# -*- coding: utf-8 -*-
"""管线环境自检：依赖版本、路径映射、输入素材、输出目录可写。

用法：
    本地        python selftest.py
    容器        docker compose run --rm pipeline selftest.py

退出码 0 = 环境可用；非 0 = 有检查项失败。
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from artpath import map_asset, map_in, map_out, map_prev

OK, BAD = "[ OK ]", "[FAIL]"
problems = []


def line(tag, msg):
    print("%s %s" % (tag, msg))


def check_deps():
    print("\n--- 依赖 ---")
    for mod in ("numpy", "scipy", "PIL", "fast_simplification"):
        try:
            m = __import__(mod)
            ver = getattr(m, "__version__", "n/a")
            line(OK, "%s %s" % (mod, ver))
        except Exception as e:
            line(BAD, "%s 缺失：%s" % (mod, e))
            problems.append(mod)


def check_paths():
    print("\n--- 路径映射 ---")
    pairs = [
        ("ART_IN", "ART_IN", map_in(r"E:\neat\cannon_src")),
        ("ART_OUT", "ART_OUT", map_out(r"E:\unityhud\ZombieForestVR\Assets\Resources\Weapons")),
        ("ART_ASSET", "ART_OUT", map_asset(r"E:\unityhud\ZombieForestVR\Assets\SourceModels\hero_tree_4in1.obj")),
        ("ART_PREVIEW", "ART_PREVIEW", map_prev(r"E:\neat\hand_src")),
    ]
    for name, env, resolved in pairs:
        line(OK, "%s=%s -> %s" % (name, os.environ.get(env, "(未设置，用开发机路径)"), resolved))

    out_root = os.environ.get("ART_OUT", r"E:\unityhud\ZombieForestVR\Assets\Resources")
    if os.path.isdir(out_root):
        probe = os.path.join(out_root, ".selftest")
        try:
            with open(probe, "w", encoding="utf-8") as f:
                f.write("ok")
            os.remove(probe)
            line(OK, "输出目录可写：%s" % out_root)
        except Exception as e:
            line(BAD, "输出目录不可写：%s (%s)" % (out_root, e))
            problems.append("out_dir")
    else:
        line(BAD, "输出目录不存在：%s" % out_root)
        problems.append("out_dir")

    in_root = os.environ.get("ART_IN")
    if in_root:
        if os.path.isdir(in_root):
            items = sorted(os.listdir(in_root))[:12]
            line(OK, "输入目录 %s 内 %d 项：%s" % (in_root, len(items), ", ".join(items)))
        else:
            line(BAD, "输入目录不存在：%s" % in_root)
            problems.append("in_dir")


def check_python():
    print("\n--- 运行时 ---")
    line(OK, "Python %s" % sys.version.split()[0])
    line(OK, "cwd %s" % os.getcwd())


if __name__ == "__main__":
    print("素材管线自检")
    check_python()
    check_deps()
    check_paths()

    print()
    if problems:
        print("结果：%d 项失败 -> %s" % (len(problems), ", ".join(problems)))
        sys.exit(1)
    print("结果：全部通过")
