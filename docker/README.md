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

## 四、当前机器状态

编写本配置时本机**未安装 Docker Desktop**（`docker` 命令不存在，WSL 被安全策略禁用），
因此 `docker build` / `compose up` **尚未在本机实跑**。配置已完成并通过以下静态校验：

- `docker-compose.yml` YAML 解析通过，服务/卷/profile 引用关系完整；
- 两个 Dockerfile 的 `COPY` 源路径均存在于工程内；
- 管线脚本 `py_compile` 全部通过，`artpath` 映射在不设环境变量时保持原路径不变。

装好 Docker Desktop 后执行 `docker compose --profile pipeline run --rm pipeline selftest.py`
即可得到运行时验证。
