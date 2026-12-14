# 容器化说明

本项目有两类**无 GUI、可容器化**的工作负载：素材处理管线与配套后端。Unity 编辑器本体不容器化。

```
docker/
├─ Dockerfile.pipeline     Python 素材管线镜像
├─ Dockerfile.server       Spring Boot 后端（多阶段构建）
├─ docker-compose.yml      pipeline / mysql / server 三个服务
├─ .env.example            环境变量样例
├─ art-in/                 输入素材（挂载到容器 /art/in，不入库）
└─ art-out/                预览图输出（挂载到 /art/out，不入库）
```

## 一、素材管线

```bat
cd E:\unityhud\ZombieForestVR\docker
docker compose --profile pipeline build
docker compose --profile pipeline run --rm pipeline selftest.py
docker compose --profile pipeline run --rm pipeline decimate_cannon.py
```

- 输入素材放进 `docker/art-in/`（扁平放置，文件名与脚本里一致）。
- 容器内 `ART_OUT=/work/Assets/Resources`，挂载的是工程真实资源目录，产出直接进 Unity。
- 无参数时执行 `selftest.py`，检查依赖、路径映射、目录可写与输入素材。

## 二、后端 + 数据库

```bat
copy .env.example .env
docker compose --profile backend up -d --build
curl http://localhost:8080/api/health
```

- `mysql:8.4` 首次启动自动执行 `Server/db/init.sql` 建库建表。
- `server` 通过 `SPRING_DATASOURCE_URL` 覆盖 `application.yml` 里的 `127.0.0.1`，指向 `mysql` 服务名。
- 数据库数据落在命名卷 `mysql-data`，`docker compose down -v` 会连同数据一起删除。

## 三、为什么不容器化 Unity 编辑器

不是遗漏，是技术边界：

| 障碍 | 说明 |
|---|---|
| 许可证 | Unity Editor 需要账号激活（`Unity_lic.ulf` 或 Licensing Client 联网），镜像里无法合法预置；CI 需 Personal/Pro 的 build server license |
| 图形与 GPU | 编辑器与 Android 打包链路需要 OpenGL/Vulkan 上下文与 GPU 驱动，容器内只能软件渲染，Shader 编译和预览工具会失效或极慢 |
| Android 工具链 | IL2CPP + NDK + Gradle 需要 GB 级 SDK，且与授权绑定，镜像体积与维护成本都高于收益 |
| 本项目实际流程 | 打包已用「固定版本编辑器 + `-batchMode -executeMethod`」脚本化，可复现性由版本号与命令行参数保证，容器不带来额外确定性 |

替代方案已经落地：`ZombieBuildRunner.BuildAll` + 固定 `E:\unity\Editor\Unity.exe`，
一条命令产出 APK；素材与后端由容器保证环境一致。三者组合已覆盖「环境可复现」的目标。

## 四、本机实跑结果（2026-12-14）

Docker Desktop 4.102.0 已安装到 `C:\Program Files\Docker\Docker`（数据目录
`D:\Docker\DockerDesktopWSL`），引擎 29.10.1 / Compose v5.8.1，以下全部实跑通过：

| 验证项 | 结果 |
|---|---|
| `compose --profile pipeline build` | ✅ `zombie-forest-vr/pipeline:1.0` 构建成功 |
| `run --rm pipeline selftest.py` | ✅ 依赖 / 路径映射 / 目录可写 全绿 |
| `run --rm pipeline split_tree.py` | ✅ 原始 11517 面 → 取单棵 4697 面，写入 `Assets/Resources/Tree` |
| `compose --profile backend build server` | ✅ `zombie-forest-vr/server:1.0`（Maven 多阶段，1m27s） |
| `compose --profile backend up -d` | ✅ mysql:8.4 healthy，server Running |
| `GET http://localhost:8080/api/leaderboard` | ✅ HTTP 200 + `[]`，HikariPool 已连 MySQL |

实跑中修正了两处真实问题，已提交：

1. **容器内路径映射失效**：Linux 下 `os.path.basename` 不把 `\` 当分隔符，
   映射结果是 `/art/in/E:\neat\cannon_src` 这类畸形路径。已改为先归一化成 POSIX 斜杠再运算，
   并新增 `map_asset()` 处理 `Assets/SourceModels` 这类非 `Resources` 资产。
2. **`split_tree.py` 输入路径过期**：原指向已删除的 `Tree/hero_tree.obj`，
   改为真实源文件 `Assets/SourceModels/hero_tree_4in1.obj`。

环境相关备注：

- 本机 3306 被已有 MySQL 占用，compose 里 MySQL 宿主机端口改为 **3307**（容器内仍 3306）。
- 拉基础镜像时 Docker Hub 认证被阻断（`auth.docker.io` Bad Gateway），
  改用 `docker.m.daocloud.io` 镜像源拉取后再 `docker tag` 成本地名。

