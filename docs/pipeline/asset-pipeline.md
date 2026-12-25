# 本地美术与音频表现包协议 v2（ExternalData 三层素材管线）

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
LocalAssets/                              # [Git 忽略] 原始冷库与离线下游加工区（运行时永不读取）
  raw/
    aoqi-flash/                           # 第一权威源：UI/场景/战斗动作/特效/BGM/客户端逻辑 SWF
      action/                             # battleaction/action<id>.swf
      effect_normal/, effect_super/       # battleeffect/effect{100,200}<id>.swf
      peticon/, scene_pets/               # peticon<id>.swf；场景行走宠 skin/a{id+20000:06d}.swf
      scenes/, map_areas/, scene_effects/ # 主城/外域场景、19 张区域小地图、autores 特效
      ui_core/, ui_panels/, music/        # play_res.swf(Shadow)、官方系统面板、原版 BGM
      client/                             # flash_version_manifest.xml、flash_main_config.xml
    aoqi-h5/                              # 结构化静态表与静态头像补充源（严禁拿 H5 UI 替代 Flash）
      petdictionarydata.json, petdata.json, skill_desc_config.json, config/*.json
      pets/<id>/{static,fang,large}_<id>.png
  work/                                   # FFDec 导出中间帧、QA 拼图、离线批处理脚本
  id-map.json                             # 项目 unitId <-> 官方 officialPetId 映射
  OFFICIAL_RESOURCE_MAP.md                # 本地离线资源地图

ExternalData/packs/base/                  # [Git 忽略] Unity 运行时直接读取的标准表现包
  data/roster.json                        # 可选运行期名册叠加层
  units/<unitId>/                         # 标准 7 件套（全名册 42/42 已覆盖）
    actions_atlas.png + actions_atlas.json# 2× MSAA 动作图集（idle/hurt/normal/super + 帧事件）
    vfx_atlas.png + vfx_atlas.json        # 普攻/超杀特效图集
    pet_large.png + pet_large.json        # 背包/仓库 2× MSAA 官方 Flash LARGE 高清待机动画
    portrait.png, avatar.png              # 静态立绘与官方 Flash 2× MSAA 矢量高清头像（peticon<id>_A）
    super_name.png                        # 官方超杀艺术字名牌
  maps/                                   # 1920×1120 场景底图、<id>_obs.png 碰撞遮罩、动态 NPC 图集
    fx/<mapId>/                           # plate.png + manifest.json + fx_*.png + 可选 foreground.png
    signs/sign_<key>_{label,icon}.png     # 统一 WorldHoverSign 悬浮招牌文字与六边形徽章
  ui/
    world_hud/, hover/, minimaps/         # 主城底栏、官方悬停动效、18 区官方小地图与主城节点
    scene_name_movies/<mapId>.{png,json}  # 场景入场名称横幅播报图集
    wildpet/                              # 1:1 官方野怪刷新/消失/9 帧拳头、official_pet_shadow.png
      scenepets_manifest.json             # 12 帧 4 向行走+静止表元信息（真实 Flash 注册点 pivot）
      scene_pets/scenepet_<id>.png        # 12 帧行走+Idle 贴图条
  quest/                                  # 主线对话立绘、海报与 H.264 MP4 原生播片（quest/movies/*.mp4）
  prologue/                               # 序章过场、引导与禁行素材
  collection/                             # 精灵图鉴、战后捕捉动画与 Boss 挑战面板素材
  audio/bgm/, audio/sfx/                  # 场景/战斗 BGM 与战斗音效（MP3 / WAV）
```

### 命名与视觉约定
- 单位目录名对应名册 `id`（无前导零，如 `10` = 一叶兽、`1001` = 诺亚）。
- 战斗动作键固定为 `idle / hurt / normal / super`；精灵统一**朝右**（B 侧运行时仅水平翻转角色层，血条/飘字不翻转），脚底锚点 `(0.5, 0)`。
- 场景与 UI 基准分辨率为 `1920×1120`（2× 官方 `960×560` Flash 舞台），`PPU = 100`。

---

## 2. 自动化拉取、打包与校验工具链

本机标准工具链为 **Python 3.12（Pillow / numpy / requests）+ JPEXS FFDec CLI（`LocalAssets/tools/ffdec/ffdec.jar`）**，所有核心工序均已脚本化并收敛至 `.agents/skills/`：

1. **四层实时查库**（Active Pack → Local Raw → Flash Manifest → H5 Manifest）：
   ```powershell
   python .agents/skills/aoqi-asset-pipeline/scripts/audit_local_assets.py
   python .agents/skills/aoqi-asset-pipeline/scripts/audit_local_assets.py --pet 诺亚
   ```
2. **精灵 7 件套一键打包**（2× MSAA `useMsaaForExport=true,msaaGridForExport=4`，自动更新 `id-map.json`）：
   ```powershell
   python .agents/skills/aoqi-asset-pipeline/scripts/pack_units.py --ids 10,11,12
   ```
3. **官方场景行走野怪 12 帧表 + 官方脚底阴影一键导出**：
   ```powershell
   python .agents/skills/aoqi-world-scene/scripts/export_scenepets_official.py --ids 10,25,28,119,137
   ```
4. **场景悬浮招牌（`WorldHoverSign`）一键烘焙**：
   ```powershell
   python .agents/skills/aoqi-world-scene/scripts/bake_world_hover_sign.py --key itemshop --title 精灵球商店 --icon <png>
   ```
5. **大世界场景完整性巡检**（底图/碰撞/BGM/传送门/FX/招牌/野怪全检）：
   ```powershell
   python .agents/skills/aoqi-world-scene/scripts/audit_world_scenes.py
   ```

> 详细拉取规则、Flash vs H5 边界与抗接缝/抗抖动规范见 `.agents/skills/aoqi-asset-pipeline/SKILL.md`、`.agents/skills/aoqi-flash-ui-panel/SKILL.md` 与 `.agents/skills/aoqi-world-scene/SKILL.md`。

---

## 3. 图集帧事件协议与安全门

### `actions_atlas.json`（Schema v2）帧事件时钟
战斗表现层通过图集内嵌的帧事件将动画时间轴与 `Aoqi.Core` 预先算好的 `BattleEvent` 对齐，**绝不反向驱动战斗结算**：
- 每条 clip 携带 `fps`、`frameCount`、`superCutinFrame`、`sfxFrame`、`hitFrame`、`extraHitFrames`、`sourceSize`、`refHeight` 与逐帧 `rect` / `pivot`。
- 播放时推进 `(previousFrame, currentFrame]` 跨过的标记，同帧顺序：超杀特写 → 音效 → 伤害/治疗投影；缺失时自动回退为安全默认时序。

### 优雅降级与防误传安全门
1. **无素材可编译运行**：关键资产缺失时自动降级到占位或 `fallbackVisualUnitId`，不阻塞纯逻辑单测与开源仓库编译。
2. **提交前检查**：任何时候执行 `git status --short`，确保 `LocalAssets/`、`ExternalData/`、`Assets/StreamingAssets/External/` 与 `external_root.txt` 零跟踪、零入库。
