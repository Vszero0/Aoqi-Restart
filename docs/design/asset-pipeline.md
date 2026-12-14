# 本地美术与音频表现包协议 v1（奥奇本地素材复用方案）

本仓库严格遵循 **“源码与纯文本配置上 GitHub，官方美术与音频素材全留本地”** 的隔离原则：
- `.gitignore` 已彻底排除 `LocalAssets/*`、`Assets/StreamingAssets/External/*` 及 `*.swf / *.mix / *.zip`。
- 运行时游戏从 `Assets/StreamingAssets/External/` 动态加载本地素材包；**即使该目录为空，游戏也会优雅降级到 `ArtPlaceholder`，保证公共仓库拉下来直接可编译、可跑测试与沙盒**。

---

## 1. 本地目录结构

```text
LocalAssets/                              # [Git 忽略] 本地素材抓取与整理工作区
  raw/
    aoqi-spine/                           # sxc4real/aoqi-aola-spine 导出的静态立绘与 Spine 原始目录
    aoqi-swf/                             # 早期 Flash 页游抓取的 .swf 与 FFDec 导出原始帧/音频
    aoqi-h5/                              # H5 抓包得到的 .mix / 序列帧原始文件
  work/                                   # 批处理脚本缩放、统一画布、转 WAV 中间产物
  id-map.json                             # 本地映射表：内部 unitId (1001..9002) -> 百田官方 petId

Assets/StreamingAssets/External/          # [Git 忽略] Unity 运行时直接读取的标准表现包
  base/
    manifest.json                         # 资源清单与 SHA-256 校验（防止坏包）
    units/1001/avatar.png                 # 头像（正方形 RGBA PNG）
    units/1001/portrait/still.png         # 高清静态立绘
    units/1001/portrait/spine/            # Spine 动态立绘（model.json + model.atlas + page_00.png）
    units/1001/battle/spine/              # 战斗 Spine（共用骨架，动画轨名：idle/normal/super/hurt/death）
    units/1001/battle/normal/frames/0000.png
    units/1001/battle/normal/events.json  # 战斗动作帧事件（hitFrame / sfxFrame / superCutinFrame）
    ui/battle/hp_fill.png
    sfx/units/1001/normal.wav             # PCM16 WAV, 44100 Hz
    sfx/units/1001/super.wav
    sfx/ui/confirm.wav
  mods/<pack>/                            # 未来自定义魔改/衍生皮肤包（同 base 结构，优先级高于 base）
```

### 命名与视觉规范
- 单位目录名对应 `mvp-roster.json` 中的 `id`（无前导零，如 `1001` = 诺亚、`1004` = 神盾阿瑞斯）。
- 战斗动作键固定为 `idle / normal / super / hurt / death`；图集页从 `page_00.png` 起连续编号，并与 `.atlas` 文件内引用逐字一致。
- 精灵立绘与战斗动作**统一朝右**（我方 A 侧默认朝右，敌方 B 侧运行时仅水平翻转角色层，UI/血条/飘字不翻转）；同动作所有序列帧画布尺寸一致，脚底锚点 `(0.5, 0)`。

---

## 2. 奥奇官方素材本地接入工作流

### 路径 A：静态立绘 / 头像 / Spine 动态立绘（推荐首选）
1. 使用社区开源工具 `sxc4real/aoqi-aola-spine` 按名称或 ID 区间拉取五王时代 15 只精灵的静态立绘 PNG、图标与 Spine（`json + atlas + png`）至 `LocalAssets/raw/aoqi-spine/`。
2. 如百田 H5 抓包拿到的是 `.mix` 封装包，改后缀 `.zip` 解压后核对 `.atlas` 中的贴图文件名，补齐 `.png` 后缀并保持与 `.atlas` 一致。
3. 在 `LocalAssets/id-map.json` 填好 `1001 -> <百田诺亚ID>` 等映射关系，用本地整理脚本按标准结构复制/重命名到 `Assets/StreamingAssets/External/base/units/<unitId>/`。

### 路径 B：早期纯 Flash（`.swf`）战斗动画与音效（初代老形态补齐）
1. 对只有早期 Flash 战斗动画的老形态精灵，用 **JPEXS Free Flash Decompiler (FFDec)** 打开本地 `.swf`：
   - 导出 `normal / super / idle / hurt` 各动作的透明底 PNG 序列帧到 `LocalAssets/work/<unitId>/<action>/`。
   - 导出战斗技能音效与背景音乐，统一转码为 PCM16 WAV（44100 Hz）。
2. 用 ImageMagick / FFmpeg 统一画布与脚底锚点（不逐帧裁边），按 `0000.png` 起连续编号并填写对应 `events.json`：

```powershell
# 统一透明画布为 512x512、底部居中对齐（脚底锚点 0.5,0）
magick .\source.png -background none -gravity South -extent 512x512 PNG32:0000.png
# 统一音效为 44100Hz PCM16 WAV
ffmpeg -n -i .\source.wav -ar 44100 -ac 1 -c:a pcm_s16le normal.wav
```

---

## 3. 清单校验与帧事件时钟

### `manifest.json`（可选严格模式）
- 每包根目录下放 `manifest.json`：
  `{"schema":1,"pack":"base","files":[{"path":"units/1001/avatar.png","bytes":1234,"sha256":"..."}]}`
- 路径一律用 `/`，拒绝绝对路径、`..`、反斜线与越界引用；单文件 ≤ 32 MiB，图片单边 ≤ 4096。
- 开发期可由 `Aoqi.Editor` 一键扫描 `External/base` 自动生成或刷新 `manifest.json`。

### `events.json` 帧事件协议
战斗表现层通过帧事件把“动画时间轴”和 `Aoqi.Core` 预先算好的 `BattleEvent` 对齐，**绝不反向驱动战斗结算**：

```json
{"fps":24,"frameCount":24,"superCutinFrame":2,"sfxFrame":6,"hitFrame":10,"extraHitFrames":[16]}
```

- `fps ∈ [1, 60]`，`frameCount ∈ [1, 600]`，事件帧为整数或 `null` 且在 `[0, frameCount)` 内；`extraHitFrames` 须严格递增并晚于 `hitFrame`（用于双段伤害如热血梦梦/碎空终结者）。
- 播放时推进 `(previousFrame, currentFrame]` 跨过的标记，同帧顺序：超杀特写 → 音效 → 伤害/治疗投影。
- 若 `events.json` 缺失或非法，自动回退为 0.4 秒合成时间轴（0.2 秒投影结果）。

---

## 4. 优雅降级与防误传安全门

1. **资源回退链**：按 Mod 优先级（用户 Mod 列表末项 → `base`），单包内依次尝试 **完整 Spine → 完整 PNG 序列帧 → 静态立绘 `still.png` → `ArtPlaceholder`**。
2. **无素材可运行**：全部缺失时由 `ArtPlaceholder` 动态生成带队色、格号与精灵名/ID 的占位块 + 血条/气势条，配合短距离位移与受击闪白完整播完战斗。
3. **提交前检查**：任何时候执行 `git status --short -uall`，确保 `LocalAssets/` 与 `Assets/StreamingAssets/External/` 下除各自 `README.md` 外无任何文件被跟踪；公开构建时通过 Editor 预检确保未把本地包打进公开分发包。
