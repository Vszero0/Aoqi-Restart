---
name: aoqi-world-scene
description: >-
  End-to-end 1:1 Official Flash World Scene construction & polish workflow for Aoqi-Restart
  (terrain, collision obs mask, BGM, layered scene FX, portals, SceneNameBroadcast, region
  minimaps, unified WorldHoverSign interactive props & NPCs, and 1:1 official wild pet ecology).
  Use whenever adding, upgrading, or auditing any playable WorldScene map, indoor facility,
  scene NPC, interactive hover sign, portal network, or outdoor wild-pet habitat.
---

# Aoqi Official World Scene Construction & Polish Skill

Use this skill whenever building or upgrading a playable `WorldScene` map (Aoqi City interior/plaza or outdoor wild-pet zone) so every layer—terrain, FX, navigation, interactive props, NPC hover signs, and wild pets—follows one unified 1:1 Flash standard.

---

## 1. Six Modular Scene Layers (Enable Only What the Map Needs)

| Layer | Mandatory? | Runtime Owner | Config / Active Pack Artifacts |
|---|---|---|---|
| **1. Base Terrain, Obs Mask, Pathfinder & BGM** | Always | `WorldMapController`, `WorldPlayerController`, `WorldGridPathfinder`, `WorldBgmPlayer` | `world-maps.json`, `maps/<id>.png` (or `maps/fx/<id>/plate.png`), `maps/<id>_obs.png`, `audio/bgm/*.mp3` |
| **2. Dynamic Scene FX, Depth Sort & Foreground** | When scene has animation/occlusion | `WorldMapController`, `WorldDepthSort` (`StartSceneEffects`, `TryMountForeground`) | `maps/fx/<id>/plate.png`, `manifest.json`, `fx_*.png`, optional `foreground.png` |
| **3. Portals, Broadcast & Region Minimap** | Always | `WorldPortalLayer`, `SceneNameBroadcastController`, `OfficialRegionMinimapController` | `world-maps.json` (`portals`, `parentMapId`), `ui/scene_name_movies/<id>.json`, `area-minimaps.json` |
| **4. Interactive Props, NPCs & Hover Signs** | When map has facilities/NPCs | `WorldMapController` (`StartWorldNpcAtlas`), `WorldLoopHost`, `WorldHoverSignTrigger`, `WorldQuestNpcLayer` | `maps/<scene>_<npc>.{png,json}`, `maps/signs/sign_<key>_{label,icon}.png`, `world-quest-npcs.json` |
| **5. Outdoor Wild Pet Ecology** | Outdoor capture maps only | `WorldWildPetManager` | `wild-encounters.json`, `ui/wildpet/scenepets_manifest.json`, `ui/wildpet/scene_pets/scenepet_<id>.png`, `ui/wildpet/official_pet_shadow.png`, `units/<id>/` |
| **6. Automated Verification Gate** | Always | `audit_world_scenes.py` + `verify_unity_build.py` | Zero missing files, all spawns/portals/wild pets on `obs_alpha == 0`, 0 C# errors/failed tests |

---

## 2. Layer-by-Layer Official Standards & Iron Rules

### Layer 1: Base Terrain, Collision Mask & BGM
- **Authoritative Source**: Look up `scene/<name>` and `music/<bgm>` in `LocalAssets/raw/aoqi-flash/client/flash_main_config.xml` and versions in `flash_version_manifest.xml`. Never pull H5 backgrounds.
- **Stage Geometry**: Exact `1920×1120` (2× official `960×560` stage) at `PPU = 100` (`[-9.6..9.6] × [-5.6..5.6]`). Stage-pixel `(sx, sy)` (top-left origin) maps to Unity world `((sx - 960) / 100, (560 - sy) / 100)`.
- **Collision Mask (`<id>_obs.png`) & Smooth Pathfinding (`WorldGridPathfinder`)**: Walkable pixels MUST have `alpha < 0.35` (`0` preferred). Navigation runs on the official `120×70` (8px Flash cell) grid with `CanLine()` direct-line fast path + String-Pulling corner straightening. Verify `spawn`, every `portal` arrival coordinate, and every wild pet spawn point sits cleanly on `obs_alpha == 0` and stays above `MinFootY = -4.55` (clear of the bottom Flash ControlBar).
- **BGM Discipline**: Every map sets `bgmAsset` in `world-maps.json`. `WorldBgmPlayer` automatically stops world BGM when `BattleSandbox` loads and resumes from cache when returning to `WorldScene`—never add separate rogue `AudioSource` BGM players.

### Layer 2: Dynamic Scene FX, Official 4-Layer Depth Sort (`WorldDepthSort`) & Foreground Occlusion
- **Official 4-Layer Depth Banding (ZERO `SortingGroup` Mixing!)**: All world renderers MUST use pure `Renderer.sortingOrder` managed by `WorldDepthSort` (stride 80, **never** mix URP 2D `SortingGroup` with bare `SpriteRenderer`):
  - `Background (-300..-61)` → `GroundMarker (-50)` → `Overlap Dynamic Y-Sort (0..25679)` (unifies player paperdoll, flying ground-projection point, follow pet, Qiqi, wild pets, NPCs, and map dynamic/static `overlap` props) → `Foreground (28000)` → `TopFX (29000+)`.
- When a Flash scene SWF contains animated background/overlap props (doors, bells, water, lights, lanterns, shop machines), bake a clean static `maps/fx/<id>/plate.png` (without frame-1 FX ghosts) + trimmed 2× atlases (`fx_*.png`) + `manifest.json` (`25fps` or native stage fps, original Flash depth ordering, `blendMode=8` mapped to additive).
- Point `world-maps.json` `bgAsset` to `maps/fx/<id>/plate.png` and register `<id>` in `WorldMapController.HasSceneFx(...)` / `LoadMap` / `LoadMapSliced`.
- If foreground structures occlude walking characters, export a transparent 2× `maps/fx/<id>/foreground.png`; `WorldMapController.TryMountForeground` mounts it automatically above the player.

### Layer 3: Portals, SceneNameBroadcast & Region Minimap
- **Portals (`WorldPortalLayer`)**: Rendered at `siblingIndex = 0` inside `FlashStage_1920x1120` (under ControlBar and all panels) as sleek dark-blue translucent pills with an animated glowing `>>` chevron (`1.09×` golden hover). Clicking walks the player to the doorway (`MoveToAndArrive`) before smooth fade transition.
  - **Bidirectional Closure Rule**: Every portal from Map A → Map B MUST have a matching return portal from Map B → Map A (unless B is intentionally locked) with a walkable `targetSpawn`!
- **Scene Name Broadcast (`ui/scene_name_movies/<id>.json`)**: Export from `baseservice/sceneinit` + `mmo.scenenamemovie.M<name>`. Whenever a map has a broadcast manifest, `QiqiAssistantController` automatically suppresses its arrival greeting bubble to prevent HUD overlap.
- **Region Minimap (`Assets/_Project/Configs/area-minimaps.json`)**:
  - Set `parentMapId` in `world-maps.json` (`"aoqi_city"` for Aoqi City maps; `"area_forest"` etc. for outer regions).
  - Minimap overlay uses ONLY the official region art + medallions/pills + official `返回` button (+ ESC) over a dark scrim—never nest WorldMap chrome/frames inside the minimap, never close on non-interactive background clicks, and never duplicate WorldMap's `TouXiang` marker.

---

### Layer 4: Interactive Components, Scene NPCs & Unified Hover UI (`WorldHoverSign`)

All interactive buildings/machines and permanent scene NPCs MUST follow our established **unified `WorldHoverSign` + animated NPC atlas** standard (matching `叮叮`, `龙迪`, `乐乐`, `乐飞`, `林林奇`, `星神坛`, `天赋改造`, `精灵恢复`, `精灵图鉴`, `孵蛋器`, `五王挑战`, `精灵球商店`):

#### A. Unified Hover Sign Prefab & Behavior (`WorldHoverSignTrigger`)
- **Single Shared Visual**: Instantiate `Resources.Load<GameObject>("WorldHoverSign")` (official `ShopSignPlate.png` + right-hand hexagonal `ShopSignBadge.png`) via `WorldHoverSignTrigger.Configure(...)` (or `WorldLoopHost.Hotspot` / `MountSign`).
- **Input Ownership**: The hitbox `Button` owns pointer/click input; the floating sign child carries a `CanvasGroup` with `blocksRaycasts = false` so it never intercepts clicks or causes hover flicker.
- **Timing & Motion**:
  - On map entry (`OnEnable`), the sign automatically fades in for **3 seconds** with a gentle vertical bob (`5 * sin(t * 3.5f)`), then smoothly fades out.
  - On pointer hover (`IPointerEnterHandler`), it fades back in immediately; on exit it fades out.
  - When quest refreshes rebuild an NPC hitbox while still on the same map, call `ResumeIntro(mapEnteredAt)` so the 3s intro does not replay abruptly.
- **Precise Non-Overlapping Hitboxes**: For irregular/angled machines or props adjacent to an NPC (e.g., `StarAltarHint`, `TalentHit` next to LeFei), pass an `ICanvasRaycastFilter` predicate so walkways and neighboring NPC hitboxes remain cleanly clickable.
- **No Duplicate Static Buttons, Feet Nameplates, or Fake Prop Hotspots**:
  - Do NOT keep legacy static `Open*` / `Nameplate` UI buttons visible alongside `WorldHoverSign` (hide/disable legacy nodes).
  - **NEVER hijack unrelated decorative map elements** (empty pedestals, rocks, pillars, fountains) as challenge/activity entrances. Every challenge/activity map hotspot MUST bind to either (a) a genuine interactive MovieClip built into the official scene SWF (e.g. `mcNuoYaTraining`, `yanspace` `spFirst..spEvolution`), or (b) the activity SWF's own official `SceneObj`/`SceneIcon` mounted at its official coordinates; if the original Flash activity launched from a HUD/guide button rather than a map prop, keep it on its official HUD entry.
  - Permanent animated NPCs (`StartWorldNpcAtlas`) default to `showFeetNameplate = false` because their name + portrait is already presented cleanly by `WorldHoverSign`. (Only temporary static quest-portrait NPCs in `WorldQuestNpcLayer` with `RenderNameplate = true` render the official `ui_npc_name` sliced plate under their feet.)

#### B. Sign Art Baking Spec (`ExternalData/packs/base/maps/signs/`)
Every interactive prop or NPC uses two runtime sprites loaded by `WorldLoopHost.MountSign(area, key, signX, signY)`:
- **`sign_<key>_label.png`**:
  - Font: `Assets/_Project/ArtUI/Fonts/NotoSansSC-Bold.otf`, rendered at 4× supersampling and LANCZOS-downsampled to 2×.
  - Display width formula: `w1x = 104 + 30 * (len(title) - 2)` (output `2*w1x × 104`; e.g., 2 chars `208×104`, 4 chars `328×104`), font size `140` (@ 4×), fill `#FFFFFF`, stroke `#0A2A66` (`stroke_width = 12` @ 4×).
  - Runtime plate width is computed automatically as `plateWidth = labelSprite.rect.width / 2 + 114` (height `98`, plate height `63`, badge X `plateWidth - 88`).
- **`sign_<key>_icon.png`**:
  - Size `112×132` clipped cleanly to the official hexagon mask (`[(224,4),(444,134),(444,394),(224,524),(4,394),(4,134)]` @ 4× downsampled to `112×132`).
  - **NPC (`key = npc_<slug>`)**: Crop the official portrait `ExternalData/packs/base/quest/portraits/npc<id>_1_0.png` around the head/face and `ImageOps.fit` into the hexagon.
  - **Facility / Prop (`key = <feature>`)**: Extract the genuine official Flash icon or scene FX sprite and `ImageOps.contain(..., (98, 104))` centered inside the hexagon.
- **Placement Bounds & Quest-Marker Clearance**:
  - `0 <= signX <= 1900 - plateWidth` and `25 <= signY <= 907` (cleanly inside stage and above ControlBar).
  - For NPCs that can carry quest `?` / `!` markers (`WorldQuestNpcLayer`), position `signX` outside the marker column (`signX > markCenterX + markW/2` or clearly clear on the opposite side) so hover signs never collide with floating quest markers.
- Use [scripts/bake_world_hover_sign.py](./scripts/bake_world_hover_sign.py) to bake new signs in one command!

#### C. Animated Scene NPC Atlases (`StartWorldNpcAtlas`)
- Extract `mmo.npc.Npc<id>_1` from `LocalAssets/raw/aoqi-flash/ui_panels/npcview/npc<id>.swf` at 2× MSAA (`useMsaaForExport=true,msaaGridForExport=4`), deduplicate identical frames, preserve exact stage registration `(stageCenterX, stageCenterY)` and cell offsets `(ox, oy)`, and write `ExternalData/packs/base/maps/<scene>_<npc>.{png,json}`.
- Register in `WorldMapController` (`LoadMap`, `LoadMapSliced`, and `StartDiskPreloadTask`) and wire click/sign in `WorldLoopHost`.

---

### Layer 5: Outdoor Wild Pet Ecology (`WorldWildPetManager`)

#### A. Official Wild Pets vs Custom/Reused Wild Pets (Asset Contract)
| Mode | Visual Source | Required Files | Behavior |
|---|---|---|---|
| **Official Scene Pet (Preferred)** | `wpconfig.xml` + `https://aoqi.100bt.com/play/skin/a{id+20000:06d}.swf` (`PetClothesMap.getClothesId`) | `ui/wildpet/scene_pets/scenepet_<id>.png` + `scenepets_manifest.json` + `ui/wildpet/official_pet_shadow.png` | Official 12-frame 4-direction sheet: **Walk 4f (`0,4,6,8` front / `1,5,7,9` back @ `8fps`)**, **Stand/Idle 2f (`2,10` front / `3,11` back @ `3fps` + subtle breathing)**, true Flash `(ox, oy)` registration bounce, official flat shadow (`64×32`, `+4px` X offset) |
| **Custom / Fallback Pet** | `units/<id>/actions_atlas.{png,json}` | Standard 7-file battle unit pack | Falls back cleanly to battle `idle` clip + procedural walk hop + shadow |

- **Official Movement Constants (from `Movable.as` & `WildPetGenerator.as`)**:
  - `RoamSpeed = 0.88f` (`110 * 0.4 * 2 / 100`), `RoamRadius = 1.00f` (`50px @ 1x`), pause `~4.0s` (`STOP_TIME = 4000ms`), obsMask-checked roam destinations.
- **Official VFX & Hover UI**:
  - Spawn smoke (`wildpet_appear_normal.png` 12f) or rare sky beam (`wildpet_appear_rare.png` 12f), revealing the pet at frame 4 (`"pet"`).
  - Hover cursor: **NEVER** use `Cursor.SetCursor` (OS DPI breaks scale and freezes frame 0). Mirror `ScenePetBase.as`: `Cursor.visible = false` + top-most `1920×1120` ScreenSpaceOverlay UI `Image` (`58×55` = exact 2× of native `29×28` `FightIcon`) playing all **9 frames** (`18fps`) centered on pointer; always restore `Cursor.visible = true` on exit, UI hover, battle launch, focus loss, and disable.
  - Hover nameplate: High-contrast dark rounded pill with warm gold `#FFDF78` outline text (`<名称> Lv.<等级>`, rare prefixed with `★`), plus `1.07×` pet hover scale.
- **Zero-HP Guard**: Before chasing or launching battle, verify at least one deployed battle pet has `CurrentHp != 0`; if all are fainted (or none deployed), cancel chase and have `QiqiAssistantController.Say(...)` guide the player to `精灵医院` or `布阵`.
- **Full Capture & Evolution Onboarding**: Every wild pet spawned in `wild-encounters.json` MUST have its 7-file `units/<id>/` battle pack (and evolution line via `aoqi-asset-pipeline/scripts/pack_units.py`) and complete 6-config registration (see `aoqi-pet-battle-content/SKILL.md`).
- Use [scripts/export_scenepets_official.py](./scripts/export_scenepets_official.py) to fetch & export any new official scene walking pets with true Flash registration pivots!

---

## 3. Verification Gate (Run Before Every Delivery)

1. Run the live scene auditor:
   ```powershell
   python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-world-scene/scripts/audit_world_scenes.py"
   ```
   Confirm `0` missing files, `0` unwalkable spawn/wild-pet points, `0` broken sign pairs, and `0` missing wild-pet unit packs.
2. Visually inspect any new sign/NPC/wild-pet QA composite (via isolated `research` subagent in Antigravity to obey image context hygiene).
3. If any C# or config was touched, run `python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-unity-verify/scripts/verify_unity_build.py"` (cross-platform; Windows also supports `.ps1`) and confirm all 5 assemblies compile cleanly + `failed=0`.
4. Run `git status --short` and verify zero files under `LocalAssets/` or `ExternalData/` are tracked.
