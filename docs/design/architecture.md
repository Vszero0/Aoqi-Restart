# 工程边界与交付顺序 v1（战斗核心与表现包）

> [!NOTE]
> 本文档聚焦 `Aoqi.Core` 纯战斗引擎、RNG 与回放指纹规范。大世界场景流转、全量配置文件与 Editor 菜单见 [system-map.md](./system-map.md)；存档 Schema v2、成长进化、发奖与战斗桥接契约见 [save-and-progression.md](./save-and-progression.md)。

目标为 Unity 2022.3.62f2、2D URP、首发 Windows 离线沙盒。`battle-rules.md` 决定裁决，`mvp-roster.md` 决定数据语义，`mvp-roster.json` 决定模板值，`asset-pipeline.md` 决定表现包。本页决定调用次序与依赖。冲突时停止导入，不能由表现层猜测。

## 已有程序集

|程序集|直接项目依赖|职责与禁区|
|---|---|---|
|Aoqi.Core|无，noEngineReferences|值对象、规则、状态、随机流、事件；无 Unity、JSON、文件系统、系统时间或静态可变状态|
|Aoqi.Data|Core|DTO、严格校验、编译为只读模板、表现清单与路径校验；不构造场景对象|
|Aoqi.Runtime|Core、Data、Unity.TextMeshPro|启动、沙盒、资源提供器、事件播放器、UI；不重算战斗|
|Aoqi.Editor|Core、Data、Runtime，仅 Editor|名册检查、包预检、构建拦截、预览工具；玩家运行不得依赖 Editor|
|Aoqi.Tests.EditMode|Core、Data、两个 TestRunner、NUnit，仅 Editor|纯逻辑、数据门面、清单测试；不直接引用 Runtime、Editor 或 JSON 库类型|

- `docs/design/mvp-roster.json` 收录 15 只初代五王时代经典精灵（含 `officialPetId` 映射位，方便本地接入奥奇官方美术音频）。`Packages/manifest.json` 已加入 `com.unity.nuget.newtonsoft-json: 3.2.1`（Unity Editor 聚焦刷新后写入 `packages-lock.json`）。Data 暴露 `CatalogReader.Parse(string)`，公开签名不泄漏 JSON 类型。M1 可先手建模板；测试从项目根读取设计 JSON；后续打包由构建脚本将名册同步进玩家构建只读资源，避免玩家运行时依赖 `docs/`。

## Core 类关系与生命周期

```text
BattleInput ── TeamSpec[2] / RuleSet / UnitCatalog / uint Seed
BattleEngine ── BattleState ── TeamState[2] ── UnitState[1..5]
             ├─ RoundScheduler（快照、失效标记、下一侧）
             ├─ EffectResolver ── TargetSelector / ConditionEvaluator / DamageCalculator
             ├─ BattleRng（独占 uint 状态与抽取次数）
             └─ EventWriter ── BattleEvent[] ── BattleResult
```

- `BattleEngine(BattleInput input)` 深拷贝并校验，禁止持有外部可变集合。`Start()` 仅一次，返回入场事件；`Step()` 推进恰好一次行动并附带该行动触发的轮末、终局事件。轮首在当轮首次 Step 开头发出。未启动或结束后 Step 抛 InvalidOperationException。`Run(input)` 使用新实例串联 Start 与 Step 直到结束，返回结果及完整只读事件快照。
- `UnitState` 存实例 ID、模板引用、cell、hp、qi、shield、按固定键排序的状态（值、剩余次数、应用行动号）。死亡由 hp==0 推导。只有 Core 可改状态；事件存值，不存对象指针。`BattleResult` 含胜方 A/B/Draw、原因、末态、事件、抽取总数。
- **RNG 消耗约定**：常规伤害按目标依次消耗 3 个 `[0,9999]` 随机整数（命中/暴击/格挡）；仅 `enemyRandom`（如诺亚超杀《创世天芒阵》）在锁定目标时额外消耗 1 次随机整数按 `rng.NextInt(candidates.Count)` 选人。`enemyRow / enemyCol`（星格/洛萨）完全确定性，不消耗额外选人 RNG。
- 随机算法 xorshift32，seed=0 映射为 `0x6D2B79F5u`。每抽一次在 unchecked uint 上依次 `state ^= state << 13; state ^= state >> 17; state ^= state << 5;`，返回 `(int)(state % 10000u)`；接受取模微偏差。seed=1 前三次为 369、4689、5461。禁止用随机排序或以字典遍历决定执行顺序。

## 事件与效果

`BattleEvent` 公共头为 `seq:long`（从 0 连续）、`round:int`、`action:int`（全局从 1，开局二者为 0）、`kind`、可空 `sourceId/targetId/skillKey/effectIndex`（索引从 0）。负载用各 kind 的只读记录，不传 Unity 类型。每个变化带 before/after 与原因，不为零变化发重复事件。

1. BattleStarted 携带版本、指纹、seed、双方站位与初始面板、先手。battleStart → 按全局序运行 passive → ShieldChanged。RoundStarted 携带两条快照。
2. ActionStarted 记录技能、状态版本与锁定目标；超杀先 QiChanged。对 `cast` 按数组索引执行：检验目标生命资格 → Condition → Effect。无目标或条件失败发 EffectSkipped，附原因。条件只读本行动上下文，不执行脚本。
3. damage 发 HitRolled（三个抽值、阈值、判定结果），落空停止该段；否则依次 ShieldChanged、DamageResolved（理论值、吸收、实际损失、前后 HP）。致死发 Died（含清除前状态及清零结果），使队列失效，再发击杀气势；未死发受击气势。记录最近一次伤害结果供 onHit 读取，跳过的伤害段也重置此结果。
4. 其他原语发 HealResolved、QiChanged、ShieldChanged、StatusSet 或 Revived。数组执行完发普攻气势，再按状态键处理 StatusTicked/StatusExpired，发 ActionEnded 并检查终局。顺序见战斗契约；轮末无有效项则当次 Step 内收尾。BattleEnded 仅一次。

v1 Hook 仅 battleStart、cast；onHit 是条件而非新一轮派发。Data 将字符串编译为封闭枚举和有界参数，未知项拒绝。Core 按原语类型分派，禁止按模板 ID 分支。未来新增 Hook 必须定义稳定排序与递归上限并升级版本。

回放头保存原始输入、规则版本、名册原始 UTF-8 字节 SHA-256、规则参数快照及其摘要（字段名序数升序、整数十进制、无空白 UTF-8 JSON，数组保序）。摘要由 Data 生成。复算要求指纹一致，逐事件比较并报告首个不同 seq；不一致时只能按已存事件播放。播放器维护独立投影，按 seq 应用一次；快进跳过等待而不跳事件，重播先清投影。动画和音频不得消耗战斗 RNG。

## 资源端口与里程碑

Runtime 定义 `IAssetProvider.LoadAsync(AssetKey key, CancellationToken token)` 返回 `Task<AssetLease>`。键为种类、逻辑 ID、动作、变体；租约含资源、来源、是否占位及幂等 Dispose。按键和包版本合并在途请求，取消只结束本次等待；引用归零后在主线程释放 Unity 对象，切场取消未完成订阅。Data 仅提供清单解析和候选排序。未来本地 Mod 按用户列表末项优先，再标准包，再 ArtPlaceholder；相同包 ID 拒绝。仅覆盖表现，整组解析，不拼接跨包图集；热更只在新战斗生效。

|阶段|交付与验收|
|---|---|
|M1a 纯逻辑|手建 5v5，EditMode 或独立控制台只调用 Core；测试坐标、平速、空位、同轮死亡复活、阈值、盾、50 轮与 RNG 金样|
|M1b 数据|接入名册与全部原语；跑冒烟阵容，Run 与逐步执行事件一致；拒绝重复 ID、越界参数、非法条件和目录穿越；固定输入重复 100 次逐字段相等|
|M2 沙盒|两侧各九格、六阵切换、种子输入、单步、暂停、快进、重播、事件列表；断开 External 仍能看完 5v5，末态逐实例匹配 Core|
|M3 外部表现|接入自制 PNG、帧事件、音频，再接可选 Spine；在 Editor 预览及 Windows 构建分别检查坏图、缺页、取消、静音和回退；同输入事件不变|
