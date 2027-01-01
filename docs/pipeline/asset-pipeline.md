# 本地美术与音频表现包协议 v2（ExternalData 三层管线与资产总控台）

本仓库严格遵循 **“源码与纯文本配置上 GitHub，官方美术与音频素材全留本地”** 的隔离原则：
- `.gitignore` 彻底排除 `LocalAssets/*`、`ExternalData/*`、`Assets/StreamingAssets/External/*`、`external_root.txt` 及 `*.swf / *.mix / *.zip`。
- 运行时统一通过 `GameFlowManager.ResolveExternalBasePackDir()` 从 `ExternalData/packs/base/` 动态加载外部素材包（独立 Git Worktree 可在根目录放置被忽略的 `external_root.txt` 指向主仓 `ExternalData`，零拷贝共享素材）；即使外部包缺失，核心测试与占位降级依然可安全运行。

---

## 1. 三层资产目录架构（严禁混放）

```text
LocalAssets/raw/          ──▶  LocalAssets/work/         ──▶  ExternalData/packs/base/
[原始冷库 · raw_only]          [解包/渲染 · staged]           [运行期现役成品包 · active]
```

```text
LocalAssets/                              # [Git 忽略] 原始冷库、加工区与本地资产总控台（运行时永不读取）
  raw/
    aoqi-flash/                           # 第一权威源：UI/场景/战斗动作/特效/BGM/纸片人/挑战/逻辑 SWF
      action/, effect_normal/, effect_super/, peticon/, scene_pets/
      scenes/, map_areas/, scene_effects/, scene_name_movies/
      ui_core/, ui_panels/, music/, common/, buffers/
      challenges/{five_kings,boss_system,classic_pets,minigames}/
      paperdoll_all_versions/, stargod_all_versions/
      client/                             # flash_version_manifest.xml、flash_main_config.xml
    aoqi-h5/                              # 结构化静态表与静态头像补充源（严禁拿 H5 UI 替代 Flash）
      petdictionarydata.json, petdata.json, skill_desc_config.json, config/*.json, m1/
      pets/<id>/{static,fang,large}_<id>.png
  work/                                   # FFDec 中间帧、反编译 AS3、QA 拼图与离线脚本
  asset_hub/                              # 离线可视化资产总控台（index/battle_feedback/challenge_hub/paperdoll_hub/panel）
  id-map.json                             # 项目 unitId <-> 官方 officialPetId 映射
  OFFICIAL_RESOURCE_MAP.md                # 本地离线资源地图

ExternalData/packs/base/                  # [Git 忽略] Unity 运行时直接读取的标准表现包
  data/roster.json                        # 可选运行期名册叠加层
  units/<unitId>/                         # 基础 7 件，名册精灵另含背包待机 2 件
    actions_atlas.{png,json}              # 2× MSAA 动作图集（idle/hurt/normal/super + 帧事件）
    vfx_atlas.{png,json}                  # 普攻/超杀特效图集
    pet_large.{png,json}                  # 背包/仓库 2× MSAA 官方 Flash LARGE 高清待机动画
    portrait.png, avatar.png              # 静态立绘与官方 Flash 2× MSAA 矢量高清头像（peticon<id>_A）
    super_name.png                        # 官方超杀艺术字名牌
  maps/                                   # 1920×1120 场景底图、<id>_obs.png 碰撞遮罩、动态 NPC 图集
    fx/<mapId>/                           # plate.png + manifest.json + fx_*.png + 可选 foreground.png
    signs/sign_<key>_{label,icon}.png     # 统一 WorldHoverSign 悬浮招牌文字与六边形徽章
  paperdoll/                              # 人物纸片人现役包（paperdoll_catalog.json、skins/、ui/、vfx/）
  ui/
    world_hud/, hover/, world_minimap/    # 主城底栏、官方悬停动效、18 区官方小地图与主城节点
    scene_name_movies/<mapId>.{png,json}  # 场景入场名称横幅播报图集
    wildpet/                              # 1:1 官方野怪刷新/消失/9 帧拳头、official_pet_shadow.png 与 12 帧行走表
    cultivation_v1/                       # 培养体系 v1（潜能/星神/天赋/战力横幅）官方组件贴图
    challenges/, minigames/, kingroad/    # 阿修/修尔/小不小游戏/王者之路 1:1 官方面板与蛋贴图
    collection/capture/                   # 战后选球栏的金框与两态卡面（frame、idle、selected）
    classic_popups/, buyball/, itemshop/  # 官方经典通用弹窗、精灵球商店与道具店素材
  quest/                                  # 主线对话立绘、海报与 H.264 MP4 原生播片（quest/movies/*.mp4）
  prologue/                               # 序章过场、引导与禁行素材
  collection/                             # 精灵图鉴、战后捕捉动画与 Boss 挑战面板素材
  vfx/battlemovies/, vfx/common/          # T5 专属全屏大招播片与战斗公共特效
  audio/bgm/, audio/sfx/                  # 场景/战斗 BGM 与战斗音效（MP3 / WAV）
```

### 命名与视觉约定
- 单位目录名对应名册 `id`（无前导零，如 `10` = 一叶兽、`1001` = 诺亚）。
- 战斗动作键固定为 `idle / hurt / normal / super`；精灵统一**朝右**（B 侧运行时仅水平翻转角色层，血条/飘字不翻转），脚底锚点 `(0.5, 0)`。
- 场景与 UI 基准分辨率为 `1920×1120`（2× 官方 `960×560` Flash 舞台），`PPU = 100`。

---

## 2. 自动化工具链与离线资产总控台 (`LocalAssets/asset_hub/`)

本机标准工具链为 **Python 3.12（Pillow / numpy / requests）+ JPEXS FFDec CLI（`LocalAssets/tools/ffdec/ffdec.jar`）**，所有核心脚本收敛至 `.agents/skills/`：

1. **四层实时查库**（Active Pack → Local Raw → Flash Manifest → H5 Manifest）：
   ```bash
   python .agents/skills/aoqi-asset-pipeline/scripts/audit_local_assets.py
   python .agents/skills/aoqi-asset-pipeline/scripts/audit_local_assets.py --pet 诺亚
   ```
2. **精灵素材打包与战斗动作高度校准**：
   ```bash
   python .agents/skills/aoqi-asset-pipeline/scripts/pack_units.py --ids 10,11,12
   python .agents/skills/aoqi-asset-pipeline/scripts/measure_battle_motion.py
   ```
   只补背包与仓库待机时，用 `pack_units.py --large-only --ids 598,599` 从本地 `peticon<官方ID>_L` 导出完整 25 fps 时间轴，无需重打战斗动作。用 `audit_local_assets.py` 检查 `Flash LARGE bag idle` 覆盖率。缺少专用图集时，背包可能放大战斗待机帧，导致画面模糊。

   战后选球栏由 `python .agents/skills/aoqi-asset-pipeline/scripts/pack_battle_capture.py` 从本地 `ui_panels/collection_probe/battle__catch_res.swf` 的拾取窗和卡片拆出。同步 `ui/collection/capture/` 和已有的 `ui/battle/settlement/settlement_btn_plate.png`。球图标和蓝色按钮沿用图鉴预绑定素材。概率明细、库存与按钮文字由 `BattleCaptureOverlayController` 填充，投球动画仍读 `collection/catch_fx/`。

   获得经验与升级弹窗由 `python .agents/skills/aoqi-flash-ui-panel/scripts/compile_pet_levelup_1to1.py` 从本地 `materialuse_resource.swf` 第 1 帧导出。同步 `ui/classic_popups/levelup/`、同级 `pet_gainexp_bg.png` 和弹窗配置。经验页使用居中的 FANG 方头像（60×1.328，舞台再放大 2 倍），两行红字按原文本框居中。经验条保留 Flash 的起止进度，在 0.5 秒内按游戏帧率平滑增长，先快后慢。
   升级与进化分别使用 120×120 和 130×120 的 Flash LARGE 容器，蓝色箭头按各自面板的行距导出。经验果只结算一次，按结果依次显示获得经验、升级、进化，前两页保留原形态。

   进化弹窗由 `python .agents/skills/aoqi-flash-ui-panel/scripts/compile_pet_evolution_1to1.py` 从本地 `battle_gainexp_res.swf` 重新导出。同步 `ui/classic_popups/evolution/` 和同级弹窗配置。背包、挑战和战斗结算共用 `PetGrowthView`，箭头 9 帧循环，翻牌 40 帧只播一次。Flash 把 `showNewIcon` 标签值 25 直接传给从 0 开始的 `addFrameScript`，对应第 26 帧切换形态和属性。背包与挑战在切换时解锁确认，战斗结算在末帧解锁。
3. **离线可视化资产总控台（`LocalAssets/asset_hub/index.html`）**：
   - 生成命令：`python .agents/skills/aoqi-asset-pipeline/scripts/build_asset_hub.py`（加 `--skip-thumbs` 秒级刷新）。
   - 集成 5 大本地可视化工作台：
     - **资源总览与缩略图浏览器**（`index.html`）
     - **战斗表现调校与分层浏览**（`battle_feedback.html` — 拖拽调参直接写回 `Assets/_Project/Resources/BattleFeedbackLayout.json`）
     - **挑战系统与官方 34 阵查阵工作台**（`challenge_hub.html` — 由 `build_challenge_hub.py` 生成）
     - **人物纸片人试衣 / 飞骑 / 历代 UI 对比沙盒**（`paperdoll_hub.html`）
     - **Syncthing 双机同步管理面板**（`panel.html` + `sync_hub.py` + 跨平台启动器 `open_sync.bat` / `open_sync.command`）
4. **大世界场景工具**：`export_scenepets_official.py`（12 帧行走野怪）、`bake_world_hover_sign.py`（悬浮招牌）、`audit_world_scenes.py`（全量场景巡检）。

---

## 3. Windows ↔ macOS 双机素材同步协议

- **代码与纯文本配置**：通过 GitHub 正常分支协作（根目录 `.gitattributes` 统一强制代码/配置/YAML 为 LF、`.ps1/.bat` 为 CRLF）。
- **重型外部素材**：通过 **Syncthing** 同步 `ExternalData/` 与经 `.stignore` 过滤后的 `LocalAssets/`（仅同步 `raw/`、`tools/`、`screenshot/` 与 `work/*.py`，排除 13 GB+ 的 `work/` 临时解包缓存）。
- 完整配对步骤、Mac 端必贴 `.stignore` 模板与总控台同步面板用法见 [.agents/skills/aoqi-asset-pipeline/references/syncthing-setup.md](../../.agents/skills/aoqi-asset-pipeline/references/syncthing-setup.md)。

---

## 4. 图集帧事件协议与安全门

### `actions_atlas.json`（Schema v2）帧事件时钟
战斗表现层通过图集内嵌的帧事件将动画时间轴与 `Aoqi.Core` 预先算好的 `BattleEvent` 对齐，**绝不反向驱动战斗结算**：
- 每条 clip 携带 `fps`、`frameCount`、`superCutinFrame`、`sfxFrame`、`hitFrame`、`extraHitFrames`、`sourceSize`、`refHeight` 与逐帧 `rect` / `pivot`。
- 播放时推进 `(previousFrame, currentFrame]` 跨过的标记，同帧顺序：超杀特写 → 音效 → 伤害/治疗投影；缺失时自动回退为安全默认时序。

### 优雅降级与防误传安全门
1. **无素材可编译运行**：关键资产缺失时自动降级到占位或 `fallbackVisualUnitId`，不阻塞纯逻辑单测与开源仓库编译。
2. **提交前检查**：执行 `git status --short`，确保 `LocalAssets/`、`ExternalData/`、`Assets/StreamingAssets/External/` 与 `external_root.txt` 零跟踪、零入库。
