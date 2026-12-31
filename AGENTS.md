# Aoqi-Restart Agent Guidelines (Antigravity & Codex CLI)

《奥奇传说》经典基础属性 + 初代五大神属性时代（覆盖 20 基础属性 + 神草/神水/神火/神光/神暗 + 英雄 + 召唤师，止步于 2016 超神/神职之前）单机同人重制项目（**Unity 2022.3.62f2 / 2D URP / C# 9.0**）。
本文件由 Antigravity 与 Codex CLI 共同自动加载，仅保留**跨模块铁律、协作边界与知识索引**；专项流程与数据契约见下方索引。

---

## 1. 工程与程序集边界（严格遵守）

| 程序集 | 允许依赖 | 职责与禁区 |
|---|---|---|
| `Aoqi.Core` | 无（`noEngineReferences: true`） | 纯 C# 确定性战斗引擎；**严禁**引用 `UnityEngine`、JSON 库、文件系统、系统时间或静态可变状态 |
| `Aoqi.Data` | `Aoqi.Core` | DTO、严格 JSON 解析、存档/成长/奖励/战斗桥接；不构造场景对象，公开签名不泄漏 JSON 类型 |
| `Aoqi.Runtime` | `Aoqi.Core`, `Aoqi.Data`, `UnityEngine.UI`, `Unity.TextMeshPro` | 场景流转、大世界、HUD/面板、战斗回放与外部素材加载；**绝不**重算战斗数值 |
| `Aoqi.Editor` | `Core`, `Data`, `Runtime`, `UI`, `TMP`（仅 Editor） | 场景/面板构建器、校验工具；玩家运行时不得依赖 Editor |
| `Aoqi.Tests.EditMode` | `Core`, `Data`, `TestRunner`, `NUnit`（仅 Editor） | 纯逻辑、数据、存档与规则单测；独立 MonoRunner 可秒跑 |

---

## 2. 全局铁律（NEVER Violate）

1. **版权与 Git 洁癖**：
   - **绝不**提交 `LocalAssets/*`、`ExternalData/*`、`Assets/StreamingAssets/External/*`、`external_root.txt`、`*.swf`、`*.zip` 等版权或原始资源。
   - 交付前必查 `git status --short` 与 `git diff --stat`，严禁带入与当前任务无关的改动。
2. **Unity Editor 进程与编译验证安全**：
   - **绝不**在 `Temp/UnityLockfile` 存在时强杀 Unity 进程或运行 `Unity.exe -batchmode`。
   - 任何 C# 改动后，必须通过无侵入 Roslyn + MonoRunner 脚本验证 **5 程序集 0 报错 + 全部 EditMode NUnit 单测通过**（Win / macOS 通用推荐 `verify_unity_build.py`，Windows 也可跑 `.ps1`）：
     ```powershell
     python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-codex-and-verify/scripts/verify_unity_build.py"
     ```
   - `verify_unity_build.{py,ps1}` 以 C# 9.0（`-langversion:9.0`）编译并在无 Unity 原生绑定的独立 Mono 下执行单测；需要被单测调用的纯逻辑/读表方法必须隔离 `UnityEngine` 调用（必要时使用 `[MethodImpl(MethodImplOptions.NoInlining)]`）。
3. **Unity 分辨率、UI 与生命周期避坑**：
   - **坚持现代 16:9 分辨率基准**：游戏窗口与目标画幅统一为 **16:9**（逻辑 `960×540` / 高清 `1920×1080`）；1:1 复刻的官方 Flash 舞台（`FlashStage_1920x1120` = 2× 官方 `960×560` 12:7 舞台）在 16:9 画面内**居中完整自适应**（左右自然留黑边或背景延伸铺满），**绝不**上下裁切官方 UI/播片，也不要把窗口比例改离 16:9。
   - **绝不**在面板自身的 `Start()` 中调用 `panelRoot.SetActive(false)`（会导致首次点击打开失效）；按钮事件使用幂等 `EnsureBound()` 并在 `Awake()` 和 `Open()` 中调用。
   - **绝不**在默认 inactive 对象的 `Start()` 里订阅跨面板或 `GameFlowManager` 事件；统一挂在常驻激活对象（如 `MainHudController`）上。
   - 动态创建的 `Texture2D` / `Sprite` / `RenderTexture` 必须在 `OnDestroy()` 中显式 `Destroy()` / `Release()`，防止切场景内存泄漏。
   - 官方面板 Hierarchy 必须维持 `01_Frame_Static` / `02_Core_Classic` / `03_Modern_Optional` 三层结构，且运行时代码对 `03_Modern_Optional` 引用必须完全判空（允许用户在 Hierarchy 直接删除）。
   - **Prefab 冻结纪律**：6 大核心 UI 面板已冻结为 `Assets/_Project/Prefabs/UI/` 下的独立 Prefab（Bootstrap Once → Freeze Prefab → Hand-Polish）；日常修改走 Prefab Mode 或运行时脚本，**切勿**误用会覆写手工布局的旧版重建/Danger 菜单。
   - 场景可交互建筑与常驻 NPC 统一采用 `WorldHoverSign` 悬浮招牌规范（入场 3 秒 + 悬停复现 + 精确热区），不保留重复静态按钮或双层名牌；详细见 `aoqi-world-scene` Skill。
4. **C# 常见语法红线**：
   - C# 字符串插值格式说明符用 `{id:D2}` / `{seq:D4}`，**绝不**写 Python 风格的 `{id:02d}`。
   - 任何影响战斗确定性的代码禁止依赖 `Dictionary` 遍历顺序或未受 `BattleRng` 控制的随机源。
5. **官方双数据源取舍红线（Flash 绝对优先，防止误用 H5 返工）**：
   - **`LocalAssets/raw/aoqi-flash/` 为视觉、UI、表现与经典交互的第一权威源**：所有 UI 面板/按钮/提示框/图标（`ui_core/`、`ui_panels/`）、场景与大地图（`scenes/`、`map_areas/`）、精灵战斗动作（`action/`）、普攻/超杀/Buff 特效（`effect_normal/`、`effect_super/`、`buffers/`、`common/`）、BGM（`music/`）及客户端交互逻辑（AS3 / `flash_version_manifest.xml` / `ui_core/config_config.swf`），**一律以 Flash 端为准，严禁偷懒用 H5 端的 `.fui` / `*_atlas0.png` / `.mix` 替代 UI、布局或动画**。
   - **`LocalAssets/raw/aoqi-h5/` 仅作为结构化静态表与静态头像补充源**：仅用于批量查询纯 JSON 静态数据（如 `petdictionarydata.json`、`petdata.json`、`petevoconfig.json`、`skill_config.json`、`heroskillconfig.json`、`buffer_config.json`、`ConfigureFormationDefines.json`、`itemdata.json`、`npcconfig.json`、`stargodconfig.json`）以及 `pets/{id}/` 静态图参考；**若 H5 现代改版配置与初代五王 Flash 端冲突，一律以 Flash 端与项目经典定位为准**。
6. **视觉检查卫生**：
   - 批量检视导出图/QA 图时使用拼贴图或交由隔离的子代理查看，避免向主对话直接读入大量图片。
7. **排查效率与大文件/脚本卫生（防多轮串行空耗）**：
   - **复合取证，禁止挤牙膏**：排查问题时优先用 **1 条复合诊断脚本** 或 **单轮并行多次 `read_file`** 一次性取齐全部证据，禁止连续 10+ 轮单步串行试探。
   - **大文件区块索引**：超过 500 行的核心 C# 文件（如 `Phase2WorldPanelBuilder.cs`、`SaveProfileModels.cs`、`MainHudController.cs`）优先按模块拆分或在顶部维护极简 `// === SECTION MAP ===` 注释，减少分段盲读。
   - **脚本语义化命名**：`LocalAssets/work/` 下可复用的导出/打包脚本统一命名为 `compile_<module>_1to1.py` / `export_<module>.py` / `pack_<module>.py`，避免 `more.py`、`baseq.py` 等无语义临时名。

---

## 3. 多对话 / Git Worktree / Codex CLI 协作规范

- **分工原则（省 AGY 额度）**：坚持 **「AGY 负责设计拆解与独立验收 + Codex CLI 负责重度落地」**。凡涉及新功能/多文件改造、或**≥3 处视觉/功能返工**，优先打包派发给 `codex exec`（视觉返工附 `-i <红框截图>`）一次改完，避免高上下文的 AGY 亲自跑数十轮微调。
- **分模块文件所有权与防过度工程**：并行开多个对话或派发 `codex exec` 时，必须在提示词中声明**允许修改的文件白名单**，不顺手“重构”白名单外的共享文件；同时明确约束 Codex **不要写过度防御代码和冗余测试**。
- **Worktree 共享外部素材**：独立 git worktree（如 `Aoqi-Restart-quest-core`）通过在根目录放置被忽略的 `external_root.txt`（指向主仓 `ExternalData`）共享素材，由 `GameFlowManager.ResolveExternalBasePackDir()` 自动解析，切勿硬编码绝对路径。
- **不轻信自报**：`codex exec` 完成后，协调者必须独立核验 `verify_unity_build.py`（Windows 亦可跑 `.ps1`）、`git diff --stat` 与（涉及视觉时）QA 截图，确认无误后再交付给用户。详见 `aoqi-codex-and-verify` Skill。

---

## 4. 项目文档与 Skill 索引（按需阅读，勿满仓盲搜）

### 设计与契约文档 (`docs/` — 总索引见 `docs/README.md`)
- `docs/architecture/project-vision.md` — **项目顶层定位与总纲（SSOT）**：时代边界、四项红线、核心玩法主循环与 M0–M5 里程碑
- `docs/architecture/system-map.md` — 全项目模块地图、24 场景流转、脚本/测试与 `Assets/_Project/Configs/` 总表、Editor 菜单清单
- `docs/progression/精灵培养体系v1.md` — **现役默认培养与战斗数值基线（已实装）**：四线养成（等级/天赋/星神/潜能）、25×25 克制矩阵与战力公式（历史对照见 `cultivation.md`）
- `docs/battle/engine-architecture.md` — `Aoqi.Core` 双引擎架构（现役 `BattleEngineV1` + 兼容旧 `BattleEngine`）、xorshift32 RNG 与回放指纹规范
- `docs/battle/rules.md` — 经典基础 + 初代神属性时代战斗规则 v2（25×25 克制表、官方 `petdata` 面板公式、Boss 覆写剥离与无学习力口径）
- `docs/battle/classic-skills-v1.md` & `docs/battle/pet-trial.md` — `CultivationV1` 经典精灵普攻/超杀结算校准与图鉴精灵试用/战报规范
- `docs/battle/visual-spec.md` — 官方 Flash 战斗演出规范（T1–T5 大招、连击、反馈布局调校工作台与表现层 5 模块解耦）
- `docs/progression/roster-roadmap.md` & `roster-contract.md` — 时代精灵蓝图、120 宠基线与挑战驱动增量（当前 146 宠 / 149 条 V1 表）、25 属性 `CatalogReader` 校验契约
- `docs/progression/save-and-progression.md` — 存档 Schema v2（`PlayerSaveProfile` 含培养 V1 / 纸片人 / 序章 / 挑战进度）、不变量、原子发奖与 `BattleV1Bridge` 往返契约
- `docs/world/prologue-onboarding.md` — 5–10 分钟序章新手引导（9 拍状态机、三线教学战与 Beat 4 实景奇奇联动，已实装）
- `docs/world/paperdoll-system.md` — 人物纸片人系统定稿（一代经典魔模、飞行/V1 坐骑/施法/表情、奇奇+跟随宠、人物卡 5 页签、平滑寻路与四层 Y-Sort，Phase 1 已实装）
- `docs/world/challenge-system.md` & `docs/world/kingroad-page1.md` — `ChallengeCore` 通用挑战底座 + `PreBattlePrepModal`、修尔线与星树禁地小不/不死星实装契约、王者之路第一页（UI 已接，破阵战斗待接）
- `docs/pipeline/asset-pipeline.md` — `ExternalData/packs/base` 目录协议、资产总控台（含 Syncthing 双机同步面板）、图集/帧事件与安全门

### 流程型 Skill (`.agents/skills/`)
- `aoqi-codex-and-verify` — **唯一权威**的无侵入 Roslyn+MonoRunner 编译单测脚本（任何 C# 改动交付前必跑）、Worktree 校验与 `codex exec` 派单验收 SOP（**所有模块适用**）
- `aoqi-world-scene` — 1:1 大世界场景 6 层建设规范：地形/碰撞/BGM、分层动态 FX、传送门/入场播报/区域小地图、统一 `WorldHoverSign` 交互物与 NPC 悬停招牌、1:1 官方野外刷怪生态与 `audit_world_scenes.py` 巡检（**大世界场景专项**）
- `aoqi-flash-ui-panel` — 官方 Flash SWF → 1:1 Stage-Space 0px 导出 → 视觉 QA → 三层减法 Prefab uGUI 面板重建 SOP（**UI 面板专项**）
- `aoqi-pet-battle-content` — 新增/修改精灵、进化链、阵型、英雄技/被动/DOT 时的 6 表 + 打包 + 单测同步清单与官方枚举速查（**战斗与数值内容专项**）
- `aoqi-asset-pipeline` — 四层实时查库（`audit_local_assets.py`）、Flash/H5 官方 CDN 拉取、FFDec 2× MSAA 通用打包（`pack_units.py`）与 `ExternalData/packs/base/` 管理 SOP（**外部资源管理专项**）
- `aoqi-session-handoff` — 一键生成动态交接单（`LocalAssets/work/handoffs/`）并自动拉起干净新短对话（**防长对话膨胀与 `/compact` 失忆**）

---

## 5. 文档与 Skill 更新纪律

1. **踩坑即沉淀**：同类错犯第 2 次、或排查超过 10 分钟的隐蔽坑，立刻追加 1–3 行到本文件或对应 `SKILL.md`。
2. **大阶段收尾或上下文偏重（>150K）**：先把新确立的契约/踩坑写回 `docs/` 或 `SKILL.md`，并主动提示用户是否执行 `aoqi-session-handoff` **一键换新短对话**（优先于在巨型老对话里反复 `/compact`）。
3. **分支合并收口**：功能分支（如 `feat/quest-core`）合回 `master` 时，同步更新 `system-map.md` / 契约文档中变动的配置文件与模块入口。
4. **保持精简**：本文件超过 150 行时将细节下沉至 `docs/` 对应模块目录或具体 `SKILL.md`。
