# 人物纸片人系统设计定稿 (`paperdoll-system.md`)

> **文档状态**：Phase 1 已实装验收（见 `PaperdollSystemTests`）；Phase 2（2012 服装店购买与成就/挑战解锁途径）待后续接入。
> 本页记录 `Aoqi-Restart` **人物纸片人、大世界移动/飞行/坐骑 V1/施法动作、身边奇奇与跟随精灵、人物面板（方案 A）**的设计口径、数据契约与现役模块落点。

---

## 1. 已拍板核心口径（铁律，勿擅自偏移）

1. **魔模口径**：**始终采用初代经典魔模（`ClothesModelType.CLASSICAL_MODEL = 0`）**，素体为 `a000002`（官方阴影）、`a000005`（打底衫）、`a000006`（头）、`a000007`（身体与双臂）。不引入二代潮流魔模。
2. **坐骑口径**：**始终采用初代坐骑 V1（`skin/a10xxxx.swf`，27 款经典坐骑）**，直接复用纸片人 63 层渲染管线的 `QI_CHONG__QIAN (10)` 与 `QI_CHONG__HOU (58)` 前后双层夹住人物骑乘动作（Row 6/7）。大世界停步时人物与坐骑同步停在对应方向的第 0 帧。坐骑列表按统一包围盒合成前后层缩略图。
3. **人物面板选型与多皮肤可切换架构**：**首发实装 `skin_1 经典形象`（`usercard_skin_1.swf`），底层按 `UserCardSkinPack` 契约支持全部 7 套官方皮肤（`skin_1..7`）一键热切换**，挂载在主城底栏 **「人物」(`btn_usercard`)**。
   - 经典皮肤从本地 `usercard_skin_1.swf` 提取原生资料卡、战力切换、改名按钮、称号页和底部入口。信息、服装、称号、背包使用原版双态页签，历程在原版空白页签上写入单机文字。左侧「形象卡皮肤」切换已安装的皮肤包。
   - **三大核心单机语义**：
     1. **右上角货币栏**：集中展示金币与钻石（剥离奥币与充值入口）。
     2. **左侧静立纸片人舞台**：默认呈现正面静立纸片人（支持服装/翅膀自带循环动效，不放多余的四向旋转或走/施法/飞测试条）；名牌居中显示昵称，信息和服装页显示「一键脱下」。
     3. **右侧 5 大页签**：**① 信息（实时头像、改名、个人极限战斗力、出战阵容与收集展示） ② 服装（套装/单件复选框、真实下拉筛选与一键脱下） ③ 称号 ④ 历程 ⑤ 背包（跨子系统统一物品检视中心：全部 / 通用道具 / 精灵养成 / 精灵孵化 / 农场家园，点击槽位可只读检视来源系统与用途说明）**。
   - **收集展示**（`UserCardPanelController.Collections.cs`）中的「经典坐骑」和「奇奇形态」打开独立弹窗。坐骑典藏每页四款，可预览当前装扮骑乘效果。更换奇奇每页三款，取消跟随保留上次形态。两者都优先列出已拥有条目，未获得的显示灰色且不能装备。初次打开定位到当前使用的条目，关闭返回信息页。
   - **基础形象衣柜**（`UserCardPanelController.Wardrobe.cs`）：套装每页展示一套全身形象和部件，可按名称跳转。浏览不写存档，集齐后点击全身图或「整套穿戴」一次换装。单件每页 12 格，已拥有的排在前面，组内按目录顺序排列。穿脱时原位更新勾选状态，「当前穿戴」筛选会移除脱下的单件。卡片只显示单行名称，悬停查看全名、部位、所属套装和操作提示。两种预览都按图层位置合成，优先使用高清形象，缺图时整组回退至站立帧。
   - **单件筛选**参照 Flash 的 `ClothesFilterSetter`、`ClothAvatarTypes` 和 `GetClothesData`。10 个一级入口中，头部、服装、手部、背部、配饰、前景可展开。点击父项查看整个部位，子项只匹配一种类型。背部按顺序展开翅膀、豪车、背饰、装饰、披风。豪车类型为 10，画在人物身后的第 56 层，独立的背景类型为 22。保留本项目的「当前穿戴」、固定排序和未获得物品预览。套装仍按名称直接跳转。
   - **穿戴规则**：按大世界装扮的全部 `Parts[].Pos` 判断冲突，重叠时替换整件，保留其他装扮。缺件或套内冲突时整套操作不生效。经典素体与 `AvatarType == 0` 占位件不进入衣柜，刷新形象时从旧存档的解锁和穿戴列表中移除这些 ID。
4. **飞行与施法动作（官方「人物」悬停子菜单 + 动作面板，已移除大世界表情栏）**：
   - 悬停底栏「人物」(`btn_usercard`) 弹出与 `PetDockMenu` / `TacticsDockMenu` 完全一致的竖排子菜单 `UserCardDockMenu`（`Width=124, Height=216, Upper=114`，`139×112` 官方白色手套 + 微软雅黑粗体「动作」+ 青色光晕 Hover 与 `1.0↔1.1×` 平滑缩放）：
     - **「动作」**：打开 1:1 官方 `shoot_res.swf` 明黄 **动作面板 (`ShootPanel`, `385×281`)**（已剥离 `ScalingGrid` 消除九宫格接缝，保留 10 格白底圆角槽与底部 `< 1/1 >` 翻页条），含 **`[1] 飞行`**（及双形态翅膀的 **`形态1` / `形态2`** 切换）+ **`[2]–[5]` 施展魔法**（官方首发 4 卡：`card1` 火球 / `card2` 冰晶 / `card6` 水弹 / `card9` 金羽飞箭 + 官方 `mcQuickKey` 数字徽章 `2..5`，点击进入瞄准光标，点击场景触发人物 Row 4/5 施法动作并发射官方 `shooteffectservice_res.swf` 弹道与命中特效）。
     - 已按评审口径**移除「表情」子菜单与头顶表情栏**。
   - **飞行规则**：穿戴任意可飞行装扮（`canFly == true`）后可通过动作面板 `[1]` 或快捷键 `1`/`F` 起飞/降落；**飞行态可直线飞越地面地形障碍**（跳过 A* 障碍判定），在室内禁飞场景（`pet_hospital`、`stargod_hall`、`pet_center`、`itemshop` 等 `noFlyMaps`）自动降落并禁止起飞。
   - **速度与互斥**：步行基础速度 `4.0`（`1.0×`）/ 飞行 `1.25×`（`5.0`）/ V1 坐骑 `1.35×`（`5.4`）；飞行与骑乘互斥（上马自动降落，起飞自动下马）。不实现原地坐下。
   - **清晰度、脚部锚点与官方名牌**：全部 356 套 1× 皮肤已离线 2× xBR 边缘保持高清化（`scale = 2`，`ppu = 200` 匹配 1920×1120 舞台 1:1 像素密度）；主角坐标原点严格对齐双脚落地中心 `(0, 0)`，挂接官服 `play_res.swf` 蓝星脚底光圈 `SelectedSymbol` 与双脚正下方黑字白描边昵称。
   - **平滑寻路、双模式点击光圈与官方四层遮挡**：采用官服同规格 `120×70`（8px Flash 格）网格 + `CanLine()` 直线优先与 String-Pulling 路径拉直 + 水平防抖四向朝向；区分通用 UI 点击（深蓝描边高对比晶蓝双环 + 6 颗星尘微粒轻快溅射）与大世界可移动地面点击（官服 `play_res_scene.swf` 原装 2× MSAA `ClickedSymbol` 暖金双弧贴地波纹 + 带深色描边与弹性落点动画的立体下落定位箭头指针）；统一 `WorldDepthSort` 零 `SortingGroup` 步长 80 四层深度（`Background -300..-61` / `GroundMarker -50` / `Overlap 动态 Y-Sort 0..25679`（飞行态严格按地面投影点排序，纯 `Renderer.sortingOrder` 杜绝 URP 2D `SortingGroup` 与裸 `SpriteRenderer` 混排错乱，统一涵盖主角、跟随宠、奇奇、野生宠、NPC 与地图动态/静态 `overlap` 物件）/ `Foreground 28000` / `TopFX 29000+`）。
5. **身边跟随的奇奇 & 大世界跟随精灵（双伙伴同屏）**：
   - 支持 **1 只实景奇奇（浮在肩侧）+ 1 只跟随精灵（走在身后）同时跟随**；左下角 `QiqiAssistantController` 保留原有气泡提示/引导职责不变。
   - **奇奇首次刷出时机**：新存档在 **序章 Beat 4（乐飞赠送奇奇，进入 `PrologueStep >= HospitalHeal`）** 后自动开启并刷出初阶奇奇（`30001`）；已过序章的老存档迁移时默认开启初阶奇奇跟随。
   - **V1 精灵背包联动 (`OfficialPetBagPanel`)**：
     - 绑定冻结 Prefab 中已有的原装左侧按钮 `ui.Optional[0]`（**跟随** `follow`）与 `ui.Optional[1]`（**坐骑** `ride`）。
     - 选中背包内的精灵后，点击「跟随」即可设为/取消大世界跟随精灵（首批补拉 143 只名册行走宠 `skin/a02xxxx.swf`）。
     - 仅 `autoUnlockByPet` 为真的坐骑按图鉴或持有记录永久解锁。优先匹配 `linkedUnitId`，缺省才使用 `officialPetId`。当前绑定黄金圣龙（本地 9001）和超能梦梦（990），也可在精灵背包直接骑乘。
6. **分期范围（Phase 1 vs Phase 2）**：
   - **Phase 1（当前专注功能实现）**：
     - 创角默认赠送对应性别新手装（男：`[8, 10, 11]` 红；女：`[12, 13, 14]` 粉），老存档迁移自动补发。
     - 独立坐骑和额外奇奇形态可通过 `RewardEntry.Mount`、`RewardEntry.Qiqi` 单独发放并去重。暂未配置具体掉落。
     - **ESC 系统菜单**新增独立按钮 **「解锁演示衣柜/坐骑/奇奇」**，一键全解锁方便完整体验所有纸片人功能。
   - **Phase 2（后续获取闭环）**：商业街 2012 怀旧服装店购买、主线/挑战解锁服装翅膀与奇奇形态。

---

### 一代衣柜的高清展示动画

左侧人物按 `DocPlay` 的 25 帧/秒播放 `skinview` 的 `_B` 部件。当前 170 件单品里有 148 件静止、17 件循环、5 件入场后常驻。后两类共 24 个动态部件。替换其他部位时保留已穿部件的播放进度。右侧缩略图固定取能看清主体的代表帧。坐骑页骑乘和大世界仍各用原来的动作表。

| 部件 | 主时间轴 | 常驻子轨道周期（帧） |
|---|---|---|
| 炫蓝跑车、火龙音速 | 分别每 80、79 帧重播 | — |
| 烈焰飞车 | 第 94 帧停止 | 43、27、43 |
| 帝之飞车 | 第 84 帧停止 | 8、27 |
| 未来战士 | 第 99 帧停止 | 40、100、12 |
| 凌空飞刃6星 | 第 112 帧停止 | 固定层、37、30 |
| 凌空飞刃翅膀态 | 第 90 帧停止 | 37、41、60、12 |

`UserCardPanelController.Motion.cs` 按需读取 `ExternalData/packs/base/paperdoll/skinmotion/a{六位ID}_{部件号}.json`。没有清单时使用原静帧。`intro` 为进入常驻帧之前的帧数，非零时仅首轨播放一次，其余轨道从常驻首帧起各自循环。空帧保留原时长。图集以部件名加 `_{页号}.png` 命名，`_pose.png` 为可选代表帧。

外部包不入 Git。在项目根目录按 `.agents/skills/aoqi-flash-ui-panel/scripts/WardrobeMotion.java` 顶部命令重建动画。脚本记录了当前一代资源的符号、停止帧所在时间轴、深度分组与周期。更换 SWF 后需重新核对帧脚本。菜单箭头取自 `usercard__skin__usercard_skin_1.swf` 的精灵 1042，用 FFDec 以 2 倍导出首帧到 `paperdoll/ui/usercard/skins/skin_1/dropdown_arrow.png`。

---

## 2. 存档 Schema 扩展 (`PlayerSaveProfile.Paperdoll`)

在 `Assets/_Project/Scripts/Data/SaveProfileModels.cs` 为 `PlayerSaveProfile` 新增 `PaperdollSaveData Paperdoll`（独立子对象，完全向后兼容已有 3 槽 JSON 存档）：

```csharp
public sealed class PaperdollSaveData
{
    public List<int> EquippedClothIds { get; set; } = new();      // 当前穿戴装扮 ID（不含常驻素体 2/5/6/7）
    public List<int> UnlockedClothIds { get; set; } = new();      // 已解锁装扮/翅膀/豪车 ID
    public List<int> UnlockedMountSkinIds { get; set; } = new();  // 已解锁 V1 坐骑 skinId (10xxxx)
    public List<int> UnlockedQiqiIds { get; set; } = new();       // 已解锁奇奇形态 skinId (30xxx)
    public List<int> UnlockedUserCardSkinIds { get; set; } = new(); // 已解锁人物面板皮肤 ID (1..7，默认含 1)
    public int ActiveUserCardSkinId { get; set; } = 1;            // 当前启用的人物面板皮肤 ID (1=经典形象)
    public int ActiveMountSkinId { get; set; } = 0;               // 当前骑乘的 V1 坐骑 skinId（0=未骑乘）
    public bool IsFlying { get; set; } = false;                   // 当前是否处于飞行态（与 ActiveMountSkinId 互斥）
    public int FlyForm { get; set; } = 1;                         // 双形态飞行装当前形态 (1 or 2)
    public int ActiveQiqiId { get; set; } = 30001;                // 当前选择的跟随奇奇形态
    public bool QiqiFollowing { get; set; } = false;              // 是否开启实景奇奇跟随
    public bool QiqiInitialized { get; set; } = false;            // 标记是否已触发过 Beat4 自动开启，防覆盖用户手动关闭
    public string FollowPetInstanceId { get; set; } = "";         // 当前大世界跟随的精灵 instanceId（空=无跟随）
}
```

### 迁移与不变量（`MigrateAndNormalize`）
- 新建存档或旧存档首次迁移：
  - 按 `Gender` 补发并默认穿戴新手装（男 `[8, 10, 11]` / 女 `[12, 13, 14]`），加入 `UnlockedClothIds`。
  - 默认解锁初阶奇奇 `30001`；若 `PrologueStep >= PrologueStep.HospitalHeal` 且 `!QiqiInitialized`，自动置 `QiqiFollowing = true`、`QiqiInitialized = true`。
  - 飞行与骑乘互斥：若 `ActiveMountSkinId > 0`，强制 `IsFlying = false`。
  - 校验 `FollowPetInstanceId` 必须指向当前 `OwnedPets` 中非 `Released` 的有效精灵，否则清空。

---

### 人物信息与冒险称号

- 信息页采用 `MyDetailInfo_1` 的底板。头像旁分三行展示称号、冒险龄与累计游玩时长（小时:分钟）、存档槽位（第2档）与初始伙伴。伙伴头像按开档时选择的精灵展示，不随进化或换装改变。点奥奇名或「修改」编辑，点「确定」或按回车保存，点「取消」或按 Esc 放弃编辑。右下四格分别打开图鉴、套装、坐骑典藏与更换奇奇，预览当前装扮、坐骑和奇奇形象，未骑乘时显示加号。「历程」显示初始伙伴、所在地图和完整进度，点当前主线进入任务面板。
- 在基础皮肤包安装后，运行 `python .agents/skills/aoqi-flash-ui-panel/scripts/compile_usercard_profile_1to1.py` 可从本地 Flash 库重建 26 张图层。输出位于 `ExternalData/packs/base/paperdoll/ui/usercard/skins/skin_1/`，原始文件和导出图层不随 Git 分发。

每个存档在 `PlayerSaveProfile.Adventure` 中独立记录冒险历程。老存档第一次加载时，以当前生效阵容初始化个人极限战斗力，历史时长保留已有秒数，缺失时从零累计。首次迁移胜场取已有胜场与可确认的不同战斗通关数中较大者，不推算重复次数，也不把小游戏或剧情对决计入胜场。

- 个人极限战斗力保留本档生效阵容的最高战力，和布阵页使用相同的阵容预览计算。点双箭头切换当前阵容与个人极限战力，点阵型或空位进入布阵。当前出战阵容始终可见，仅显示头像、名字、等级和队长标记，点击精灵查看详情。旧存档的隐藏设置会被忽略。
- 任务和图鉴按本版本目录统计。满级精灵按背包与仓库内的实例统计，等级上限取形态与全局上限中较低者，已放生的精灵不计入。
- 游戏时长只累计前台、未暂停且非加载中的大世界和正式战斗时间，按小时和分钟显示，跨次保留不足一分钟的秒数。编辑器直接运行大世界、切到其他编辑器标签时也计时。大世界每跨过一分钟保存一次，暂停和退出时保存余下时间。正式胜利在结算时计一次，允许重复挑战，战后的捕捉不重复计数。回放、试用、预览、剧情幻象和沙盒模拟不增加胜场。
- 点头像旁的称号、右侧「称号」页签或历程内的「冒险称号」打开列表。点行展开获得条件，点右侧复选框佩戴或摘下。首批 8 个称号的条件见 `AdventureRecord.cs`。解锁永久保留，切换时立即存档。

---

## 3. 外部运行时包契约 (`ExternalData/packs/base/paperdoll/`)

| 路径 | 用途 |
|---|---|
| `paperdoll/ui/collections/` | 坐骑典藏与更换奇奇弹窗、卡面及前后层彩色和灰色首帧。先生成纸娃娃基础包，再运行 `python .agents/skills/aoqi-flash-ui-panel/scripts/compile_usercard_collections_1to1.py`。 |
| `paperdoll/paperdoll_catalog.json` | 全量 Phase 1 精选包元数据（33 经典套装、18 翅膀/飞行器、5 豪车、27 只 V1 坐骑含 `linkedUnitId`/`officialPetId`、10 套奇奇、143 只名册跟随宠、4 魔法卡、7 表情、禁飞地图与移速倍率） |
| `paperdoll/skins/aXXXXXX.{png,json}` | 单个官方 Flash 皮肤的紧凑图集与精确 `parts[{no, pos(0..62), rows[row][col]=[sx,sy,sw,sh,ox,oy]}]`（遵循官方 `ClothPartBitmap` 10 行动作表与 63 层 `SkinPosInfo`） |
| `paperdoll/ui/usercard/skin_registry.json` & `skins/skin_{id}/` | 多皮肤注册表与 2× MSAA 官方 `usercard_skin_{id}` 纯净原生切图包及 `skin_manifest.json`（首发已编译 `skin_1`，预留 `skin_2..7` 一键热切槽位） |
| `paperdoll/ui/action/*.{png,json}` | 2× MSAA 底栏「动作」悬停图（139×112 正常/悬停）、1:1 `ShootPanel` 切图、`shoot_layout.json`、`qkey_2..5`、`card_1..4`（官服 1/2/6/9 卡）与瞄准光标 |
| `paperdoll/vfx/shoot/*.{png,json}` | 2× MSAA 官方 4 系魔法弹道与命中爆裂帧带 |

---

## 4. 现役模块与文件落点（Phase 1 已实装）

| 程序集 | 现役核心文件 | 职责 |
|---|---|---|
| `Aoqi.Data` | `SaveProfileModels.cs`、`PaperdollModels.cs`、`PaperdollService.cs`、`WorldGridPathfinder.cs`、`WorldDepthSort.cs` | 存档字段与迁移、目录加载、穿脱槽位冲突处理（按 `SkinPosInfo` 覆盖替换）、坐骑/飞行互斥、拥有精灵自动解锁 V1 坐骑、一键解锁演示包、`120×70` 直线/拐点拉直寻路与四层 Y-Sort 排序算法 |
| `Aoqi.Runtime` | `Runtime/World/PaperdollAssetStore.cs` | 懒加载并缓存 `paperdoll_catalog.json`、`skins/aXXXXXX.{png,json}`、`ui/*`、`vfx/*`，`OnDestroy` 严格释放动态纹理与 Sprite |
| `Aoqi.Runtime` | `Runtime/World/WorldPaperdollView.cs` | 多层 `SpriteRenderer` 纸片人渲染器（按 `SkinPosInfo 62→0` 排序、10 行动作表站/走/施法/骑/飞、4 向翻转、飞行浮空起伏与阴影分离） |
| `Aoqi.Runtime` | `Runtime/World/WorldCompanionLayer.cs` | 大世界双伙伴同屏跟随层（肩侧漂浮奇奇 + 身后慢速跟随精灵，自动随 `PrologueStep >= HospitalHeal` 刷出奇奇） |
| `Aoqi.Runtime` | `Runtime/World/WorldMagicShootFx.cs`、`WorldGroundMoveMarker.cs`、`Runtime/UI/MouseClickRippleEffect.cs` | 4 系魔法弹道与命中爆裂 VFX、地面暖金双弧移动落点指针与通用 UI 点击晶蓝星尘反馈 |
| `Aoqi.Runtime` | `Runtime/World/WorldPlayerController.cs` | 接入 `WorldPaperdollView`、平滑 4 向行走、飞行直线穿障 + 禁飞场景降落、1.0/1.25/1.35 移速倍率、施法瞄准与触发 |
| `Aoqi.Runtime` | `Runtime/UI/UserCardDockMenu.cs`、`WorldActionPopupController.cs`、`UserCardSkinPack.cs`、`UserCardPanelController.cs` | 底栏「人物」悬停子菜单（仅保留「动作」，风格与 `PetDockMenu` 1:1 一致）、1:1 官方明黄 `ShootPanel`、多皮肤包加载器 `UserCardSkinPack`、1:1 官方多皮肤人物面板（静立纸片人舞台 + 货币 + 5 个页签，含信息、服装、称号、历程和背包 + 左侧多皮肤切换入口） |
| `Aoqi.Runtime` | `Runtime/UI/MainHudController.cs`、`PetBagPanelController.cs`、`WorldLoopHost.cs`、`PrologueDirector.cs` | 绑定底栏 `btn_usercard`、ESC 演示解锁按钮、V1 背包「跟随/骑乘」按钮、Beat 4 奇奇自动刷出与 ESC 层级关闭栈 |
| `Aoqi.Tests.EditMode` | `Tests/EditMode/PaperdollSystemTests.cs` | 纯逻辑与资源检查覆盖存档迁移与 Beat 4 奇奇触发、穿脱槽位与脱翼降落、飞行/坐骑互斥与禁飞检查、拥有精灵解锁坐骑与放生清跟随、演示全解锁去重、`WorldGridPathfinder` 拉直寻路与 `WorldDepthSort` 四层排序 |
