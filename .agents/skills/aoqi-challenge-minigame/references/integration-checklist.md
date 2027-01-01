# 活动接入与依赖巡检

从目标倒推一次可达路线，记录「目标 → 前置动作 → 地图和热区 → 控制器和子页 → 数据、资产、存档 → 返回点」。给每项标记已具备、当前缺口或暂缓。先确认前置可达，再动最终奖励。无需为预览页提前实现所有战斗，也无需为一款玩法先建通用 `IMinigameRunner`。

| 范围 | 先查什么 | 对应流程 |
|---|---|---|
| 入口 | 双向传送、引导直达、WorldLoopHost 分派、离开恢复与点击遮挡 | [世界场景](../../aoqi-world-scene/SKILL.md) |
| 表现 | 原版文件、热区、动态挂件、公共弹窗、舞台与资源路径 | [取证](flash-investigation.md)、[面板](../../aoqi-flash-ui-panel/SKILL.md) |
| 内容 | 项目 ID 与官方 ID、名册覆盖顺序、培养、技能、战斗演出 | [精灵内容](../../aoqi-pet-battle-content/SKILL.md)、[素材](../../aoqi-asset-pipeline/SKILL.md) |
| 进度 | 前置、奖励、条件进化、回图与旧档 | [结算](rewards-and-progression.md)、[验收](acceptance-checklist.md) |

## 只读工具的边界

执行[入口命令](../SKILL.md)。使用 `--root` 可指定另一份项目根目录。三个脚本都支持 `--profile 路径`，默认读[修尔线样例](../examples/xiuer.json)。相对参数按当前工作目录解析。复制样例时先删掉不属于新活动的断言，换成从原版和项目查得的值，不要从被测配置自动生成期望值。

- `assets` 读取 `Configs/<名称>-1to1-layout.json`，适用于 `assetPrefix` 和 `nodes` 字典布局。`layouts` 记录关键节点、集合长度、角色片段及演示。`fullStage` 检查指定节点是否覆盖完整舞台，`demos` 检查帧数和帧率。图片检查限于显式引用与 PNG 文件头。像素、按钮实际绑定、场景挂载及未写入布局的公共资源需另验。
- `config` 仅支持 `FiveKingChainConfig` v1 的试用配置与 `FormationBreak` 关卡。`chain` 相对 `Assets/_Project/Configs`，`expected` 记录活动专属断言。检查编号、门槛、奖励、阵型、槽位、格子与名册映射。试用阵容仅作配置检查。新结构需增加相应检查器，不要伪装成修尔线。
- `dependencies` 合并上述检查，再查 `portals` 双向边、`controllers` 源文件、`units` 与阵容引用的成长、视觉及外部包、`items`、`stars`、`levelEvolutions`。分别用项目 ID 查单位、官方 ID 查培养。这里无法证明 C# 实际引用了指定常量、技能语义正确、存档可用或奖励真的可达。
- 外部文件从 `external_root.txt` 指向的 ExternalData 或仓库默认目录下的 `packs/base` 读取。缺整包时明确显示 `SKIP`，加 `--require-assets` 才能要求包存在。已有包内缺文件即报错。退出码 0 表示已执行的检查通过，非零时按诊断排查。仅检查独立布局时用 assets 入口和只含 `layouts` 的样例。
