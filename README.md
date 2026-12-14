# 尸潮森林 VR（Zombie Forest VR）

PICO Neo 3 平台的 VR Roguelike 打僵尸小游戏。玩家在程序化生成的森林中，左手能量刃、右手枪械，
逐层清剿尸潮，每层结束三选一词条构筑 Build，死亡或通关结算。

> 课程大作业项目。工程为 **Unity 2022.3.62f1c1 + PICO Integration 2.5.3**，
> 目标平台 Android / arm64 / IL2CPP，包名 `com.picodev.zombieforest`。

---

## 一、环境要求

| 组件 | 版本 / 说明 |
|---|---|
| Unity Editor | 2022.3.62f1c1（本机 `E:\unity\Editor\Unity.exe`） |
| PICO Integration SDK | 2.5.3（本地包 `Packages/com.unity.xr.picoxr`） |
| Android 构建支持 | Unity 内置 AndroidPlayer（SDK / NDK / JDK 随编辑器） |
| 脚本后端 | IL2CPP，目标架构 ARM64 |
| 最低 API | Android 10（API 29） |
| 图形 API | Vulkan + OpenGLES3 |
| 真机 | PICO Neo 3（`PA7N10MGG7170305W`，Android 10） |

> ⚠️ **工程路径不能含中文**。Unity 对非 ASCII 工程路径会直接抛
> `Invalid project path ... contains non-ASCII characters`，Android 打包必失败。
> 因此工程固定放在 `E:\unityhud\ZombieForestVR`。

---

## 二、目录结构

```
ZombieForestVR/
├─ Assets/
│  ├─ Scripts/          15 个 C# 玩法脚本（见下表）
│  ├─ Editor/           预览与构建工具（菜单 Tools/ZombieForest/*）
│  ├─ Resources/
│  │  ├─ Foliage/       草、树、地表贴图
│  │  ├─ Fonts/         SimHei.ttf（中文 UI）
│  │  ├─ Hands/         手部网格
│  │  ├─ Tree/          树模型（hero_tree_uv.obj + tree_atlas.png）
│  │  ├─ Weapons/       手枪 / 等离子炮 / 剑模型与 PBR 贴图
│  │  ├─ Zombie/        僵尸模型
│  │  └─ ZombieTypes/   三类型僵尸卡面
│  ├─ Scenes/           SampleScene（空场景，运行时自举）
│  ├─ SourceModels/     原始模型源文件（不参与构建）
│  └─ XR/ XRI/          PICO / XR Interaction 配置
├─ Packages/            manifest + PICO SDK 本地包
├─ ProjectSettings/     工程设置（XR、图形、播放器）
├─ Builds/
│  ├─ Android/          APK 产物（不入库）
│  └─ Preview/          预览与验收截图（入库）
└─ Server/              配套后端（Spring Boot，独立子工程）
```

### 核心脚本

| 脚本 | 职责 |
|---|---|
| `ZombieGameManager` | 波次 / 生命 / 分数 / HUD，`[RuntimeInitializeOnLoadMethod]` 自启动 |
| `ShooterRig` | 头显 + 双手位姿驱动（`InputDevices` 手动更新） |
| `ForestBuilder` | 程序化地形、草、树、岩石与环境光照 |
| `Foliage` | 植被卡片网格、Cutout 材质、GPU Instancing 批量绘制 |
| `ZombieSpawner` | 按层刷怪、类型权重 |
| `Zombie` | 僵尸 AI、程序化/模型外观、受击与死亡 |
| `SwordWeapon` | 近战挥砍、刀光、进化外观 |
| `RifleWeapon` | 枪口射线射击、准星、瞄准吸附、进化外观 |
| `Perks` | 词条池、稀有度抽取、按武器体系分池、属性聚合 |
| `PerkChoiceUI` | 三选一悬浮卡牌（VR 抓取 / 鼠标点选） |
| `SwordWave` / `HitFeedback` | 刀波投射物、命中反馈 |
| `GameFont` | 中文字体统一加载 |
| `RuntimeUtil` | 编辑模式 / 播放模式兼容的对象销毁 |

---

## 三、构建与运行

### 3.1 图形界面

1. 打开 `E:\unityhud\ZombieForestVR`（编辑器版本须为 2022.3.62f1c1）。
2. 菜单 `Tools/ZombieForest/Configure PICO` —— 注册 `PXR_Settings` 并切换 Android 平台。
3. 菜单 `Tools/ZombieForest/Build Android APK` —— 产物 `Builds/Android/ZombieForestVR.apk`。

> 打包前必须**退出 Play 模式**，否则 `BuildPipeline.BuildPlayer` 直接 Failed。

### 3.2 命令行（CI / 批处理）

```bat
"E:\unity\Editor\Unity.exe" -batchMode -buildTarget Android ^
  -projectPath E:\unityhud\ZombieForestVR ^
  -executeMethod ZombieBuildRunner.BuildAll ^
  -logFile build.log
```

退出码 0 表示成功；日志中检索 `[BallShooter] Build result: Succeeded errors=0`。

### 3.3 装机

```bat
adb install -r Builds\Android\ZombieForestVR.apk
```

`adb` 位于 `E:\unity\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe`。

---

## 四、预览工具（免装机验证）

菜单 `Tools/ZombieForest/` 下提供编辑模式渲染工具，直接输出 PNG，避免反复打包装机：

| 菜单 | 输出 |
|---|---|
| ① 设置主场景 / ② 打开主场景 | 场景初始化 |
| ③ 生成森林预览 / ④ 清理预览 | 森林与植被构图 |
| ⑤ 渲染武器进化预览 | 枪 / 刀 三态对比 |
| ⑥ 渲染森林预览 | 植被与环境 |
| ⑦ 渲染僵尸类型预览 | 三种僵尸 |
| ⑧ 检查树模型 / ⑨ 手枪 / ⑩ 离子炮 / ⑫ 左手剑 | 模型三视图 |
| ⑪ 导出左手剑模型 | 合并 FBX 零件为单网格 |
| ⑬ 恢复游戏场景 | 预览后复原 SampleScene |

> 预览工具会临时 `NewScene`，`PreviewSceneGuard` 会在进入 Play 前自动切回 `SampleScene`，
> 避免预览残留对象与运行时自举内容叠在一起。

---

## 五、素材管线

美术素材来自设定稿与第三方模型，经 Python 脚本处理后入库：

- **切图 / 抠背景**：连通域 + 低饱和高亮判定 + 形态学腐蚀去白边 → `Assets/Resources/Foliage`、`ZombieTypes`。
- **模型减面**：`fast_simplification` 四边形坍缩 + KD 树最近三角回传 UV/法线 → 百万面模型降至数千面（如等离子炮 100 万 → 8000 面）。
- **无 UV 模型贴图**：按顶点法线投影三视图烘焙 `vt` → 树模型可复现设定图配色。
- **多零件模型合并**：FBX 按材质族合并为单网格多 SubMesh（剑模型 51 零件 → 1 网格 4 材质）。

---

## 六、版本管理

- 仓库根为本目录，`.gitignore` 已排除 `Library/`、`Temp/`、`Logs/`、`UserSettings/`、
  IDE 自动生成工程文件与 APK 产物；**源码、资源、`ProjectSettings`、预览截图入库**。
- 提交信息建议格式：`feat(武器): 等离子炮模型替换`、`fix(UI): HUD 镜像`、`perf(植被): GPU Instancing`。

```bat
git add -A
git commit -m "feat(xxx): ..."
git status
```

---

## 七、性能基线（PICO Neo 3 实测）

| 指标 | 数值 |
|---|---|
| 帧率 | 90 / 90 FPS |
| CPU 帧时间 | ≈ 2.5 ms |
| GPU 帧时间 | ≈ 7.6 ms |
| 总帧时间 | ≈ 10.5 ms（预算 11.1 ms） |

预算已用约 95%。继续增加僵尸数量前需先做优化（合批、LOD、剔除）。
