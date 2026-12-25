# 《奥奇传说》官方 Flash 战斗演出规范与本地改造蓝图 (`visual-spec.md`)

> **调研基准**：基于官方 Flash 战斗客户端 `battle.swf`（192 个 AS3 源码类）、`library_interfaces.swf`、`battleconfig/battleconfig.swf`（全部 21 份官方 XML，含 18,628 条 `SkillConfigXML` 与 `SkillEmbedEffectXML`）、`default.swf`、`ui_res.swf`、`common_res.swf`、`battle_uniqueskill_effect.swf` 及本地 66 套 `action*.swf` / `effect*.swf` 实测整理。  
> **适用范围**：`Aoqi.Runtime` 战斗表现层（`BattleStageView`、`BattlePlaybackController`、`UnitActorView`、`BattleHudView`、`ExternalAssetProvider`）；**严禁反向修改 `Aoqi.Core` 战斗数值与 RNG 确定性**。

---

## 1. 暴击闪屏、屏幕红边与蓄力动画

| 表现项 | 官方 Flash 原版实现（AS3 实证） | 本地现状 | 改造规范 |
|---|---|---|---|
| **暴击红边闪屏** | `PlayEffectCommand.as` 在 `critical == true` 时触发 `setRedScreen()`，将 `ui_res.swf` 中的 **`mmo.battle.common.RedScreenRes`**（2 帧全屏红色暗角红边）挂至最顶层闪播 1 次 | 缺失 | 解包 `RedScreenRes` 入 `hud_atlas`，暴击及多段连击每段命中时全屏闪播 |
| **暴击/大招震屏** | `CameraController.shockScreen(15, angle)`，`angle = (rand - 0.5) * 180`（随机方向 15px 冲击抖动）；大招按 `SkillConfigXML.@shock == 1` 触发 | 仅固定水平微震 `0.05–0.09` 单位 | 改为随机方向瞬时冲击衰减震屏（暴击与 `shock=1` 超杀触发） |
| **超杀前蓄力光爆** | `UniqueSkillEffectCommand.as` 释放超杀前先暂停动作并熄灭满气势金焰，在施法者体中 (`CENTER`) 播放 `battle_uniqueskill_effect.swf`：<br>• 无黑屏超杀：**`Effect10002`**（16 帧金黄星芒火花爆发）<br>• 黑屏超杀：**`Effect10003`**（14 帧蓝白十字光爆冲击波） | 缺失 | 从官方 CDN 拉取 `battle/battle_uniqueskill_effect.swf` 解包入 `common_vfx_atlas`，按档位在施法者中心播放 |
| **近战蓄力起跳 (`WarmUpCommand`)** | 近战 4 段式：`WarmUpCommand`（原地播 `1 ~ jumpFrame` 蓄力前摇）→ `ApproachCommand`（0.10s 疾闪到敌前）→ `PlayCloseActionCommand`（续播 `jumpFrame+1 ~ 末帧` 挥砍）→ `ReturnCommand`（0.10s 疾闪归位） | 不拆 `jumpFrame`，0.21s 匀速滑行 | 按 `SkillConfigXML.@jump` 拆分前摇与落地挥砍，配合 0.10s 淡隐疾闪移动 |

---

## 2. 官方大招 5 级演出挡位体系（废除全员强制立绘条幅）

官方 Flash **绝不对所有精灵弹出全屏立绘丝带横幅**，而是由 `UniqueSkillEffectCommand` + `ShowSkillNameCommand` + `EmbedCommandMovie` 配合 `SkillConfigXML` / `SkillEmbedEffectXML` 严格分层：

| 档位 | 官方配置条件 | 实际视觉演出流程 | 初代名册真实归属示例 |
|---|---|---|---|
| **全员共性** | 所有超杀 (`uniqueSkill`) | ① 熄灭满气势金焰 → ② 中心播放聚气光爆 (`Effect10002` / `Effect10003`) → ③ 攻击前在施法者**头顶 (`TOP`)** 弹出 `effect200*.swf` 自带的 **`EffectName{skillId}`**（3 帧淡入 → 16 帧停留 → 10 帧淡出，同时临时隐藏血条/气势条防遮挡） | 全部精灵均内置 `EffectName200xxx`（已打包为 `super_name.png`） |
| **T1 · 基础超杀** | `action="3"`, `black="0"`, `hideother="0"` | 复用普攻第 3 帧动作 + `Effect10002` 金黄聚气 + **头顶大招名** + 超杀特效（部分 `shock="1"` 带震屏） | 小爆、小酷、小蓝、粉嘟嘟系、一叶兽系、小土猪系、爱心梦梦、热血梦梦、星格等（36 只） |
| **T2 · 独立动作超杀** | `action="4"`, `black="0"`, `hideother="0"` | **独立第 4 帧专属超杀动作** + `Effect10002` 聚气 + 头顶大招名 + 震屏 (`shock="1"`) | 爆爆、爆爆龙、酷拉、蓝蓝、蓝蓝露、**修尔 (512)**、千鸟丸 (381)、暗沙 (309)、武月天 (366) |
| **T3 · 周围黑屏超杀** | `black="1"`, `hideother="0"` | `movieLayerBelow` 全屏黑色幕布 (`alpha=0.8`) 压暗背景 + 黑屏专属 **`Effect10003` 蓝白光爆** + 独立第 4 帧动作 + 头顶大招名 + 震屏 | **神盾阿瑞斯 (1013)**、**哆啦梦梦 (192)** |
| **T4 · 黑屏清场特写** | `black="1"`, `hideother="1"` | 在 T3 基础上隐藏场上除施法者与目标外的**全部其他精灵**及地面层，纯黑舞台单挑特写（经典初代 `pid ≤ 1100` 全服仅此 1 例） | **龙炎 (739)**（同时含 T5 专属播片） |
| **T5 · 顶级专属全屏播片** | `SkillEmbedEffectXML` 配置 `type="0"` `battlemovie/battlemovie200{pid}.swf`（在 `ssnc` 或 `bac` 时机插入） | `movieLayerAbove` 播放 22–26 帧官方手绘矢量全屏播片（敌方自动水平镜像 `scaleX=-1`），播完后衔接头顶大招名与超杀特效 | **官方原版 6+1 只**：**诺亚 (496)**、`26f`；**帝释天 (714)**、`26f`；**龙炎 (739)**、`22f`；**黄金圣龙 (551)**、`26f`；**碎空终结者 (471)**、`26f`；**洛萨 (316)**、`26f`；（*星格 `76`* 挂在 `210076`、`26f`） |

---

## 3. 多段连击特效与播报 (`BattleMultiHitEffectUI`)

官方多段连击完全由表现层特效 SWF 驱动，**不改变 `Aoqi.Core` 的单次伤害结算值**：

1. **多段拆分 (`EffectSplitData`)**：读取 `effect100*.swf` / `effect200*.swf` 中全部 `bubble` 帧标签数量 $N$，将总血量/护盾伤害按 $\pm 15\%$ 微随机抖动拆分为 $N$ 段依次跳字与扣血（视觉表现用独立 UI 随机数，绝不消耗 `BattleRng`）。
2. **每段闪红边**：`totalHitNum > 1` 时每段受击均触发 `RedScreenRes` 红边闪屏 + 受击者重播 `hurt`。
3. **第 2 段起弹出连击板 (`MultiHitEffectUIRes`)**：
   - 资源来源：`ui_res.swf`（`MultiHitEffectUIRes` / `CurHitNumRes` / `HitNum0–9`）+ `battle/digit/damage_{health,shield}.swf`。
   - 结构：`连击!` 火焰动态字 + 递增连击数 `2 → 3 → ...` + 下方实时累加的**总血量伤害**与**总护盾伤害**。
   - 动效：入场 1 帧水平模糊放大 (`scale=1.5`) → 3 帧弹回 (`scale=1`) → 末段后停留 2 秒 → 左移 20px 淡出。
4. **当前名册已验证的多段原生技能（9 个）**：
   - 普攻多段：热血梦梦 (3 连)、诺亚 (3 连)、修尔 (3 连)、黄金圣龙 (4 连)
   - 超杀多段：酷拉兽 (2 连)、修尔 (3 连)、武月天 (5 连)、千鸟丸 (5 连)、**诺亚 (6 连：帧 1/4/9/13/16/22)**

---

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

## 7. 推荐分期落地节奏

1. **P0（构图与基础手感脱胎换骨）**：对齐 `SingalLocator_default` 九宫格坐标与 `0.72/0.81/0.90` 透视缩放 + 移除战斗中脚下脉冲发光圆环 + 近战 `jumpTo` 疾闪 + 闪避 `slideBackward` 后撤 + 飘字血条避让 + `NumberGray` 弱效灰字 + `DeathWing` + 官方 `pos` 锚点。
2. **P1（大招分层 + 暴击/蓄力/连击核心爽感）**：废除全员立绘条幅，落地官方 **T1–T5 五级大招演出**（头顶 `EffectName` + `Effect10002/10003` 蓄力 + 按表黑屏/清场 + 诺亚等 7 套原版专属 `battlemovie` 播片）+ 暴击/连击 `RedScreenRes` 红边闪屏与随机角震屏 + `bubble` 多段拆伤与 `MultiHitEffectUI` 连击播报。
3. **P2（官方顶栏出手顺序 UI）**：基于 `ui_res.swf` `RoundRes` 升级战斗顶栏，直连 `Aoqi.Core` `RoundSnapshot` 展示实时双方出手队列。
