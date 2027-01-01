"""Read the five-king configuration and check its roster references."""
import sys

sys.dont_write_bytecode = True
from _common import read, run


def audit_config(ctx):
    """检查 FiveKingChainConfig v1 的关卡、奖励、队伍与名册。"""
    chain = read(ctx.config / ctx.profile["chain"])
    if chain.get("schemaVersion") != 1 or not {"axiuGet", "xiuerTest"} <= chain.keys():
        raise ValueError("仅支持 FiveKingChainConfig v1")
    expected = ctx.profile["expected"]
    trial, test = chain["axiuGet"], chain["xiuerTest"]
    stages = sorted(test["stages"], key=lambda s: s["tabIndex"])
    for key in ("topicId", "smallKingUnitId", "evolvedUnitId", "requiredTrialClears"):
        ctx.check(chain[key] == expected[key], f"{key} 应为 {expected[key]}")
    ctx.check(1 <= chain["requiredTrialClears"] <= len(stages), "通关门槛越界")
    ctx.check([s["formationKey"] for s in stages] == expected["formations"], "关卡数量或阵型顺序")
    ctx.check([s["tabIndex"] for s in stages] == list(range(len(stages))), "tabIndex 缺失或重复")
    ids = [trial["nodeId"]] + [s["nodeId"] for s in stages]
    flags = [trial["claimFlagId"], test["evolveClaimFlagId"]] + ["clear_" + n for n in ids[1:]]
    for label, keys in (("节点", ids), ("奖励标记", flags)):
        ctx.check(all(keys) and len(set(keys)) == len(keys), f"{label}为空或重复")
    ctx.check(trial["kind"] == "TrialDuel" and trial["rewardUnitId"] == chain["smallKingUnitId"]
              and trial["rewardLevel"] == expected["rewardLevel"], "试用配置或领宠奖励异常")

    formations = {f["key"]: f["cells"] for f in read(ctx.config / "cultivation-v1/formations-v1.json")}
    roster = {}
    for path in (ctx.root / "docs/design/mvp-roster.json", ctx.config / "world-roster-overlay.json",
                 ctx.config / "evolution-roster-overlay.json"):
        roster.update({u["id"]: u["officialPetId"] for u in read(path)})
    units = set(ctx.profile.get("units", [])) | {chain["smallKingUnitId"], chain["evolvedUnitId"]}

    def team(label, key, rows, preview=False):
        cells = formations.get(key, [])
        ctx.check(len(set(cells)) == 5 and all(1 <= c <= 9 for c in cells), f"{label} 阵型 {key}")
        slots = [u["slot"] for u in rows]
        ctx.check(rows and len(set(slots)) == len(rows) and all(1 <= i <= 5 for i in slots),
                  f"{label} slot 为空、越界或重复")
        if preview:
            pos = [u["flashPos"] for u in rows]
            ctx.check(len(set(pos)) == len(rows) and all(1 <= i <= 9 for i in pos),
                      f"{label} flashPos 越界或重复")
        for u in rows:
            uid = u["unitId"]
            units.add(uid)
            ctx.check(roster.get(uid) == u["officialPetId"] and u["level"] > 0,
                      f"{label} 单位 {uid} 官方 ID 或等级错误")

    team("TrialDuel A", trial["formationA"], trial["trialTeamA"])
    team("TrialDuel B", trial["formationB"], trial["enemyTeamB"])
    for s in stages:
        node = s["nodeId"]
        ctx.check(s["kind"] == "FormationBreak" and len(s["enemies"]) == expected["teamSize"]
                  and s["requireMatchingPlayerFormation"] == expected["requireMatchingPlayerFormation"],
                  f"{node} 关卡类型、人数或阵型条件")
        ctx.check(s["firstClearGold"] == expected["firstClearGold"], f"{node} 首通奖励")
        team(node, s["formationKey"], s["enemies"], preview=True)
    for uid in sorted(units):
        ctx.check(uid in roster, f"名册缺少单位 {uid}")
    print(f"[config] {chain['topicId']} 破阵 {len(stages)}，门槛 {chain['requiredTrialClears']}，"
          "TrialDuel 仅校验配置")
    return {uid: roster.get(uid) for uid in units}


if __name__ == "__main__":
    sys.exit(run(audit_config))
