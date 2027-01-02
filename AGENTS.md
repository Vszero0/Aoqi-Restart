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
     ```bash
     python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-unity-verify/scripts/verify_unity_build.py"
     ```
   - `verify_unity_build.{py,ps1}` 以 C# 9.0（`-langversion:9.0`）编译并在无 Unity 原生绑定的独立 Mono 下执行单测；需要被单测调用的纯逻辑/读表方法必须隔离 `UnityEngine` 调用（必要时使用 `[MethodImpl(MethodImplOptions.NoInlining)]`）。
3. **Unity 分辨率、UI 与生命周期避坑**：
   - **坚持现代 16:9 分辨率基准**：游戏窗口与目标画幅统一为 **16:9**（逻辑 `960×540` / 高清 `1920×1080`）；1:1 复刻的官方 Flash 舞台（`FlashStage_1920x1120` = 2× 官方 `960×560` 12:7 舞台）在 16:9 画面内**居中完整自适应**（左右自然留黑边或背景延伸铺满），**绝不**上下裁切官方 UI/播片，也不要把窗口比例改离 16:9。
   - **绝不**在面板自身的 `Start()` 中调用 `panelRoot.SetActive(false)`（会导致首次点击打开失效）；按钮事件使用幂等 `EnsureBound()` 并在 `Awake()` 和 `Open()` 中调用。
   - **绝不**在默认 inactive 对象的 `Start()` 里订阅跨面板或 `GameFlowManager` 事件；统一挂在常驻激活对象（如 `MainHudController`）上。
   - 动态创建的 `Texture2D` / `Sprite` / `RenderTexture` 必须在 `OnDestroy()` 中显式 `Destroy()` / `Release()`，防止切场景内存泄漏。
   - 官方面板 Hierarchy 必须维持 `01_Frame_Static` / `02_Core_Classic` / `03_Modern_Optional` 三层结构，且运行时代码对 `03_Modern_Optional` 引用必须完全判空（允许用户在 Hierarchy 直接删除）。
   - **Prefab 冻结纪律**：6 大核心 UI 面板已冻结为 `Assets/_Project/Prefabs/UI/` 下的独立 Prefab（Bootstrap Once → Freeze Prefab → Hand-Polish）；日常修改走 Prefab Mode 或运行时脚本，**切勿**误用会覆写手工布局的旧版重建/Danger 菜单。
   - 场景可交互建筑与常驻 NPC 统一采用 `WorldHoverSign` 悬浮招牌规范（入场 3 秒 + 悬停复现 + 精确热区），不保留重复静态按钮或双层名牌；**严禁随便把原版地图里的无关装饰物（如空石台、普通石头/柱子）强行当作精灵挑战或活动入口**——所有挑战/活动地图入口必须取自原版场景 SWF 自带的交互机关（如 `mcNuoYaTraining`、`yanspace` 的 `spFirst..spEvolution`）或该活动 SWF 自带的原生 `SceneObj`/`SceneIcon`（若原版就是从 HUD 引导面板进入则走原版 HUD 入口）。详细见 `aoqi-world-scene` Skill。
4. **C# 常见语法红线**：
   - C# 字符串插值格式说明符用 `{id:D2}` / `{seq:D4}`，**绝不**写 Python 风格的 `{id:02d}`。
   - 任何影响战斗确定性的代码禁止依赖 `Dictionary` 遍历顺序或未受 `BattleRng` 控制的随机源。
5. **官方双数据源取舍红线（Flash 绝对优先，防止误用 H5 返工）**：
   - **`LocalAssets/raw/aoqi-flash/` 为视觉、UI、表现与经典交互的第一权威源**：所有 UI 面板/按钮/提示框/图标（`ui_core/`、`ui_panels/`）、场景与大地图（`scenes/`、`map_areas/`）、精灵战斗动作（`action/`）、普攻/超杀/Buff 特效（`effect_normal/`、`effect_super/`、`buffers/`、`common/`）、BGM（`music/`）及客户端交互逻辑（AS3 / `flash_version_manifest.xml` / `ui_core/config_config.swf`），**一律以 Flash 端为准，严禁偷懒用 H5 端的 `.fui` / `*_atlas0.png` / `.mix` 替代 UI、布局或动画**。
   - **`LocalAssets/raw/aoqi-h5/` 仅作为结构化静态表与静态头像补充源**：仅用于批量查询纯 JSON 静态数据（如 `petdictionarydata.json`、`petdata.json`、`petevoconfig.json`、`skill_config.json`、`heroskillconfig.json`、`buffer_config.json`、`ConfigureFormationDefines.json`、`itemdata.json`、`npcconfig.json`、`stargodconfig.json`）以及 `pets/{id}/` 静态图参考；**若 H5 现代改版配置与初代五王 Flash 端冲突，一律以 Flash 端与项目经典定位为准**。
6. **原版体验还原优先红线（Faithful-First，严禁擅自加戏与发散）**：
   - **先复刻原版，后克制微调**：核心玩法循环（战斗/培养/挑战）成型前，交互、视听与流程一律以还原官方 Flash 原版为准；现阶段只允许做**单机化去糟粕与必要止痛**（去氪金、去每日体力/次数锁、降重复操作摩擦），禁止在原版复刻到位前自创子系统或大幅魔改体验。
   - **零 AI 绘美术、零重绘特效、零无据增音效**：严禁引入 AI 绘制/重绘的 UI 图片或特效，严禁给原版无音效的战斗/UI 环节擅自填充非原版音效；单机必需的新增设置/提示控件，**只能复用官方 Flash 原包拆出的底框与按钮样式拼装**，守护怀旧记忆一致性。
   - **战斗音效保留现状**。原版 Flash 战斗没有音效，现有战斗音效由项目作者额外加入，属于重制版体验增强。不要按“原版缺失”清理或补配。BGM 仍按原版来源核对。
   - **玩法依赖树拉动扩张 & 严禁私改获取途径**：新增地图、精灵、小游戏或机制必须服务于打通当前目标玩法闭环的真实前置依赖（如“阿修挑战 → 补齐不死星玩法 → 回头闭环修尔”），严禁主闭环外横向发散；**任何原版拥有专属小游戏/任务/挑战/活动获取方式的精灵，严禁图省事私自改为野外捕捉或商店购买**——必须查清原版 Flash 活动 SWF/AS3 并按原版玩法逐个复刻，未能即时完成时如实标注待复刻并汇报用户排期。
7. **视觉检查卫生**：
   - 批量检视导出图/QA 图时使用拼贴图或交由隔离的子代理查看，避免向主对话直接读入大量图片。
8. **排查效率与大文件/脚本卫生（防多轮串行空耗）**：
   - **复合取证，禁止挤牙膏**：排查问题时优先用 **1 条复合诊断脚本** 或 **单轮并行多次 `read_file`** 一次性取齐全部证据，禁止连续 10+ 轮单步串行试探。
   - **大文件区块索引**：超过 500 行的核心 C# 文件（如 `Phase2WorldPanelBuilder.cs`、`SaveProfileModels.cs`、`MainHudController.cs`）优先按模块拆分或在顶部维护极简 `// === SECTION MAP ===` 注释，减少分段盲读。
   - **脚本语义化命名**：`LocalAssets/work/` 下可复用的导出/打包脚本统一命名为 `compile_<module>_1to1.py` / `export_<module>.py` / `pack_<module>.py`，避免 `more.py`、`baseq.py` 等无语义临时名。

---

## 3. 多对话与 Git Worktree 协作规范

- **端到端一致性与精简代码**：单个小/中功能由当前 Agent 从设计、素材准备、编码到验收一气呵成，减少跨上下文转述损耗；写精炼惯用的代码与高价值单测，**避免过度防御样板和冗余测试**。
- **并行文件边界**：并行开多个对话或独立分支时，明确各自负责的文件范围，不顺手“重构”任务边界外的共享文件（如 `MainHudController.cs`、`GameFlowManager.cs`、`SaveProfileModels.cs`、`Aoqi.Core`）。
- **Worktree 共享外部素材**：独立 git worktree 通过在根目录放置被忽略的 `external_root.txt`（指向主仓 `ExternalData`）共享素材，由 `GameFlowManager.ResolveExternalBasePackDir()` 自动解析，切勿硬编码绝对路径。
- **交付前独立核验**：任何改动交付前必须实跑 `verify_unity_build.py`（全绿 `failed=0`）、核查 `git status --short` 与 `git diff --stat`，涉及视觉改动需经 QA 拼图检查。详见 `aoqi-unity-verify` Skill。

---

## 4. 项目文档与 Skill 索引（按需阅读，勿满仓盲搜）

### 设计与契约文档 (`docs/` — 总索引见 `docs/README.md`)
- `docs/architecture/project-vision.md` — **项目顶层定位与总纲（SSOT）**：时代边界、五项红线（含原版还原优先）、核心玩法主循环与 M0–M5 里程碑
- `docs/architecture/system-map.md` — 全项目模块地图、24 场景流转、脚本/测试与 `Assets/_Project/Configs/` 总表、Editor 菜单清单
- `docs/progression/精灵培养体系v1.md` — **现役默认培养与战斗数值基线（已实装）**：四线养成（等级/天赋/星神/潜能）、25×25 克制矩阵与战力公式（历史对照见 `cultivation.md`）
- `docs/battle/engine-architecture.md` — `Aoqi.Core` 双引擎架构（现役 `BattleEngineV1` + 兼容旧 `BattleEngine`）、xorshift32 RNG 与回放指纹规范
- `docs/battle/rules.md` — 经典基础 + 初代神属性时代战斗规则 v2（25×25 克制表、官方 `petdata` 面板公式、Boss 覆写剥离与无学习力口径）
- `docs/battle/classic-skills-v1.md` & `docs/battle/pet-trial.md` — `CultivationV1` 经典精灵普攻/超杀结算校准与图鉴精灵试用/战报规范
- [战斗演出规范与验收基线](docs/battle/visual-spec.md) — P0–P4 已收尾。第 3 节查帧序和挂点，第 7 节查常速、4× 和多目标对照，第 8 节查运行时入口。
- `docs/progression/roster-roadmap.md` & `roster-contract.md` — 时代精灵蓝图、120 宠基线与挑战驱动增量（当前 171 宠 / 174 条 V1 表）、25 属性 `CatalogReader` 校验契约
- `docs/progression/save-and-progression.md` — 存档 Schema v2（`PlayerSaveProfile` 含培养 V1 / 纸片人 / 序章 / 挑战进度）、不变量、原子发奖与 `BattleV1Bridge` 往返契约
- `docs/world/prologue-onboarding.md` — 5–10 分钟序章新手引导（9 拍状态机、三线教学战与 Beat 4 实景奇奇联动，已实装）
- `docs/world/paperdoll-system.md` — 人物纸片人系统定稿（一代经典魔模、飞行/V1 坐骑/施法/表情、奇奇+跟随宠、人物卡 5 页签、平滑寻路与四层 Y-Sort，Phase 1 已实装）
- [挑战系统契约](docs/world/challenge-system.md) 与 [王者之路第一页](docs/world/kingroad-page1.md) — 小不五胜与解封、阿修漫画领宠、修尔专属布阵与战后回流。王者之路已接预览，破阵战斗待接。
- `docs/pipeline/asset-pipeline.md` — `ExternalData/packs/base` 目录协议、资产总控台（含 Syncthing 双机同步面板）、图集/帧事件与安全门

### 流程型 Skill (`.agents/skills/`)
- `aoqi-unity-verify` — **唯一权威**的无侵入 Roslyn+MonoRunner 编译单测脚本（任何 C# 改动交付前必跑）与 Worktree 卫生规范（**所有模块适用**）
- `aoqi-world-scene` — 1:1 大世界场景 6 层建设规范：地形/碰撞/平滑寻路/BGM、分层动态 FX 与 `WorldDepthSort` 四层遮挡、传送门/入场播报/区域小地图、统一 `WorldHoverSign` 悬浮招牌、1:1 官方野外刷怪生态与 `audit_world_scenes.py` 巡检（**大世界场景专项**）
- `aoqi-flash-ui-panel` — 官方 Flash SWF → 1:1 Stage-Space 0px 导出 → 视觉 QA → 三层减法 Prefab uGUI 面板重建 SOP（**UI 面板专项**）
- [`aoqi-challenge-minigame`](.agents/skills/aoqi-challenge-minigame/SKILL.md) — 制作、排查或验收活动小游戏、剧情领宠、条件进化、破阵与 Boss 挑战时先读。Codex 与 Antigravity 共用此入口，未自动发现时直接读链接文件。按实际交互选流程，核对前置、发奖、重进和战后回流。
- [aoqi-pet-battle-content](.agents/skills/aoqi-pet-battle-content/SKILL.md) — 战斗表现与命中反馈先看 §3D。新增/修改精灵、进化链、阵型、英雄技/被动/DOT 时的 25 属性、双表（overlay + `cultivation-v1`）+ `ClassicSkillBook` + 打包 + 单测同步清单（**战斗与数值内容专项**）
- `aoqi-asset-pipeline` — 四层实时查库（`audit_local_assets.py`）、Flash/H5 官方 CDN 拉取、FFDec 2× MSAA 通用打包（`pack_units.py`）、资产总控台与 Win ↔ macOS 双机 Syncthing 管理 SOP（**外部资源管理专项**）

---

## 5. 文档与 Skill 更新纪律

1. **踩坑即沉淀**：同类错犯第 2 次、或排查超过 10 分钟的隐蔽坑，立刻追加 1–3 行到本文件或对应 `SKILL.md`。
2. **大阶段收尾或上下文偏重（>150K）**：先把新确立的契约/踩坑写回 `docs/` 或 `SKILL.md`，再按需 `/compact` 或开启干净新对话继续推进。
3. **分支合并收口**：功能分支（如 `feat/quest-core`）合回 `master` 时，同步更新 `system-map.md` / 契约文档中变动的配置文件与模块入口。
4. **保持精简**：本文件超过 150 行时将细节下沉至 `docs/` 对应模块目录或具体 `SKILL.md`。
