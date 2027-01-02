using System;
using System.Linq;
using Aoqi.Core;

namespace Aoqi.Data
{
    // The legacy roster also drives the scripted prologue. Project the classic kits once
    // for both V1 combat and tooltips, without altering legacy replay inputs or save IDs.
    public static class ClassicSkillBook
    {
        public static Skill Describe(UnitTemplate unit, bool super)
        {
            if (unit == null) return null;
            var s = Resolve(unit, super);
            return new Skill(s.Id, s.Effects, s.Description);
        }

        public static SkillV1 FromEffects(Skill skill)
        {
            var primary = skill.Effects.FirstOrDefault(e => e.Type is Primitive.Damage or Primitive.Heal)
                ?? skill.Effects[0];
            return new SkillV1
            {
                Id = skill.Name, Description = skill.LoreDescription, Target = primary.Target,
                Channel = primary.Type == Primitive.Heal
                    ? primary.Stat == Stat.SAtk ? Channel.Super : Channel.Magic
                    : primary.Channel,
                PowerBp = primary.Type is Primitive.Damage or Primitive.Heal ? primary.Value : 0,
                Effects = skill.Effects.ToArray()
            };
        }

        public static SkillV1 Resolve(UnitTemplate unit, bool super)
        {
            var old = super ? unit.SuperSkill : unit.NormalSkill;
            int id = unit.OfficialPetId ?? 0;
            var channel = super ? Channel.Super : unit.Role is Role.魔法 or Role.治疗 ? Channel.Magic : Channel.Physical;
            var baseAttack = new Effect(Primitive.Damage, Target.Enemy, 10000, channel);
            SkillV1 Make(string text, Technique rule = Technique.None, int value = 0,
                string name = null, Target target = Target.Enemy, int power = 10000, Effect follow = null)
            {
                var first = target == Target.AllyLow
                    ? new Effect(Primitive.Heal, target, power, stat: Stat.SAtk)
                    : target == Target.Enemy && power == 10000 ? baseAttack : new Effect(Primitive.Damage, target, power, channel);
                return new SkillV1
                {
                    Id = name ?? old.Name, Description = text, Target = target, Channel = channel,
                    Technique = rule, Parameter = value, PowerBp = power,
                    Effects = follow == null ? new[] { first } : new[] { first, follow }
                };
            }
            SkillV1 Strike(string name = null) => Make(channel == Channel.Magic ? "魔法攻击一名敌人。" :
                super ? "对一名敌人发动超杀。" : "物理攻击一名敌人。", name:name);
            SkillV1 Boost(Stat stat, int amount, string text, string name = null, Target target = Target.Enemy) =>
                Make(text, name:name, target:target, follow:new Effect(Primitive.AddBuff, Target.Self, amount, stat:stat, turns:2));
            SkillV1 Dot(Stat stat, int amount, string text) => Make(text,
                follow:new Effect(Primitive.InflictStatus,Target.Enemy,amount,stat:stat,turns:2,condition:Condition.OnHit));
            SkillV1 Boss(int bp) => Make($"对首领额外造成 {bp/100}% 伤害。", Technique.BossSlayer,bp);

            // Keys below are always RaceId, never save UnitId. Values in BP unless otherwise noted.
            switch (id)
            {
                // Challenge kits retain the authored channels, targets, coefficients and follow-up effects.
                case 511: case 597: case 617: case 620:
                case 804: case 819: case 834: case 841:
                case 867: case 898: case 911: case 920:
                case 1117: case 1123: case 1155: case 1184: case 1203: case 1236:
                case 1243: case 1248: case 1288: case 1297: case 1315:
                    var skill = FromEffects(old);
                    (skill.Technique, skill.Parameter) = (id, super) switch
                    {
                        (511, false) => (Technique.HuntClaws, 0),
                        (804, false) => (Technique.Repair, 0),
                        (819, true) or (1184, false) => (Technique.LastStand, 0),
                        (1123, false) => (Technique.WaterCrit, 0),
                        (1155, false) => (Technique.Insight, 0),
                        (1155, true) => (Technique.SlayerBurst, 7000),
                        (1203, true) => (Technique.Execute, 5000),
                        (1236, false) => (Technique.Confuse, 5000),
                        (1236, true) => (Technique.Frost, 0),
                        (1243, true) => (Technique.Stun, 8000),
                        _ => (Technique.None, 0)
                    };
                    return skill;
                case 495: return super ? Make("随机攻击一名存活的敌人。",target:Target.EnemyRandom)
                    : Boost(Stat.MAtk,2000,"高几率提高自身魔攻。");
                case 496: return super ? Make("随机攻击一名存活的敌人。",target:Target.EnemyRandom)
                    : Make("每轮魔攻和命中各提高10%，最多叠加3次。",Technique.Insight);
                case 512: return super ? Make("70%几率增伤35%，否则使对手陷入痛苦。",Technique.Despair)
                    : Make("敌阵每有一名利爪，自身物攻提高。",Technique.HuntClaws);
                case 713: return super ? Strike()
                    : Make("领悟目标的增益效果并加给自己。",Technique.Learn);
                case 714: return super ? Make("本次攻击超攻增加1000点。",Technique.SuperFocus,1000)
                    : Make("领悟目标的增益效果并加给自己。",Technique.Learn);
                case 738: return super ? Make("进入炎灭火舞状态，减伤50%并将受损血量转为自身物攻。",Technique.Bloodline)
                    : Make("吸收目标物攻和物防各20%，可累积。",Technique.DrainPair,2000);
                case 856: return super ? Make("吃货状态下释放叶旋，强化自身防御。", Technique.ConvertGuard)
                    : Make("每轮进入吃货状态，按等级小幅提升物防和魔防，最多4层。", Technique.Feast, 500);
                case 1013: return super ? Make("根据鸡腿数，把部分物攻和超攻转为物防和超防。",Technique.ConvertGuard)
                    : Make("每轮吃一个鸡腿，提高物防和魔防，最多4个。",Technique.Feast);
                case 1014: return super ? Make("根据大力丸数，把部分物防和超防转为物攻和超攻，并80%几率使对手眩晕。",Technique.ConvertAttack,8000)
                    : Make("每轮吃一个大力丸，提高物攻和超攻，最多4个。",Technique.PowerPill);
                case 739: return super ? Make("进入战神血脉，减伤50%，损失生命转为物攻。",Technique.Bloodline)
                    : Make("吸收目标物攻和物防各35%，可累积。",Technique.DrainPair,3500);
                case 198: return super ? Make("治疗生命比例最低的队友，并给予吸伤护盾。",
                    target:Target.AllyLow, power:6500, follow:new Effect(Primitive.Shield,Target.AllyLow,2000)) : Strike();
                case 192: return super ? Make("获得减伤并恢复自身部分生命。",Technique.Repair) : Strike();
                case 193: return super ? Make("获得热血战魂，濒死时以1点生命挺住并提高物攻。",Technique.LastStand,name:"热血战魂")
                    : Strike("飞火流星");
                case 76: return super ? Make("攻击目标所在横排的全部敌人。",name:"霹雳天冲",target:Target.EnemyRow,power:12000)
                    : Strike("碎空");
                case 316: return super ? Make("提升自身物攻和格挡率，攻击单个敌人。",Technique.Riposte,name:"地动星沉")
                    : Make("自身生命低于一半时必定暴击。",Technique.WoundedCrit,name:"地裂");
                case 381: return super ? Strike("疾风影刃") : Make("有几率一击击倒普通敌人。",Technique.Execute,1000,"飞羽瞬杀");
                case 309: return super ? Boost(Stat.MAtk,4000,"提高自身魔攻。")
                    : Make("对水系精灵必定暴击。",Technique.WaterCrit);
                case 365: return super ? Make("高几率反弹所受直接伤害的两倍。",Technique.Reflect,20000) : Strike("正形拳");
                case 366: return super ? Make("反弹所受直接伤害的两倍。",Technique.Reflect,20000) : Strike("正形神拳");
                case 252: case 253: case 254:
                    return super ? Strike() : Boost(Stat.Crit, id == 254 ? 3000 : id == 253 ? 2500 : 2000, "魔攻攻击对手，提升自身暴击率。");
                case 337: case 338: case 339:
                    return super ? Strike() : id == 337 ? Strike() : Boost(Stat.PAtk, id == 339 ? 2000 : 1500, "有几率提升自身物攻。");
                case 976: return super ? Boost(Stat.Crit, 3000, "提升自身暴击率30%。") : Strike();
                case 977: return super ? Boost(Stat.Crit, 3000, "提升自身暴击率30%。") : Boost(Stat.PAtk, 2000, "较高概率提升自身物攻20%。");
                case 551: return super ? Make("大幅提高物防或魔防。",Technique.SacredGuard)
                    : Make("攻击时无视目标的防御。",Technique.PierceArmor);
                case 471: return super ? Make("高几率增加40%伤害。",Technique.SlayerBurst,7000,"碎空灭绝波")
                    : Make("每轮提高自身物攻和暴击率，可叠加。",Technique.Escalate,name:"强磁领域");
                case >= 1 and <= 9:
                    if (!super) return Strike();
                    int tier = (id-1)%3;
                    int dot = 500 + tier*250;
                    return id <= 3 ? Dot(Stat.Burn,dot,"命中后灼烧目标，持续2轮。")
                        : id <= 6 ? Dot(Stat.Poison,dot,"命中后令目标中毒，持续2轮。")
                        : Dot(Stat.Freeze,dot,"命中后造成冻伤，持续2轮。");
                case 10: case 11: case 12:
                    if (!super || id == 10) return Strike();
                    return Dot(Stat.Poison,id==11 ? 500 : 750,"毒叶攻击一名敌人，命中后使其中毒。");
                case 170: case >= 13 and <= 15: case >= 53 and <= 55:
                    return super ? Boost(Stat.Block,3000,"格挡率提高30%。") : Strike();
                case >= 16 and <= 18: case >= 25 and <= 30: case >= 34 and <= 36:
                case >= 110 and <= 112: case >= 137 and <= 139: case 191: case 700: case 701:
                    return Strike();
                case >= 56 and <= 58: return super ? Boost(Stat.PAtk,4000,"物攻提高40%。") : Strike();
                case >= 71 and <= 73: return super ? Boost(Stat.MAtk,4000,"治疗重伤队友，自身魔攻提高40%。",target:Target.AllyLow) : Strike();
                case >= 77 and <= 79: return !super ? Strike() : id==77 ? Make("冰冻目标一回合。",Technique.Frost)
                    : Dot(Stat.Freeze,id==79 ? 1000 : 750,"令对手受到冻伤。");
                case 89: return super ? Make("攻击全部敌人。",target:Target.EnemyAll,power:10000) : Strike();
                case >= 104 and <= 106: return super ? Make("优先攻击对位敌人身后紧邻的一名精灵。",target:Target.EnemyBehind) : Strike();
                case >= 116 and <= 118: return super ? Boost(Stat.PDef,4000,"物防提高40%。") : Strike();
                case >= 119 and <= 121: return super ? Boost(Stat.Dodge,2000,"闪避率提高20%。") : Strike();
                case >= 128 and <= 130:
                    int chance = 2000 << (id-128);
                    return super ? Make($"{chance/100}%几率使目标眩晕。",Technique.Stun,chance) : Strike();
                case >= 146 and <= 148: return super ? Make("减免伤害，并反弹受到的直接伤害。",Technique.Reflect,10000) : Strike();
                case >= 202 and <= 204:
                    int loss = id==202 ? 100 : id==203 ? 300 : 600;
                    return super ? Strike() : Make($"50%几率降低对手{loss}点物防。",Technique.BreakArmor,loss);
                case 208: return super ? Make("降低目标30%物防。",follow:new Effect(Primitive.InflictStatus,
                    Target.Enemy,-3000,stat:Stat.PDef,turns:2,condition:Condition.OnHit)) : Strike();
                case 215: return super ? Make("提高攻击力，使目标受到的伤害增加。",Technique.Curse)
                    : Make("进入狂暴状态。",Technique.Rage);
                case >= 237 and <= 239: return super ? Make("根据目标实际失去的生命回复自身。",Technique.DrainLife,5000) : Strike();
                case 373: case 374: return super ? Make("有几率迷惑目标，使其攻击队友。",Technique.Confuse,id==373?4000:7000) : Strike();
                case 377: case 378: return super ? Make("有几率恢复100点气势。",Technique.Recharge,id==377?3000:6000) : Strike();
                case 401: return super ? Make("60%几率必暴，否则伤害减半并使敌人沉睡。",Technique.Nightmare)
                    : Make("高几率提高物攻。",Technique.NightBlade);
                case 416: return super ? Make("觉醒后减伤60%，物攻提高60%，超攻提高40%。",Technique.AwakenedGuard)
                    : Make("40%几率觉醒，己方至少两只伊莫时必然觉醒。",Technique.Awaken);
                case >= 513 and <= 515: return super ? Make("50%几率麻痹目标。",Technique.Paralyze,5000)
                    : Make("己方射击职业超过一名时提高暴击率。",Technique.Archer);
                case >= 587 and <= 589: return !super ? Make(id==589 ? "高几率降低目标魔防和格挡率，星力提高时最多降低80%格挡率。"
                        : "高几率降低目标魔防和格挡率。",Technique.DragonChill,id==589 ? 8000 : 3000)
                    : id==587 ? Strike() : Make("高几率大幅提高伤害。",Technique.DragonBurst,id==589 ? 8000 : 7000);
                case 598: case 599: case 600:
                    return super ? Make(old.LoreDescription,Technique.GuardianStarHeal,3000)
                        : Make(old.LoreDescription,id==600 ? Technique.UndyingStar : Technique.None);
                case 604: case 605: return super ? Make("治疗重伤队友，星神精灵获得双倍治疗。",Technique.HealStars,
                    target:Target.AllyLow,power:7000) : Strike();
                case 750: return super ? Make("等概率使对方三攻或三防归零。",Technique.Verdict)
                    : Make("等概率提升魔攻或暴击率。",Technique.Judgement);
                case 901: case 902: return super ? Boost(Stat.MAtk,10000,"魔攻提高100%。") : Strike();
                case 903: case 904: return Make(super ? "依据自身等级吸收对手物攻，最高5000点。" : "吸收对手1000点物攻。",
                    Technique.StealAttack,super ? 5000 : 1000);
                case 954: return super ? Strike() : Boss(2000);
                case 955: return super ? Make("攻击首领必定暴击，最多3次。",Technique.BossCrit) : Boss(2000);
                case 956: return super ? Make("对首领伤害提高200%，限1次。",Technique.BossBurst,20000)
                    : Make("必定格挡首领的攻击，最多2次。",Technique.BossBlock);
                case 957: return super ? Make("将首领变成烤鱼，无法行动一回合，限1次。",Technique.BossTransform) : Boss(2000);
                case 962: case 963: return super ? Make("对首领伤害提高80%，最多3次。",Technique.BossBurst,8000)
                    : Make("对首领增伤50%，每轮降低首领30%闪避，最多80%。",Technique.BossEvasionDown);
                case 964: return super ? Make("有99%几率闪避首领的一次攻击，限1次。",Technique.BossEvade) : Boss(2000);
                case 965: return super ? Make("使首领受到的伤害提高50%，最多3次。",Technique.ExposeBoss) : Boss(2000);
                case 978: return super ? Make("命中率提高30%，对首领增伤70%，最多3次。",Technique.AccurateShot) : Boss(3000);
                case 990: return super ? Make("暴击率提高40%，本次攻击不可格挡。",Technique.PiercingShot) : Strike();
                case 1052: case 1053: return super ? Make("提高伤害和暴击率各50%，最多3次。",Technique.CannonBurst)
                    : Make("每轮对首领的暴击率提高20%，最多60%。",Technique.CannonCharge);
                case 1007: case 1008: return super ? Boss(8000)
                    : Make("每轮对首领的伤害提高25%，最多75%。",Technique.BladeCharge);
                default: return FromEffects(old);
            }
        }
    }
}
