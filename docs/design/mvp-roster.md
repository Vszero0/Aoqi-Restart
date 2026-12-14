# 初代五王时代 MVP 名册契约（15 只经典精灵）

`mvp-roster.json` 为 UTF-8 顶层 JSON 数组，收录 **15 只《奥奇传说》初代五王时代（2012–2013）代表精灵**：
- **初代五王（1001–1005）**：诺亚、修尔、帝释天、神盾阿瑞斯、龙炎（覆盖魔法、利爪、射击、肉盾、平衡）。
- **梦之队经典铁三角（1006–1008）**：爱心梦梦（核心治疗/复活）、哆啦梦梦（机械肉盾）、热血梦梦（火系连击利爪）。
- **同期高人气机制代表（1009–1013）**：星格（横排+削气）、洛萨（纵列+格挡）、千鸟丸（风系闪避流）、暗沙（暗系魔法）、武月天（武系减伤嘲讽盾）。
- **经典 Boss（9001–9002）**：黄金圣龙（龙系重盾 Boss）、碎空终结者（机械高爆发射击 Boss）。

> **数值说明**：名称、属性、职业、普攻/超杀名与核心风味均依据 2012–2013 年 4399 / 百田初代资料考据；因早期官方未公开精确伤害系数，面板八维（按满级 100 级、战力 3000–6000 时代量级换算）与技能倍率 `powerBP` 均为 **`[五王时代参考值，可调]`**。每条记录保留 `officialPetId` 字段，后续对接本地素材包时填入百田精灵真实 ID 即可一一映射。

---

## 读取与校验契约（`Aoqi.Data`）

`Aoqi.Data` 暴露 `CatalogReader.Parse(string json)`，底层使用 `Newtonsoft.Json` 严格反序列化：
- 拒绝未知字段、重复键、空根、非法 token 类型（禁止字符串/小数隐式转整数）。
- `id` 为唯一正整数；`officialPetId` 为可空整数（`null` 表示尚未绑定百田官方美术 ID）。
- `element`、`role` 必须与 `battle-rules.md` 中文枚举逐字匹配。
- `baseStats` 必须且仅含 8 个正整数键（`1..100000`）：`hp, pAtk, mAtk, pDef, mDef, sAtk, sDef, speed`。
- `normalSkill`、`superSkill` 含非空 `name`、可选说明 `loreDescription`、以及有序 `effects`（1–8 项）。
- `passive` 为 `0..1` 个 `{ hook, effects }`，v1 仅接受 `battleStart`；无被动写 `[]`。

### 效果原语表（v1，共 7 类）

每项必有 `type` 与 `target`，`condition` 缺省为 `always`（`onHit` 仅允许用于同技能 `damage` 之后的效果）。

| `type` | 允许 `target` | 参数与语义 |
| :--- | :--- | :--- |
| `damage` | `enemy` / `enemyRandom` / `enemyRow` / `enemyCol` | `channel`：`physical` / `magic` / `super`；`powerBP`：`1..30000`；多目标时按选择器序逐个独立抽取四维判定 |
| `heal` | `allyLow` / `allyAll` / `self` | `stat`：`mAtk` / `sAtk`；`powerBP`：`1..30000`；`min(缺血, scale(scale(施法者属性, powerBP), 职业治疗系数))` |
| `modifyQi` | `self` / `allyLow` / `enemy` / `enemyRow` | `amount`：`-100..100` 非零整数（气势点，非 BP） |
| `shield` | `self` / `allyLow` | `powerBP`：`1..10000`；盾值取 `max(旧盾, max(1, scale(最大生命, powerBP)))` |
| `revive` | `allyDead` | `powerBP`：`1..10000`；原格恢复 `max(1, scale(最大生命, powerBP))`，气势 0，不重放 `battleStart` |
| `addBuff` | `self` | `stat`：`pAtk/mAtk/pDef/mDef/sAtk/sDef/hit/dodge/crit/block/damageReduce`；`amountBP`：`1..10000`；`turns`：`1..10`；同属性覆盖刷新 |
| `taunt` | `self` | `turns`：`1..10`；刷新自身嘲讽，不移除其他单位嘲讽 |

- `turns` 计持有者后续完整行动次数；行动末仅递减行动开始前已存在且未被本行动刷新的状态，归零立即移除。
- `1006` 爱心梦梦超杀先 `revive` 再 `heal`，`heal` 目标锁定时机遵循 `battle-rules.md`（施法开始锁定；若希望“复活后立刻奶刚复活者”，可在 M1b 明确配置 `retarget: true`，v1 默认按施法开始锁定保持完全确定性）。

---

## 冒烟测试阵容（Smoke Test）

- **标准 5v5（五王队 vs 经典混编队）**：
  - A 队（物攻阵 `P`）：`[1004 神盾阿瑞斯, 1005 龙炎, 1002 修尔, 1003 帝释天, 1001 诺亚]`（全队速度总和 `1385`）
  - B 队（魔攻阵 `M`）：`[1007 哆啦梦梦, 1010 洛萨, 1009 星格, 1012 暗沙, 1006 爱心梦梦]`（全队速度总和 `1280`）
  - `seed = 1`，零学习力、无天赋 → **A 队先手**，开局 `1004` 与 `1007` 触发 `battleStart` 护盾。
- **Boss 专项测试**：
  - `9001 黄金圣龙` 单挑五王队：验证单边队列耗尽、高盾高防结算与 1004/9001 护盾扣减。
  - `9002 碎空终结者` 对 `1004 神盾阿瑞斯`：验证多段 `damage` 连续扣盾与首段击杀跳过第二段。
  - `1009 星格` & `1010 洛萨`：验证横排 `enemyRow`、纵列 `enemyCol` 及 `onHit` 扣气势。
  - `1001 诺亚`：验证 `enemyRandom` 确定性随机选敌（同 seed 100 次复算一致）。
