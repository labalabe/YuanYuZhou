# 素材管线（Pipeline）

把设定稿 / 第三方模型处理成 Unity 可直接使用的贴图与网格。所有脚本原本在开发机
`E:\neat` 下迭代，现纳入版本库并通过环境变量参数化，可在 Docker 或 CI 中复现。

## 脚本

| 脚本 | 作用 | 输入 | 输出 |
|---|---|---|---|
| `slice_foliage.py` | 草地图集切 16 张 + 树三视图抠底 | 草地图集、树 turnaround | `Resources/Foliage/` |
| `slice_weapons.py` | 能量刃 / 等离子炮设定稿切图 | 两张武器设定稿 | `Resources/Weapons/` |
| `slice_zombies.py` | 僵尸阵容图切三种类型正面图 | 阵容图 | `Resources/ZombieTypes/` |
| `split_tree.py` | 4 棵并排 OBJ 切成单棵并归一化高度 | `Resources/Tree/hero_tree.obj` | `hero_tree_single.obj` |
| `uv_bake_tree.py` | 无 UV 模型按法线投影烘焙 UV | 树三视图 + `hero_tree_single.obj` | `hero_tree_uv.obj` + `tree_atlas.png` |
| `decimate_cannon.py` | 100 万面 PBR 炮减面到 8000 面并回传 UV/法线 | `cannon_src/base.obj` + 4 张贴图 | `Resources/Weapons/plasma_cannon.*` |

## 环境变量

| 变量 | 含义 | 容器内默认 |
|---|---|---|
| `ART_IN` | 外部输入素材目录（扁平，按原文件名取） | `/art/in` |
| `ART_OUT` | Unity 资源根，对应 `Assets/Resources` | `/work/Assets/Resources` |
| `ART_PREVIEW` | 预览图输出目录 | `/art/out/preview` |

三个变量都不设时，脚本仍使用开发机绝对路径，行为与之前完全一致。

## 本地运行

```bat
python -m pip install -r requirements.txt
python selftest.py
python slice_foliage.py
```

## 容器运行

```bat
cd ..\..\docker
docker compose run --rm pipeline selftest.py
docker compose run --rm pipeline decimate_cannon.py
```

## 依赖

见 `requirements.txt`。核心是 `numpy` / `scipy`（连通域、KD 树）、`Pillow`（切图）、
`fast-simplification`（四边形坍缩减面）。
