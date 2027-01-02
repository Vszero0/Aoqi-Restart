# 《奥奇传说》官方 Flash 战斗演出规范与本地改造蓝图 (`visual-spec.md`)

> 当前的锁定目标、命中分段、实时属性和 Unity 验收样例见[经典技能与回放](classic-skills-v1.md)。

> **调研基准**：基于官方 Flash 战斗客户端 `battle.swf`（192 个 AS3 源码类）、`library_interfaces.swf`、`battleconfig/battleconfig.swf`（全部 21 份官方 XML，含 18,628 条 `SkillConfigXML` 与 `SkillEmbedEffectXML`）、`default.swf`、`ui_res.swf`、`common_res.swf`、`battle_uniqueskill_effect.swf` 及本地 66 套 `action*.swf` / `effect*.swf` 实测整理。  
> **适用范围**：`Aoqi.Runtime` 战斗表现层（`BattleStageView`、`BattlePlaybackController`、`UnitActorView`、`BattleHudView`、`ExternalAssetProvider`）；**严禁反向修改 `Aoqi.Core` 战斗数值与 RNG 确定性**。

---

## 1. 暴击闪屏、屏幕红边与蓄力动画

| 表现项 | 官方 Flash 原版实现（AS3 实证） | 本地现状 | 改造规范 |
|---|---|---|---|
| **暴击及连击红边** | `PlayEffectCommand` 和 `BattleMultiHitEffectUI` 各自持有 `RedScreenRes`，在 FightingTop 重播 | 曾共用一张半尺寸图，限频并淡出 | P4-3 恢复原图、单帧红边和独立叠加，详见下文 |
| **命中震屏** | 暴击或技能 `shock=1` 时，`ShockScreenHelper` 让战场偏移 15 px | 曾在首次命中立即衰减震动，背景静止 | P4 按每段命中请求震屏，背景与战场同步，见下文 |
| **超杀前蓄力光爆** | `UniqueSkillEffectCommand.as` 释放超杀前先暂停动作并熄灭满气势金焰，在施法者体中 (`CENTER`) 播放 `battle_uniqueskill_effect.swf`：<br>• 无黑屏超杀：**`Effect10002`**（16 帧金黄星芒火花爆发）<br>• 黑屏超杀：**`Effect10003`**（14 帧蓝白十字光爆冲击波） | 缺失 | 从官方 CDN 拉取 `battle/battle_uniqueskill_effect.swf` 解包入 `common_vfx_atlas`，按档位在施法者中心播放 |
| **近战蓄力起跳 (`WarmUpCommand`)** | 近战 4 段式：`WarmUpCommand`（原地播 `1 ~ jumpFrame` 蓄力前摇）→ `ApproachCommand`（0.10s 疾闪到敌前）→ `PlayCloseActionCommand`（续播 `jumpFrame+1 ~ 末帧` 挥砍）→ `ReturnCommand`（0.10s 疾闪归位） | 不拆 `jumpFrame`，0.21s 匀速滑行 | 按 `SkillConfigXML.@jump` 拆分前摇与落地挥砍，配合 0.10s 淡隐疾闪移动 |

---

## 2. 官方大招 5 级演出挡位体系（废除全员强制立绘条幅）

官方 Flash **绝不对所有精灵弹出全屏立绘丝带横幅**，而是由 `UniqueSkillEffectCommand` + `ShowSkillNameCommand` + `EmbedCommandMovie` 配合 `SkillConfigXML` / `SkillEmbedEffectXML` 严格分层：

| 档位 | 官方配置条件 | 实际视觉演出流程 | 初代名册真实归属示例 |
|---|---|---|---|
| **全员共性** | 所有超杀 (`uniqueSkill`) | ① 熄灭满气势金焰 → ② 中心播放聚气光爆 (`Effect10002` / `Effect10003`) → ③ 攻击前在施法者**头顶 (`TOP`)** 弹出 `effect200*.swf` 自带的 **`EffectName{skillId}`**（3 帧淡入 → 16 帧停留 → 10 帧淡出，同时临时隐藏血条/气势条防遮挡） | 通常取 `EffectName200xxx`，天闪改取内嵌的书法字元件 |
| **T1 · 基础超杀** | `action="3"`, `black="0"`, `hideother="0"` | 复用普攻第 3 帧动作 + `Effect10002` 金黄聚气 + **头顶大招名** + 超杀特效（部分 `shock="1"` 带震屏） | 小爆、小酷、小蓝、粉嘟嘟系、一叶兽系、小土猪系、爱心梦梦、热血梦梦、星格等 |
| **T2 · 独立动作超杀** | `action="4"`, `black="0"`, `hideother="0"` | **独立第 4 帧专属超杀动作** + `Effect10002` 聚气 + 头顶大招名 + 震屏 (`shock="1"`) | 爆爆、爆爆龙、酷拉、蓝蓝、蓝蓝露、**修尔 (512)**、千鸟丸 (381)、暗沙 (309)、武月天 (366) |
| **T3 · 周围黑屏超杀** | `black="1"`, `hideother="0"` | `movieLayerBelow` 全屏黑色幕布 (`alpha=0.8`) 压暗背景 + 黑屏专属 **`Effect10003` 蓝白光爆** + 独立第 4 帧动作 + 头顶大招名 + 震屏 | **神盾阿瑞斯 (1013)**、**哆啦梦梦 (192)** |
| **T4 · 黑屏清场特写** | `black="1"`, `hideother="1"` | 在 T3 基础上隐藏场上除施法者与目标外的**全部其他精灵**及地面层，纯黑舞台单挑特写（经典初代 `pid ≤ 1100` 全服仅此 1 例） | **龙炎 (739)**（同时含 T5 专属播片） |
| **T5 · 顶级专属全屏播片** | `SkillEmbedEffectXML` 配置 `type="0"` `battlemovie/battlemovie200{pid}.swf`（在 `ssnc` 或 `bac` 时机插入） | `movieLayerAbove` 播放 22–26 帧官方手绘矢量全屏播片（敌方自动水平镜像 `scaleX=-1`），播完后衔接头顶大招名与超杀特效 | **官方原版 6+1 只**：**诺亚 (496)**、`26f`；**帝释天 (714)**、`26f`；**龙炎 (739)**、`22f`；**黄金圣龙 (551)**、`26f`；**碎空终结者 (471)**、`26f`；**洛萨 (316)**、`26f`；（*星格 `76`* 挂在 `210076`、`26f`） |

---

## 3. 多段连击特效与播报 (`BattleMultiHitEffectUI`)

官方多段连击完全由表现层特效 SWF 驱动，**不改变 `Aoqi.Core` 的单次伤害结算值**：

1. **多段拆分 (`EffectSplitData`)**：读取 `effect100*.swf` / `effect200*.swf` 中全部 `bubble` 帧标签数量 $N$，将总血量/护盾伤害按 $\pm 15\%$ 微随机抖动拆分为 $N$ 段依次跳字与扣血（视觉表现用独立 UI 随机数，绝不消耗 `BattleRng`）。
2. **每段闪红边**　原版 `totalHitNum > 1` 时每段受击触发 `RedScreenRes`。Unity 逐段重播 `hurt`，有生命或护盾损失的第一段即可闪红边，第二段才出连击板。
3. **动态连击板（战斗反馈 P2）**　按 `PlayEffectCommand`、`BattleMultiHitEffectUI`、`BattleMultiHitEffectDamageUI` 和 `NumberUtil.genArtNum2` 还原。Unity 由 `BattlePlaybackController` 按本次出手、逐目标统计，`BattleComboView` 播放。
   - **触发与单跳**　只计实际扣血或扣盾的段。第一击单跳，第二击创建连击板，以后每击重播火焰和段数，更新累计值。末击仍单跳。同段既扣盾又扣血时只跳盾值，两个累计值都更新。末尾拆出零伤害时从最后一个有效命中计时。
   - **火焰和段数**　`ui_res.swf` 的 `MultiHitEffectUIRes` #459 内，`hitword` #458 按 A、B、B、A、A、A 播放后停住，A 和 B 是 #454、#456 两张原图。段数按 `HitNum0–9` 逐位弹出，间距 −10 像素，第 1 至 4 帧分别取图，第 5 至 8 帧复用同一图，停在第 8 帧。
   - **累计值**　取 `battle/digit/damage_{health,shield}.swf` 的数字和“伤害”字样（#42、#43），数字间距 5 像素。累计值位于连击字上方。纯盾伤占一行，混合伤害的银色盾伤位于生命伤害上方 45 像素。
   - **整板动画**　25 fps 下仅入场时用 1 帧放大到 1.5 倍并水平模糊，再用 3 帧回到正常大小。末击后保留 2 秒，先撤段数和生命行，火焰和剩余盾伤行用 3 帧向左移最多 20 像素并模糊，最后移除。Unity 的 2 秒跟随回放倍速和暂停，原版使用 Timer。水平模糊用 URP 逐图块 21 次采样近似 Flash 的 blurX=30，材质不可用时保留缩放和位移。
   - **挂点与避让**　从受击者身体顶边中点入场，落点距舞台左、上至少 200、175 逻辑像素。Unity 同时限制右界，已有单跳时向右让出最多 68 像素，同排连击板重叠时错开 30 像素。显示期间暂时隐藏该目标的血条和气势条，退场或跳过后解除隐藏。
4. **正式名册的多段演出示例**（按 `battle-visual-config.json` 中命中点数大于 1 统计，146 只共 14 个普攻、28 个超杀）：
   - 普攻多段：热血梦梦 (3 连)、诺亚 (3 连)、修尔 (3 连)、黄金圣龙 (4 连)
   - 超杀多段：酷拉兽 (2 连)、修尔 (3 连)、武月天 (5 连)、千鸟丸 (5 连)、**诺亚 (6 连：帧 1/4/9/13/16/22)**

### 战斗动作与技能时间轴

- 正式名册 146 只按项目 `unitId` 装载，按 `officialPetId` 查询 Flash 原包。序章幻象 6 条保留独立调校。普通战斗沿用 `flash_main_config.xml` 的 `battleFrameRate=25`。每只精灵的待机、受击、普攻、超杀和两条目标特效保留完整帧序，另有 24 套单体首领高清待机。
- `SkillConfigXML.action` 决定使用哪个动作。超杀为 3 时复用普攻动作，特效、起跳帧、震屏和命中点仍独立。动作帧序从 1 开始，图集事件从 0 开始。星格普攻 100076 的特效帧 33 超过动作长度 24，按 `PlayEffectCommand` 越界分支取倒数第二帧（第 23 帧）。
- `normalHits` / `superHits` 保留目标特效 `Effect{技能ID}` 的每个 `bubble` 时刻，包括单段延迟。599、600 普攻在动作第 4 帧起跳、第 11 帧出特效，特效第 3、11 帧跳字。超杀原地第 19 帧出特效，特效第 3 帧跳字并震屏。
- 天闪 200911 无独立 `EffectName`。从 `EffectFullScreen200911` 内部元件 101 第 41 帧提取“飞翼断空斩”，复用头顶技能名播放逻辑。没有接入全屏立绘。
- 同一图集的相同像素只存一份，每帧保留独立的定位点。回放按矩形、定位点和每单位像素数复用 Sprite。FFDec 在静止位图的后续帧可能输出空图，须对照原显示列表区分延续、移除和真正的透明帧。
- `ExternalAssetProvider.PreloadBattle` 按双方参战模板的 `superMovie` 去重，在加载页每帧最多解码一份全屏演出图集。回放只读缓存，缺失的可选演出直接跳过。换队时保留双方仍需的图集，释放其余纹理和 Sprite，退出战斗场景时全部释放。

### 震屏与受击（战斗反馈 P4-1、P4-2）

- **何时触发**　`PlayEffectCommand.onBubbleFrame` 在每段、每个目标判定。闪避和免疫跳过。普通命中查对应技能的 `normalShock` 或 `superShock`，暴击无条件请求震屏。多目标沿用战报顺序，同一时刻只接受首个有效请求，锁内请求丢弃。
- **镜头节拍**　Flash 的 `ShockScreenHelper` 用 40 ms 定时器。Unity 按战斗时钟推进，命中时锁定，40 ms 偏移，80 ms 归位，120 ms 解锁。同刻先解锁再处理新命中，因此诺亚六段超杀可震六次。暂停、倍速作用于整个序列。高速回放时渲染帧可能跨过偏移窗口，不延长震屏补帧。
- **位移**　非暴击向下 15 逻辑像素。暴击取 `int((random - 0.5) * 180)` 度，场景相对 Flash 的 `scrollRect` 反向移动，Unity 坐标为 `(-sin θ, -cos θ) × 0.15`。只用表现层随机数。战场、精灵、特效和背景同移，固定 HUD 与红边留在屏幕上。16∶9 边缘只在偏移时镜像补齐，静止构图不变。跳过、清场立即归位。
- **受击**　沿用 25 fps 的 `hurt` 动作和重新起播逻辑，移除额外的 45 ms 全局冻结、110 ms 染红与左右 6 px 摆动。保留闪避、免疫后撤与阵亡淡出。
- **配表**　用 `officialPetId` 查 Flash `SkillConfigXML`，分别加 100000、200000 对应普攻和超杀。P4 核对当时 160 只正式精灵，补齐项目 ID 1014、2003（官方 1003）、959、940、984–987、953、934、941 的超杀震屏。新增精灵须核对实际技能 ID，避免照搬其他形态的震屏开关。

### 暴击与连击红边（战斗反馈 P4-3）

- **原包与层级**　`common/ui_res.swf` 的 `RedScreenRes` #500 第 1 帧显示 #499（位图 #498），第 2 帧移除。`pack_battle_callouts.py` 把 968 × 568 原图连同 4 px 透明边打入 `hud_atlas.red_screen`，可用 `--check` 比对。Unity 的 `FightingTop` 在 HUD 之后、提示层之前创建，固定铺满 16∶9，不挡点击，不随战场抖动或因浮字层隐藏而失效。
- **逐段触发**　`BattlePlaybackController.Pulse` 中同一击的暴击目标共享一层，闪避与免疫跳过。多段技能按目标独立计层，当前段实际扣血或扣盾才闪，同一段扣两者也只闪一次。暴击和连击可同帧叠加。例如天闪三目标连击有暴击时是四层，五目标单段暴击只有一层。Flash 特殊玩家增益代打命令仅在扣血时触发连击，当前常规回放采用普通攻击命令的生命或盾损失规则。
- **时序**　`BattleFeedbackPresenter` 复用 Image，仅使用原图 Alpha。单次 1/25 秒战斗时间，不限频、不淡出。同一来源重触发从第 1 帧重播。一次回放更新可能跨过多个命中标记，故在更新开始时检查上一帧的实例。新触发至少保留到本次绘制，避免 4× 下 10 ms 窗口被跨过。低帧率下相邻冲击可能连续显示，不额外排队。暂停冻结战斗时钟，跳过、结算与清场清除所有红边。

### 命中判定与跳字（战斗反馈 P1、P3）

依据 Flash 的 `PlayEffectCommand.as`、`BattleAvatar.as` 中的 `showEffectMovie`、`showBubble` 与 `getAvatarPos`。以下帧数按 25 fps 的回放时间计算，暂停和倍速跟随战斗时钟。

- **素材和显示尺寸**　基础判定字、初代五神属性的“神强效”和格挡护罩取 `battle_common_effect.swf` 的原始 JPEG3 位图，连击火焰字取 `ui_res.swf` 的 #454 和 #456。位图按 960×540 逻辑像素原尺寸显示，静止判定字对齐像素边缘。强效 53×28、弱效 51×27、暴击 99×47、连击字 124×52。状态字、单跳数字、段数和累计值从 Flash 矢量符号以 2 倍采样导出，默认按 50% 显示。潜能爆发取 `ProBuff0` 第 17 帧。禁止用字体重排、重画火焰或超分替代原素材。
- **复打包**　在已有基础包上运行 `python3 .agents/skills/aoqi-asset-pipeline/scripts/pack_battle_callouts.py`，加 `--check` 可只核验 229 个图块。需要本地 Flash 原包、FFDec、Java 及 Pillow。旧版图集首次备份在 `LocalAssets/work/battle_hud_flash/backup/`。图集坐标随打包变化，完成后用下方命令刷新调校页。
- **触发**　原版 `PlayEffectCommand.onBubbleFrame` 按每个目标特效的 `bubble` 执行，`BattleAvatar.getEffectMCById` 每次创建新实例。Unity 按命中标记重播格挡、暴击、闪避或免疫，允许前一张尚未消失。实际扣血或扣盾的各段重播强弱效，拆出零伤害的段不额外跳字。闪避、免疫不产生连击。每次出手沿用同一份战报判定，日志、音效不按段重复结算，主伤害在末段按战报顺序提交。红边与震屏各自计时。
- **强弱效**　`RaceTypeConfigXML.parseConfig` 从 Flash 配置读取阈值，覆盖类内的 0.7、1.5 默认值。按战报的 `ElementBP` 分类，≤8000 显示弱效和灰字，≥12000 显示强效和红字，中间区间显示黄字。初代五神属性攻击方触发强效时取 `Effect10021–10025`，使用对应的 `NumberGrass/Water/Fire/Dark/Light` 和 `NumberBackground*`。底纹以 x=40 为注册点，仅拉伸横向。盾伤仍用灵盾数字。现有 25×25 表只有 0.5、0.7、1、1.3、1.5，门槛修正不改变这张表的分类。
- **挂点**　按 `AvatarEffectIds` 和 `BattleAvatar.getAvatarPos` 选择位置。使用待机首帧的矩形、注册点和实际显示高度近似原版 `bound`。暴击取前上角，格挡字和闪避取前缘中点，格挡盾和免疫取身体中心，反击取后缘中点。左右阵营交换前后边界，顶边中点按朝向镜像。强弱效取脚底注册点，原图中心分别在其下 16.35、15 像素，神强效在其下 21.5 像素。工作台的偏移在此基础上叠加。闪避和免疫仅让动作层用三次缓出向后移动 30 像素，0.6 秒后归位。
- **判定字与护罩**　正常目标从透明度 0.1 起，3 帧到 1，保持 16 帧，10 帧淡出。生成时目标已死亡或完全隐藏则从 1 淡出 24 帧。按本地修尔挑战 SWF 中 `TweenLite.defaultEase` 的二次缓出实现，第 1、3、19、24、29 帧经过后的透明度分别为 0.6、1、1、0.25、0。格挡同时创建 `Effect10`，#121 的前 7 张图各保持两帧，第 8 张一帧，15 帧循环，与格挡字共用淡入淡出时序。状态、属性箭头和技能名单独处理。
- **数字位置**　`NumberUtil.genArtNum` 只在相邻数字间减 2 像素，盾头和正负号保留完整宽度。`adjustPosition` 水平居中、底边挂在精灵顶边。保留连击板避让和出屏限制。Unity 按整串数字排序，最新一串压住旧串，避免不同串的字符交错。
- **密集跳字**　`BattleAvatar.showBubble` 遍历同一目标的整个 `_bubbleLayer`。盾伤、生命变化、治疗共享一个挂点。新数字从 0.5 倍起，1 帧到 0.9 并上移 3 像素，再用 14 帧到 1，最后 15 帧缩到 0.71 并淡出。每次新数字出现都中止所有旧数字的既有动画，保留当前缩放，从当前高度和透明度重新上移 70 像素，14 帧淡出。再次触发时从新位置继续。二次缓出下旧数字经过 1、2、3 帧分别上移约 9.6、18.6、26.8 像素，最初几帧会交叠。没有原版分列或强制错峰的依据。
- **复查**　调校页的强效选单可切换五种神属性。实战和构造样例见本地 `LocalAssets/work/battle_feedback_p3/{verdicts,density}.png`。六段同时触发暴击和格挡的压力样例中，连击板可能压住部分暴击字，保留原挂点。截图来自隔离 Unity Play Mode，原版依据为脚本与素材，未录制旧客户端运行画面。

### 状态与触发反馈

- 头顶控制与身上持续效果各显示一个原版动画。冰冻和冻伤共用素材，避免重复叠放。其余状态保留获得时的飘字及悬停详情，持续伤害按旧版百分比或 V1 固定值显示。
- 星·不死星（600）的状态 323 在 Flash `BufferConfigXML` 为 `hd=1`，`BufferDescConfigXML.beffect` 为空。原版 `BattleAvatar.addBuff` / `playBuffEffect` 跳过挂件和飘字。单机版在悬停时列出被动，只有 Core 实际压低伤害时才用现有文字通道提示“不死小强”。剩余 1 点生命不是触发条件，斩杀不触发，不调用免死或复活演出。
- `BattleEventV1.TriggeredTechnique` 由结算写入，`BattleV1Compat` 转成回放提示。吸血和星神队伍回血只在实际恢复生命时标记。星神回血复用技能名和绿色回复数字，不叠加第二个技能标题。

---

### 项目内调校与验收

打开 `LocalAssets/asset_hub/index.html` 的「战斗表现调校」。如需重新生成页面和贴图索引，在仓库根目录运行 `python .agents/skills/aoqi-asset-pipeline/scripts/build_asset_hub.py --skip-thumbs`。页面直接使用本机基础包的 HUD、战斗背景和待机图集。HTML 中的精灵、伤害、段数、站位和破盾选项只构造预览样例，不会写入战斗规则。

先从「战斗分层浏览」的 L0 看位置总览，开启轮播，或按层选择镜头、精灵动作与状态、技能特效、飘字、播片、战场界面与结算。只读项用于查位置和触发条件，区域示意不代表实际战报数据或精确时序。L2 可对照脚底线和待机高度检查动作缩放。

本地 Flash 源码 `mmo/battle/avatar/BattleAvatar.as` 的 `getAvatarPos(CENTER)` 使用身体边界中点，`playBuffEffect` 的普通效果取中心，部分特殊效果取顶部。`showAttrBuffEffect` 用 3 帧淡入、25 帧上移或下移 30 像素、10 帧淡出。项目让同批属性箭头在身体中央横排，后续批次出现时将上一批移向边缘。

更新精灵动作图集后，在仓库根目录运行 `python .agents/skills/aoqi-asset-pipeline/scripts/measure_battle_motion.py`，再生成工作台。脚本按原帧和图集的打包比例换算待机参考高，写入 `battle-visual-config.json` 的 `motionHeights`，避免首帧自带文字或光效时压缩身体。序章共用高度的动作沿用原配置。

1. 点击「读取项目配置」，选择 `Assets/_Project/Resources/BattleFeedbackLayout.json`。直接打开页面时使用上次生成总控台时的数据快照。
2. 选中图层，拖动虚线框内的效果，或输入数值。位置按 960 × 540 逻辑像素计算，横向正值朝对手，纵向正值向上。连击与单段伤害相对身体顶边中点，增减益相对身体中心，强弱提示相对脚底。用「按住对比原值」检查差异。
3. 点击「写回项目」。如果浏览器不支持写入，可导出同名 JSON 替换项目文件。浏览器草稿独立保存。Unity 资源刷新后，下一次建立战场时加载配置，已发布版本需要重新打包。
4. 在图鉴试用中复核诺亚普攻和超杀。多目标避让、遮挡、受击动作和镜头震动以 Unity 回放为准。

调校页预览选定的一击。选择 2 连击可看整板入场，选择更高段数可看火焰和数字刷新。单跳金额为示例，实战取各段拆分值。弱效保留脚底提示。同一帧的增减益按目标分组，每行最多三个图标，末行独立居中。以上均为显示规则，计算与奖励不变。

## 4. 顶部出手顺序 UI (`RoundRes` + `BattleTeamRoundQueue`)

- **官方原版位置与结构**（`ui_res.swf` → `mmo.battle.common.RoundRes`，挂在 `960×560` 舞台 `(480, 0)`）：
  - **中央大金牌**：总回合数 (`spRoundNum`)；左右小格为 A/B 队各自小回合数 (`spPlayerRoundNum0/1`)。
  - **对称双队列**（`queue0` 在 `-180`，`queue1` 水平镜像在 `+180`）：
    - 上排待出手队列 (`containerDown`)：按本回合出手顺序排列圆形宠物头像（`STAND_SIZE = 0.6`，最大间距 `25px`，长队列自动压缩）。
    - 下排当前行动聚光槽 (`containerUp` / `posCurrent`)：轮到行动时头像淡出上排、滑落放大至下排（`SPOT_SIZE = 0.8`）带蓝色速度拖尾；额外行动切换为第 2 帧高亮框；阵亡自动移出队列。
- **本地对接**：`Aoqi.Core` 的 `RoundStarted` 事件已携带完整 `RoundSnapshot`（`TeamA` / `TeamB` 出手序），表现层可直接消费，零核心改动。

---

## 5. 官方九宫格精确站位、透视缩放与脚下圆环规范

### 5.1 官方 `SingalLocator_default` 精确舞台坐标（`default.swf` · `960×560` 舞台）

```text
我方 A (t0.p0)：
  上排 (row=0, y=299.5, scale=0.72):  f6=(102.4, 299.5)   f3=(202.4, 299.5)   f0=(302.4, 299.5)
  中排 (row=1, y=377.0, scale=0.81):  f7=(135.0, 377.0)   f4=(239.7, 377.0)   f1=(341.2, 377.0)
  下排 (row=2, y=460.7, scale=0.90):  f8=(165.7, 460.7)   f5=(270.5, 460.7)   f2=(372.1, 460.7)

敌方 B (t1.p0)：
  上排 (row=0, y=299.4, scale=0.72):  f0=(592.0, 300.2)   f3=(696.0, 299.4)   f6=(797.6, 299.4)
  中排 (row=1, y=376.9, scale=0.81):  f1=(625.3, 376.9)   f4=(730.0, 376.9)   f7=(831.5, 376.9)
  下排 (row=2, y=460.4, scale=0.90):  f2=(656.7, 460.4)   f5=(759.8, 460.4)   f8=(862.2, 460.4)
```

- **核心几何特征**：
  1. 整张 3×3 九宫格**精准落在 `bg_default.png` 左右双魔法阵内部**（中心点 `f4` 严丝合缝对齐法阵中心星纹）；
  2. 紧凑行距 `77.5–83.7px`、列距 `100–103px`，中路留出 `285–290px` 宽敞交战区；
  3. 双方统一向右下斜切 `+33~39px/行` 构成平行等距透视，三行缩放 `0.72 / 0.81 / 0.90`（首尾纵深差 25%）。
- **脚下圆环规范**：官方战斗中**完全不绘制脚下脉冲发光圆环**（`SetupBattlefieldCommand` 不调用 `setupDiamond()`，行动与受击也不亮脚下圆环），依靠背景法阵、精灵自带脚底阴影与 `BattleDepthManager` 实时 Y 轴排序呈现干净清爽的战场画面。

---

## 6. 其他战斗手感与视觉抛光清单

| 项 | 官方 Flash 标准 | 本地差距与改造要点 |
|---|---|---|
| **近战疾闪 (`jumpTo`)** | `0.05s` 淡隐至中点 + `0.05s` 淡显落至敌前 `BUTTOM_FRONT`（共 `0.10s`），归位同 | 替换当前 `0.21s` 实心匀速滑行，消除“滑冰感” |
| **闪避/免疫后撤 (`slideBackward`)** | 触发 `miss`/`immunity` 时受击者后滑 `30px`（`0.6s Cubic.easeOut`）再回位 | 当前原地木桩不动；补充后撤滑步 |
| **伤害数字克制分色** | 治疗=绿、**弱效=灰 (`NumberGray`)**、普通=**金黄 (`NumberYellow`)**、强效=**红 (`NumberRed`)**、护盾=蓝白 (`NumberShield`) | 补导 `common_res.swf` 的 `NumberGray` 并按克制分色 |
| **飘字时头顶血条避让** | 弹出数字/Buff/大招名时临时隐藏该精灵头顶血条与气势条 (`setBloodAndPowerLayerVisible(false)`)，旧飘字上推 `70px` 淡出 | 解决血条、气势条、Buff 徽章与跳字叠糊问题 |
| **技能特效与提示精确挂点 (`pos`)** | 按 `SkillConfigXML.@pos` 区分 `5=CENTER` 与 `10=REGISTER_POINT`（脚底）；强效/弱效挂脚底，暴击 `TOP_FRONT`，闪避/格挡 `FRONT`，反击 `BACK` | 不再所有特效一律硬塞 `target.Center` |
| **阵亡演出 (`DeathWing`)** | `0.8s` 淡出同时头顶播 `common_res.swf` 20 帧 `DeathWing` 灵魂之翼动画 | 替换当前 `0.28s` 裸淡出 |
| **满气势光环层次** | 仅在精灵背后 (`bufferLayer2`) 挂一层光环，超杀蓄力前即刻熄灭 | 去除身前糊脸叠加层，与蓄力光爆衔接更利落 |

---

## 7. 实施进度与剩余打磨项

1. **P0（已完成）**：对齐 `SingalLocator_default` 九宫格坐标与透视缩放 + 移除战斗中脚下脉冲发光圆环 + 近战 `jumpTo` 疾闪 + 闪避 `slideBackward` 后撤 + 飘字血条避让 + `NumberGray` 弱效灰字 + `DeathWing` + 官方 `pos` 锚点。
2. **P1（已完成）**：废除全员立绘条幅，落地官方 **T1–T5 五级大招演出**（头顶 `EffectName` + `Effect10002/10003` 蓄力 + 按表黑屏/清场 + 诺亚/洛萨/帝释天/龙炎/黄金圣龙/碎空终结者/星格 7 套原版专属 `battlemovie`）+ 暴击/连击 `RedScreenRes` 红边闪屏与命中震屏 + `bubble` 多段拆伤与 `MultiHitEffectUI` 连击播报。
3. **Stage 3 表现层解耦与体验抛光（大部已完成）**：
   - **已落地**：显式分层 `BattleStageLayers`、按事件组织演出的 `BattleCastPlan`、独立浮动反馈通道 `BattleFeedbackPresenter` + `BattleFeedbackLayout`（配套资产总控台「战斗表现调校」实时拖拽写回 `Resources/BattleFeedbackLayout.json`）、动作高度自适应校准（`measure_battle_motion.py`）、战斗加载样式切换模态窗口（`SceneLoadingOverlay`）、画面设置模态窗口（`DisplaySettingsModal`）与单体首领中央偏下构图（`IsBossEncounter`）。
   - **剩余待做**：官方 `RoundRes` 顶栏出手顺序队列动画完善与正式战斗中进一步收口调试入口。

---

## 8. 战斗表现层解耦架构与正式战场大瘦身规范（路线 B · Stage 3）

针对此前战斗画面“信息到处显示、调试与正式界面混杂、层级靠魔法数字硬写、单文件过重”的问题，确立以下硬性视觉减法原则与 5 模块分离架构：

### 8.1 正式战场视觉“大瘦身”铁律（还原清爽经典奥奇画面）

1. **正式战斗与沙盒调试彻底物理分离**：
   - 正式战斗（大世界野怪/主线任务/Boss 挑战）**默认彻底隐藏底部文字战报黑框与左上角「调试 ▾」按钮**，画面仅保留：顶部官方 `RoundRes`（总回合 + 双方出手队列）、右下角极简播控条、以及鼠标悬停精灵详情卡。
   - 文字战报抽屉、随机种子、单步执行、跳至结算与左上角调试入口**仅在自由沙盒模式开启**（或开发者热键呼出），正式战斗中 0 像素占位。
2. **取消精灵头顶常驻两排 6 格 Buff 汉字徽章**：
   - 像原版 Flash 一样，精灵头顶常驻面板**只保留**：属性标 + 血条 / 护盾条 / 气势条。
   - 持续异常（烧伤/冻伤/中毒/眩晕/睡眠/免疫）仅通过**精灵身上的官方异常循环特效动画**直观呈现，不再在血条上方堆叠两排汉字小方块。
   - 所有属性增减（物攻/魔攻/超攻/减伤/命中等）与剩余回合数统一收归 **鼠标悬停 `UnitTooltipView` 详情卡** 查看；触发瞬间通过不重叠单轨飘字给一次清晰反馈即可。
3. **全屏特写期间一键静默浮动层**：
   - 任何 T3/T4 黑屏清场、T5 专属全屏播片、1.3 英雄开场特写或 1.4 召唤入场特写激活期间，统一一键关闭浮动反馈层与全场精灵头顶条，杜绝任何穿透遮挡。

### 8.2 战斗表现层 5 模块解耦架构

```text
Aoqi.Core（纯战斗数值与只读 BattleEvent[]）
   │
   ▼
1. BattleDirector（纯演出时间线编排器，取代巨型 BattlePlaybackController.Tick）
   将事件流转译为显式有序演出指令：
   OpeningHeroStep → ChargeStep → MovieCutinStep → ApproachStep → ImpactStep → SummonEnterStep → RoundStep
   │
   ├──► 2. BattleStageLayers（显式 7 层渲染栈，彻底消灭散落魔法 sortingOrder）
   │       L0_Background(0) → L1_StageDim(50) → L2_UnitsAndShadows(100..299)
   │       → L3_SkillVfx(300..399) → L4_Feedback(400..499) → L5_FullscreenCutin(500..599) → L6_HudCanvas
   │
   ├──► 3. UnitActorView（极简精灵本体）
   │       只管动作播放、位移动效、身上异常循环特效与极简头顶条（属性标 + 血/盾/气势）；
   │       不再持有常驻 Buff 汉字槽，也不再自行轮询全局播片状态。
   │
   ├──► 4. BattleFeedbackPresenter（独立浮动反馈频道调度器）
   │       严格锚点分区 + 单轨限流上推：
   │       克制字(脚底) / 暴击(前上角) / 格挡·闪避(前缘) / 数字(顶部) / 连击板与状态提示。
   │
   └──► 5. BattleHudView vs BattleDebugOverlay（正式 HUD 与沙盒调试物理分离）
           正式战斗只装载 BattleHudView（RoundRes 顶栏 + 右下播控 + Tooltip）；
           BattleDebugOverlay（文字战报 + 种子/单步/重播）仅沙盒模式挂载。
```

## 9. 战斗结算（BattleResultPresenter / BattleResultView）

- 按 Flash 的 `GainExpPanel.as` 和 `ExpCard.as` 选择页面。胜利且有未满级精灵获得经验时显示六格经验页，仅发放物品时显示物品页，其余胜利显示独立横幅。普通升级切换到第 2 帧卡面，进化先展示原头像，确认后再由 `PetGrowthView` 依次播放翻牌。动态文字读取结算记录，沙盒保留 MVP 和三项操作。
- `ui_panels/battle_gainexp_res.swf` 提供胜利标题（80 帧，25 fps）及经验页和物品页共用的标题（14 帧，25 fps）。`common/battle_pk.swf` 提供失败标题（53 帧，24 fps）。各标题按原舞台锚点播放一次后停在末帧。胜利图集分四页，播放计时从加载完成后开始，下一场准备或退出时释放。
- 在仓库根目录运行 `python3 .agents/skills/aoqi-flash-ui-panel/scripts/compile_battle_result_1to1.py`，由本地 Flash 原包生成 `ExternalData/packs/base/ui/battle/settlement/flash/` 下的 `panels`、`win0–3`、`lose0` 和 `exp0` 七组 PNG 与 JSON。跨机器同步整个目录。仅调整静态部件且原包未变化时，可以加 `--reuse-frames` 复用已导出的标题帧。
