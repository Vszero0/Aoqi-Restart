---
name: aoqi-flash-ui-panel
description: >-
  End-to-end 1:1 Official Flash SWF-to-Unity uGUI panel reconstruction workflow for Aoqi-Restart.
  Use when building, rebuilding, or polishing any official Flash UI panel (Tactics, Pet Warehouse,
  Pet Bag, StarGod, Talent, Challenge panels, etc.) from official Baitian SWF + AS3 sources using
  0px Stage-Space Calibration Export, visual QA, 3-layer Hierarchy subtraction, and non-invasive
  Roslyn + MonoRunner verification. Also defines the Codex CLI exec delegation contract.
---

# Aoqi Official Flash UI Panel Reconstruction Skill (1:1 Stage-Space Pipeline)

This skill encodes the battle-tested workflow for reconstructing 《奥奇传说》 Flash UI panels in Unity (`1920x1120` = 2× official `960x560` Flash stage) with **0.00px registration accuracy**, **zero hand-drawn UI chrome**, and **safe Hierarchy subtraction**.

---

## Iron Rules (NEVER Violate)

1. **Zero Hand-Drawn Chrome / Zero Screenshot Cropping / Zero Unrelated Frame Recycling**:
   - Every frame, tab, button, slot, dropdown, badge, icon, tooltip, and bitmap digit MUST come from its own official Flash `.swf` (never hand-paint makeshift shapes, never crop user screenshots, never reuse unrelated sprites like `login_avatar_name.png` or recycle a dark border box from another sub-module to fake skill cards).
   - **Follow External Helper Calls (`IInteractHelper`, `TipsManager`, etc.)**: Whenever decompiled AS3 populates an empty container via an external service (e.g., `_interactHelper.addNewSkillIcon(skillIconContainer, ...)`, `TipsManager`), you MUST trace the exact resource SWF in `LocalAssets/raw/aoqi-flash/client/flash_version_manifest.xml` (such as `interact/newskillicon_res`, `interact/skillicon_res`, `library_res/common_res_tips`), download/inspect it, and export its **genuine official sprites & hover tooltip art**!
   - **Always Eliminate FFDec Vector Conflation & `DefineScalingGridTag` Seams**:
     - JPEXS FFDec defaults to `useMsaaForExport=false` (which creates 1px anti-aliased vertical/horizontal "conflation seams" wherever adjacent Flash vector polygons share an edge, e.g., glossy skill card highlights) AND composites `DefineScalingGridTag` (Scale-9) sprites in 9 overlapping tiles (leaving 3×3 grid lines on translucent tooltips and bevel borders even at 1:1 scale or with MSAA enabled).
     - [swf_stage_compiler.py](./scripts/swf_stage_compiler.py) now passes `-config useMsaaForExport=true,msaaGridForExport=4` by default. For ANY exported sprite that uses or contains a `DefineScalingGridTag`:
       - If exported unscaled (`1:1`) for Unity `Image.Type.Sliced` (like `Tips_res0` `Sprite 6`), call `strip_scaling_grids(root, {cid})`.
       - If placed with non-unit `(scaleX, scaleY)` inside a parent sprite (like `skillicon_res` `Sprite 6` inside `Sprite 44/88`), call `bake_scaling_grid_for_placement(root, parent_cid, child_cid)` to analytically bake exact Flash Scale-9 corner radii & stroke widths into a single seamless vector shape before export.
   - **Coordinator Pre-Flight Icon & External Asset Staging (MANDATORY before `codex exec`)**:
     - Because `codex exec` runs inside an offline sandbox with no network access, the Coordinator (on host) MUST download, export (with MSAA), and stage **100% of external official icon/panel assets** onto disk (`Assets/_Project/ArtUI/Icons/Items/`, `Assets/_Project/ArtUI/Icons/StarGods/`, `LocalAssets/raw/aoqi-flash/...`, etc.) AND visually inspect their contact sheet **BEFORE** invoking `codex exec`. Never ask offline Codex to fetch CDN assets or fall back to text/placeholder boxes when official icons exist on Baitian CDN!
   - Official shared icons live in:
     - Elements (11 classic): `Assets/_Project/ArtUI/Icons/Elements/elem_*.png` (`水=03, 火=04, 草=02, 光=11, 暗=08, 武=14, 机械=13, 风=05, 电=06, 土=07, 龙=09`)
     - Classic Roles (6): `Assets/_Project/ArtUI/Icons/Roles/role_*.png` (`肉盾=06, 利爪=01, 平衡=05, 治疗=04, 魔法=02, 射击=03`)
     - Cultivation Items (13): `Assets/_Project/ArtUI/Icons/Items/item_<id>.png`
     - Classic StarGods & StarEssences (53): `Assets/_Project/ArtUI/Icons/StarGods/sg_<id>.png`
2. **Always Preserve Parent Container Transforms**:
   - Never export a child symbol directly at `(1.0, 1.0)` if its parent Sprite places it with non-unit `scaleX`/`scaleY` (e.g., `1.65x`, `0.60x`, `0.894x`, `-1.0x`).
   - Always isolate the child **inside its parent container** using `clone_sprite(..., keep_only_names={...})` in [swf_stage_compiler.py](./scripts/swf_stage_compiler.py), and verify whether empty-looking containers (like `smc` in V1 Warehouse) actually hold panel background shapes.
3. **Verify Bitmap Digit Frame Mapping & Proportional Kerning**:
   - Before exporting any bitmap digit sprite (`0..9`), ALWAYS generate a labeled contact sheet and verify whether `F1` is `0` or `1` (Baitian mixes both conventions: Tactics `919` / Warehouse `104` use `F1..F9=1..9, F10=0`, whereas Warehouse `144` uses `F1..F10=0..9`).
   - For narrow digits like `1`, NEVER render them centered inside an oversized fixed-width box if it causes visible gaps (`51 80`). Use proportional advance (based on each sprite's actual `rect.width * scale + spacing`) OR tight native Flash positioning.
4. **Semantic, Official Data & Hover Tooltip Fidelity (All Tabs & States)**:
   - Every dynamic field MUST match its static Flash label semantically AND pull real official data — NEVER hardcode `"未知"` or stuff HP/skill text into a `成长故事` field!
   - **Official Dictionaries Available Locally**: Before writing ANY fallback metadata, ALWAYS check `LocalAssets/raw/aoqi-h5/`:
     - `petdictionarydata.json` (9,865 pets: `[id, name, height, weight, favour, birthPlace, desc, ...]`)
     - `petdata.json`, `skill_config.json`, `skill_desc_config.json`, `stargodconfig.json`
     - Extracted runtime project table: `Assets/_Project/Configs/pet-dictionary-bio.json`
   - **Hover Tooltips**: Whenever Flash attaches hover tips (`TipsManager`, `addNewSkillIcon(..., addSkillTips=true)`), implement real Unity `IPointerEnterHandler` / `IPointerExitHandler` hover tooltips using official `Tips_res0` / `common_res_tips` sprites!
   - Inspect EVERY tab and EVERY state (populated, empty, selected, elite, released/restore, hover tooltip, filter popup) — not just the first tab.
   - Ensure text contrast on every background (dark brown `#3C240E` on cream/parchment; bold white with dark outline `>= 0.34f` over bright pet avatars).
   - Never use Python format specifiers (`{id:02d}`) in C# interpolated strings — use `{id:D2}`!
5. **Hierarchy Organized for User Subtraction (`01 / 02 / 03`)**:
   - Every panel root MUST contain three top-level groups:
     - `01_Frame_Static` — Backdrop dimmer + static panel backgrounds/cards
     - `02_Core_Classic` — Core playable初代五王 features & controls
     - `03_Modern_Optional` — Later-era optional buttons/tabs/dropdowns that the user can delete in Unity Hierarchy with **zero visual holes and zero NullReferenceExceptions** at runtime!
   - Always provide a single-panel non-destructive Unity Editor menu item: `Aoqi/World Flow/Update <PanelName> (...)` that rebuilds ONLY that panel and rebinds `MainHudController` without disturbing other panels.
6. **Unity Lifecycle Safety**:
   - Never deactivate `panelRoot` inside `Start()` (causes first-click open failure!). Bind listeners idempotently via `EnsureBound()` called from both `Awake()` and `Open()`.
   - Never attach cross-panel event subscriptions inside `Start()` of an initially-inactive GameObject; subscribe on active `MainHudController`.
7. **Non-Invasive Verification & Git Hygiene**:
   - Never kill Unity Editor or run `Unity.exe -batchmode` while `Temp/UnityLockfile` exists.
   - Always run [verify_unity_build.ps1](./scripts/verify_unity_build.ps1) (compiles all 5 assemblies via Unity's bundled Roslyn into gitignored `LocalAssets/work/verify_build/` + runs all NUnit tests via MonoRunner).
   - Never commit `LocalAssets/*`, `ExternalData/*`, or `*.swf`.

---

## Standard 6-Phase Pipeline

### Phase 1: SWF Discovery & AS3 Anchor Decompilation
1. Look up exact SWF paths & versions in `LocalAssets/raw/aoqi-flash/client/flash_version_manifest.xml`.
   - CDN URL format: `https://aoqi.100bt.com/play/<name>~<version>.swf`
   - Cache downloaded SWFs into `LocalAssets/raw/aoqi-flash/ui_panels/`.
2. Convert resource SWF to XML (`ffdec.jar -swf2xml`) into `LocalAssets/work/phase2_xml/` and decompile logic SWF (`ffdec.jar -export script`) into `LocalAssets/work/phase2_as3/<module>/`.
3. Use `dump_sprite_tree()` from [swf_stage_compiler.py](./scripts/swf_stage_compiler.py) and read the decompiled `.as` files to extract:
   - Exact `(x, y)` and `(scaleX, scaleY)` of every module, button, tab, slot, badge, and `DefineEditTextTag`.
   - Frame numbers for ON/OFF, normal/selected, release/restore, and digit sprites.

### Phase 2: 2-Frame Stage-Space 0px Compilation
1. Write a clean panel compiler `LocalAssets/work/compile_<panel>_1to1.py` importing [swf_stage_compiler.py](./scripts/swf_stage_compiler.py).
2. Export cropped 2× PNGs into `Assets/_Project/ArtUI/Panels/<PanelDir>/` and write exact pixel layout JSON to `Assets/_Project/Configs/<panel>-layout.json`.
3. In the same script, render a **comprehensive QA composite PNG** (`LocalAssets/work/<panel>_qa.png`) covering:
   - Side-by-side comparison vs `LocalAssets/screenshot/<panel>.png` (if available), AND/OR
   - Multi-tab / multi-state preview (every info tab, empty state, filter popup, selected item, bright & dark pet avatars).

### Phase 3: Mandatory Visual QA Audit (Before Writing Unity Code)
- Visually inspect `*_qa.png` (in Antigravity: via isolated `research` subagent to obey `image-context-hygiene.md`; in Codex CLI: attach via `-i` or read image directly).
- Verify ALL 10 checklist items:
  1. Outer frame, close button, backdrop seams, zero clipping or fringe artifacts.
  2. Every tab ON/OFF alignment and seamless join into content card.
  3. Zero missing static card backgrounds (e.g., `smc` containers).
  4. Zero placeholder character portraits or stray sample text left inside exported PNGs.
  5. Bitmap digits verified (`0..9` order, scale, proportional kerning, zero overlap with adjacent buttons/labels).
  6. Every text label matches its displayed data semantically (`经验` vs `HP`, `天赋`, `编号`, etc.).
  7. Pet portrait sizing & clearance above bottom action buttons (no feet overlapping buttons).
  8. Element & role icons properly framed (e.g., inside `attr_ring` or silver tag holder).
  9. Slot level text (`lvX`) readable over bright white/gold portraits (e.g. 诺亚) and clear of selection ring/borders.
  10. Interactive UX naturalness (e.g., real popup/dropdown filter selector rather than blind cycling where appropriate; click-select → click-place in tactics).
- Fix ALL findings and re-render `*_qa.png` until >= 98% fidelity before touching C#.

### Phase 4: Runtime Controller & Editor Builder Implementation
1. Update the panel's runtime `*PanelController.cs` under `Assets/_Project/Scripts/Runtime/UI/`:
   - Null-safe for every `03_Modern_Optional` reference (user may delete any optional node in Unity Hierarchy!).
   - Clean proportional bitmap digit layout helper (`RenderProportionalBitmapNumber`) so narrow `1` never leaves ugly gaps.
   - Real official sub-UI (e.g., filter popups, skill icon cards, tab switching, empty-state handling).
2. Update `Assets/_Project/Scripts/Editor/Phase2WorldPanelBuilder.cs`:
   - Configure all sprites in the panel folder + `Icons/Elements` + `Icons/Roles` as `Sprite / Single / Uncompressed / maxTextureSize >= 2048`.
   - Build exact `01_Frame_Static` / `02_Core_Classic` / `03_Modern_Optional` hierarchy strictly from `<panel>-layout.json`.
   - Add/update single-panel menu item `Aoqi/World Flow/Update <Panel> (...)` + rebind `MainHudController`.

### Phase 5: Automated Compile, Test & Asset Audit
1. Run:
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-flash-ui-panel/scripts/verify_unity_build.ps1"
   ```
   Must exit `0` with **0 errors, 0 warnings** across all 5 assemblies and **all EditMode NUnit tests passing**.
2. Run a quick Python asset audit verifying every PNG referenced in `<panel>-layout.json` and `Phase2WorldPanelBuilder.cs` exists on disk (**0 missing**).

### Phase 6: Final Review & User Handoff
- Provide clickable `file:///` links to the QA image and modified files, list every verified change, and give the exact single Unity menu item for the user to click and test in Play mode.

---

## Codex CLI `exec` Delegation Protocol (Coordinator Runbook)

When delegating panel work to Codex CLI (`gpt-6.3-astra`, medium reasoning):

```powershell
codex exec -m gpt-6.3-astra -c model_reasoning_effort=medium -s workspace-write -C "$(git rev-parse --show-toplevel)" -i "<optional_reference_or_screenshot_png>" "<prompt>"
```

**Coordinator Checklist before & after `codex exec`**:
1. **Before**: Specify the exact skill path (`.agents/skills/aoqi-flash-ui-panel/SKILL.md`), target SWF/XML/AS3 paths, allowed write files (whitelist to avoid colliding with concurrent sessions), and concrete acceptance criteria.
2. **During**: Let Codex run the entire extract → compile → QA-render → C# edit → `verify_unity_build.ps1` loop autonomously.
3. **After**: Coordinator MUST independently verify:
   - Inspect Codex's generated `*_qa.png` via isolated `research` subagent (never trust text-only self-reports).
   - Check `git status --short` / `git diff --stat` to confirm scope hygiene (no unintended edits, no tracked SWFs/LocalAssets).
   - Confirm `verify_unity_build.ps1` passes cleanly before handing off to the user.
