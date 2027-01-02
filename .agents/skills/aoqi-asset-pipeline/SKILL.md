---
name: aoqi-asset-pipeline
description: >-
  External asset inventory, official CDN discovery (Flash-first vs H5), SWF/AQZ fetching,
  FFDec unpacking, and ExternalData/packs/base/ packing workflow for Aoqi-Restart.
  Use whenever checking what assets exist locally vs on official Flash/H5 servers, locating
  missing pet animations/VFX/scenes/NPCs/BGM/UI SWFs, downloading raw official resources,
  or packing new assets into ExternalData/packs/base/. Includes Flash battle timeline and HUD rebuilding.
---

# Aoqi External Asset Management & Official Fetch Pipeline

Use this skill whenever you need to answer **"Do we already have this asset locally? Does the official server have it? Should we pull Flash or H5? How do we fetch, unpack, and pack it into the game?"**

---

## 1. Three-Tier Asset Architecture (NEVER Mix Tiers)

```text
LocalAssets/raw/          ──▶  LocalAssets/work/         ──▶  ExternalData/packs/base/
[Raw Cold Store: raw_only]     [Unpack/Render: staged]        [Runtime Active Pack: active]
```

- **`LocalAssets/raw/`** (`raw_only`): Untouched downloaded `.swf`, `.mix`, `.aqz`, official `.json`, raw sprites/audio. **Unity runtime NEVER reads this directory.**
- **`LocalAssets/work/`** (`staged`): Intermediate FFDec XML/AS3/PNG exports, QA composites, and one-off build scripts. Freely regenerable.
- **`ExternalData/packs/base/`** (`active`): Clean runtime-ready pack read by `ExternalAssetProvider` and `PetAssetCache` (honors `external_root.txt` for git worktrees; supersedes the older `Assets/StreamingAssets/External/base/` path).
- **Local Inventory & Asset Hub**:
  - `LocalAssets/OFFICIAL_RESOURCE_MAP.md`: gitignored high-level map + list of what official CDNs do **not** provide.
  - `LocalAssets/asset_hub/`: local offline visual Asset Hub (`index.html`, `battle_feedback.html`, `challenge_hub.html`, `paperdoll_hub.html`, `panel.html` Syncthing Sync Manager), generated via `scripts/build_asset_hub.py` & `scripts/build_challenge_hub.py`.
- **Cross-Machine Sync (Win ↔ macOS)**: See [references/syncthing-setup.md](./references/syncthing-setup.md) (GitHub for code/configs; Syncthing for `ExternalData/` + `.stignore`-filtered `LocalAssets/`, manageable from `scripts/sync_panel/`).
- **Unit ID Mapping**: `LocalAssets/id-map.json` maps project `unitId` (e.g., `1001` 诺亚) ↔ official `officialPetId` (e.g., `496`).

---

## 2. Step 1 — Always Run Live 4-Layer Audit First (Zero Guessing)

Before downloading anything or writing probe scripts, run [audit_local_assets.py](./scripts/audit_local_assets.py) (stdlib-only, <0.5s, worktree-aware):

```powershell
# 1. Full overview + active pack counts + project roster coverage check
python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-asset-pipeline/scripts/audit_local_assets.py"

# 2. Audit a specific pet by Chinese name, project unitId, or officialPetId
python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-asset-pipeline/scripts/audit_local_assets.py" --pet 诺亚
python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-asset-pipeline/scripts/audit_local_assets.py" --pet 496

# 3. Search across all 4 layers (Active Pack -> Local Raw -> Flash 24k Manifest -> H5 6k Manifest)
python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-asset-pipeline/scripts/audit_local_assets.py" --query "stargod" --source all --limit 30
python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-asset-pipeline/scripts/audit_local_assets.py" --query "npcview" --source flash
```

### 4-Layer Decision Tree
1. **Present in `[1] Active Pack`** → Ready to use directly in Unity; no fetch needed.
2. **Present in `[2] Local Raw`** → Skip download; proceed directly to Step 4 (Unpack & Pack).
3. **Present in `[3] Flash Manifest` or `[4] H5 Manifest`** → Proceed to Step 3 (Fetch), strictly following the Flash-first rule below.
4. **Absent from BOTH manifests** (e.g., 2012–2013 original quest dialogue scripts, server drop/capture rates, deleted 2012 UI skins) → Stop searching CDN; source from historical guides/videos or author clean project JSON configs.

---

## 3. Step 2 — Flash vs H5 Source Selection Gate

- **Flash (`LocalAssets/raw/aoqi-flash/`) is AUTHORITATIVE** for:
  - All UI panels, controls, tooltips, icons (`ui_core/`, `ui_panels/`)
  - World scenes, collision masks, world map areas (`scenes/`, `map_areas/`)
  - Pet battle vector animations (`action/action<petId>.swf`), normal/super VFX & super nameplates (`effect_normal/`, `effect_super/`), buffs (`buffers/`, `common/`), and BGM (`music/`)
  - Classic client logic (`client/flash_main_config.xml`, `ui_core/config_config.swf`, decompiled AS3)
- **H5 (`LocalAssets/raw/aoqi-h5/`) is ONLY for**:
  - Structured UTF-8 JSON tables (`petdictionarydata.json`, `config/*.json`, `ConfigureFormationDefines.json`) — always cross-check era rules against Flash!
  - Optional static pet portraits/avatars (`pets/{id}/{fang,static,large}_{id}.png`) and Spine (`tools/aoqi-aola-spine`).
  - **NEVER** pull H5 `.fui` / `*_atlas0.png` / `.mix` to build Flash-style UI panels.

---

## 4. Step 3 — Official CDN Fetch Recipes (Windows-Safe)

Always disable Windows system proxy in Python (`session.trust_env = False; session.proxies = {}`) and pass the matching `Referer` header. On macOS, if Python `urllib.request` hits SSL EOF against `aoqi.100bt.com`, use `curl --noproxy '*' -fsSL --retry 3 -H "Referer: https://aoqi.100bt.com/play/play.html"`.

### A. Flash SWF Download (`https://aoqi.100bt.com/play/`)
- **Manifest-versioned resource** (`<f n="<name>" v="<ver>"/>` in `flash_version_manifest.xml`):
  - URL: `https://aoqi.100bt.com/play/<name>~<ver>.swf`
  - Header: `Referer: https://aoqi.100bt.com/play/play.html`
  - Cache into `LocalAssets/raw/aoqi-flash/{ui_panels,ui_core,scenes,map_areas,music,common,buffers}/`.
- **Unversioned direct-link core & pet SWFs** (not always listed in `flash_version_manifest.xml`):
  - Battle action: `battleaction/action{petId}.swf` → `LocalAssets/raw/aoqi-flash/action/`
  - Normal / Super VFX + Nameplate: `battleeffect/effect{100000 + petId}.swf` & `effect{200000 + petId}.swf` → `effect_normal/` & `effect_super/`
  - Bag/warehouse large icon: `peticon/peticon{petId}.swf` → `LocalAssets/raw/aoqi-flash/peticon/`
  - **Scene-walking wild/follow pet (12-frame 4-dir)**: `skin/a{petId + 20000:06d}.swf` (`PetClothesMap.getClothesId`) → `LocalAssets/raw/aoqi-flash/scene_pets/`
  - **Core client shared SWFs**: `play.swf`, `play_res.swf` (`mmo.play_res.Shadow`), `pet/wildpetservice_res.swf` (`FightIcon`, `McWildPet`, `McRarePet`) → `LocalAssets/raw/aoqi-flash/ui_core/`

### B. H5 Static Configs & Pet PNGs (`https://aoqi.100bt.com/h5/`)
- URL: `https://aoqi.100bt.com/h5/<key>` (Header: `Referer: https://aoqi.100bt.com/h5/`).
- **`.aqz` Decompression**: `.aqz` files are standard ZIP archives (`raw[:2] == b"PK"`); extract the first entry via Python `zipfile.ZipFile(io.BytesIO(raw))` into UTF-8 JSON under `LocalAssets/raw/aoqi-h5/config/`.
- **Reusable Local Client**: `LocalAssets/tools/aoqi-aola-spine/aochi_api.py` (`AochiAPI`) already implements pet dict lookup, resource probing, and downloads.

---

## 5. Step 4 — Unpack & Pack into `ExternalData/packs/base/`

### Verified Local Toolchain Quick Reference (Do NOT Re-Probe)
- **Unity**: `2022.3.62f2` at `D:\Program Files\2022.3.62f2\Editor\Data` (`com.unity.modules.video`, `audio`, `imageconversion`, `unitywebrequestaudio`, `newtonsoft-json 3.2.1`, `textmeshpro 3.0.7`, `test-framework 1.1.33` are all enabled in `Packages/manifest.json`).
- **Python**: `3.12.6` (`C:\Python312\python.exe`) with **`Pillow` (`PIL`)**, **`numpy`**, **`requests`** + stdlib (`xml.etree.ElementTree`, `zipfile`, `zlib`, `json`). **NOT installed**: `imageio`, `imageio_ffmpeg`, `cv2`, `av`, `lxml`.
- **CLI Tools**: `java`, `git`, `codex` are on PATH. **NOT installed on PATH**: `ffmpeg`, `ffprobe`, `magick` (do not waste turns searching for them; use `Pillow` + `numpy` or `ffdec.jar`).
- **JPEXS FFDec CLI**: `LocalAssets/tools/ffdec/ffdec.jar`
  - Export XML tree: `java -jar LocalAssets/tools/ffdec/ffdec.jar -swf2xml <in.swf> <out.xml>`
  - Decompile AS3 scripts: `java -jar LocalAssets/tools/ffdec/ffdec.jar -export script <out_dir> <in.swf>`
  - Export 2× vector sprites: `java -jar LocalAssets/tools/ffdec/ffdec.jar -zoom 2 -export sprite <out_dir> <in.swf>`

### 战斗素材复打包

- 试炼 70496 与序章 9901–9906 用 [pack_battle_special.py](scripts/pack_battle_special.py) 暂存。按包内 Effect 类查技能和 `sf`，同步图集、视觉配置和动作前后景。不能剪掉透明帧或把并行图层当播片。
- 普攻复打后跑 `measure_super_geometry.py --normal --ids <id>`，复核后加 `--write`。近身取首帧形状边界，特效取全片裁切范围。保留 Action 根层平移。Unity 导入四条边时均须换算成世界单位，左右阵营都要用原表复算。
- 超杀复打后按项目 ID 跑 `measure_super_geometry.py --ids <id>`，复核后加 `--write`。FFDec 取 `getRectWithFilters()`，分别还原动作首姿脚点和特效整段中心相对 SWF 原点的偏移。先核对内部导出类，挑战包名可能与技能编号不同。

- 分清项目 ID 与 Flash ID。新精灵按[资产管线](../../../docs/pipeline/asset-pipeline.md)先做基础包再恢复时间轴。已有基础包时直接按项目 ID 暂存时间轴。`pack_battle_timeline.py` 更新两套 Timeline、Hits 和 motionHeights，不补 shock 或播片。发布前核对多行配置、`unitId` 首字段及两种攻击的开关。不要用抽帧的基础包覆盖最终版本。
- 只合并重复像素，保留每个 ShowFrame、注册点和空帧。FFDec 导出的空图须查原深度上的放置与移除。动作 effect 越界参照星格 100076 的倒数第二帧回退。天闪缺独立技名字时查 `EffectFullScreen200911` 内 #101 第 41 帧。
- 判定字、格挡盾和火焰取原始位图。数字和状态矢量按 2× 采样，按逻辑尺寸显示。红边 #500 → #499 → #498 使用未裁切的 968×568 位图。保留旧高清备份，战斗内只读官方素材。
- 战斗 HUD 重打后用 [pack_battle_controls.py](scripts/pack_battle_controls.py) `--check` 查倍速和暂停区，去掉该参数更新旧包。×4 取 `ui_res` 的 #90、#83 和 #370 第 5 帧，勿用系统字体或旧脚本重画圆框。
- 在完整基础包上先运行 `python3 .agents/skills/aoqi-asset-pipeline/scripts/pack_battle_callouts.py --check`。差异符合本次目标时再去掉 `--check` 复打，随后复查。比较图块像素、pivot 和透明边距，排版变化会改变 rect。同步 PNG 和 JSON，刷新资产总控台。macOS 间接启动 Java 时仅在该命令前加 `JAVA_TOOL_OPTIONS="${JAVA_TOOL_OPTIONS:+$JAVA_TOOL_OPTIONS }-Dapple.awt.UIElement=true"`。
- [演出验收基线](../../../docs/battle/visual-spec.md)记录原包证据、叠加和实战对照。战斗音效由项目作者额外加入，属于重制版体验增强，保留现有文件及映射。不能按原版缺失清理，也不随图集重建补音。

### Target Active Pack Layout (`ExternalData/packs/base/`)
- **Pet Unit (`units/{unitId}/`)** — Run the bundled parameterized 2× MSAA packer [scripts/pack_units.py](./scripts/pack_units.py) (e.g., `python .agents/skills/aoqi-asset-pipeline/scripts/pack_units.py --ids 10,11,12` or `1001:496`; automatically updates `LocalAssets/id-map.json` without touching other units), then finalize roster battle clips with `python .agents/skills/aoqi-asset-pipeline/scripts/pack_battle_timeline.py --ids 10,11,12 --publish` (project IDs only). It restores 25 fps, sprite reuse, frame events and motion heights. Omit `--publish` for staging only. Use `--staged --publish` to validate and install the staged files. Check the 7 base files plus the 2 bag idle files for roster pets.
  - `actions_atlas.png` + `actions_atlas.json`
  - FFDec can return blank images on held bitmap frames. Check the original display list before reusing pixels. Keep genuine transparent intervals and all ShowFrame positions. Flash PlayEffectCommand uses the penultimate frame for an out-of-range effect label.
  - `vfx_atlas.png` + `vfx_atlas.json`
  - `portrait.png`, `avatar.png`, `super_name.png`
  - Roster pets also need `pet_large.png` + `pet_large.json` from Flash `peticon<officialPetId>_L` (2× MSAA, 25 fps). For existing bundles, run `pack_units.py --large-only --ids 598,599` with local SWFs. Missing LARGE can double the size of low-resolution battle frames in the bag.
  - Orientation rule: face **right** (Side B flips horizontally at runtime); bottom-center foot pivot `(0.5, 0)`.
- **Cultivation V1 / Callouts / Asset Hub Scripts**: `scripts/pack_cultivation_v1.py`, `scripts/pack_genius_reform.py`, `scripts/pack_proficient_ui.py`, `scripts/pack_battle_callouts.py`, `scripts/build_challenge_hub.py`, `scripts/build_asset_hub.py` (`--skip-thumbs` for fast refresh), and `scripts/sync_panel/` (Syncthing dual-machine sync panel & cross-platform launchers).
- **World Maps, FX, Hover Signs & Wild Pets**: See `aoqi-world-scene` skill (`maps/<id>.png`, `maps/<id>_obs.png`, `maps/fx/<id>/`, `maps/signs/sign_<key>_{label,icon}.png`, `ui/wildpet/`, `ui/minimaps/`, `ui/scene_name_movies/`).
- **Audio (`audio/{bgm,sfx}/`)**: MP3/WAV referenced by `world-maps.json` / `BattleAudio`.
- **Cutscene Movies (`quest/movies/*.mp4`) — Anti-Jitter & Anti-Stutter Iron Rules**:
  - **NEVER** rely on `alpha=1/255` 2-frame calibration dots for large-canvas SWF movies or posters: FFDec quantization can drop `alpha=1` pixels (`cbb=None`), falling back to `(0, 0)` and causing severe frame jitter. Use FFDec `-export frame` locked directly to the `960×560` stage at 2× (`1920×1120`) for 0.00px stability.
  - **NEVER** play long cutscenes by synchronously loading huge sparse PNGs on the main thread (`File.ReadAllBytes` + `Texture2D.LoadImage`). Encode full-frame sequences to **H.264 `.mp4`** and play via Unity native hardware-decoded `VideoPlayer` (clear to black between clips to prevent ghost frames, release `RenderTexture` in `OnDestroy`, keep PNG fallback if `.mp4` is absent). On macOS, FFDec 4×4 software MSAA on 1,500+ movie frames takes ~45 min; use `-config useMsaaForExport=false -zoom 1.5 -export frame` in a 4-worker pool + native Swift `AVAssetWriter` (`LocalAssets/work/encode_mp4`) to export crisp `1920×1120` 25fps H.264 `.mp4` in ~2 min.
- **UI Panels**: For 1:1 Flash UI panels living in `Assets/_Project/ArtUI/Panels/`, switch to the `aoqi-flash-ui-panel` skill (which already enforces FFDec MSAA `useMsaaForExport=true,msaaGridForExport=4` and `DefineScalingGridTag` baking/stripping to eliminate vertical/grid seams).

---

## 6. Step 5 — Post-Pack Verification & Git Safety Gate

1. Re-run `audit_local_assets.py` (or `--pet <id>`) and confirm:
   - Check `missing: NONE` for the target, `0` missing visuals and full `Flash LARGE bag idle` coverage for roster pets.
2. Run `git status --short` and verify **zero** files under `LocalAssets/`, `ExternalData/`, `Assets/StreamingAssets/External/`, or `*.swf` / `*.mix` / `*.zip` are tracked or staged.
3. If a major new asset category (e.g., new map batch or pet ID range) is fetched, refresh `LocalAssets/OFFICIAL_RESOURCE_MAP.md` (gitignored) so offline notes stay aligned.
