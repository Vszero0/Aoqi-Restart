using System;
using System.Collections.Generic;
using Aoqi.Core;
using UnityEngine;

namespace Aoqi.Runtime
{
    // === SECTION MAP ===
    // BetweenActions / Begin | Tick / Advance | Impact / Pulse / ResolveStrike | Apply
    internal sealed class BattlePlaybackController
    {
        internal static string StatName(Stat stat) => stat switch
        {
            Stat.Hp => "生命", Stat.PAtk or Stat.PAtkFlat => "物攻", Stat.MAtk or Stat.MAtkFlat => "魔攻",
            Stat.PDef or Stat.PDefFlat => "物防", Stat.MDef or Stat.MDefFlat => "魔防",
            Stat.SAtk or Stat.SAtkFlat => "超攻", Stat.SDef or Stat.SDefFlat => "超防", Stat.Speed => "速度",
            Stat.Hit => "命中", Stat.Dodge => "闪避", Stat.Crit => "暴击", Stat.Block => "格挡",
            Stat.DamageReduce => "减伤", Stat.Taunt => "嘲讽", Stat.Burn => "烧伤", Stat.Freeze => "冻伤",
            Stat.Poison => "中毒", Stat.Stun => "眩晕", Stat.Sleep => "睡眠", Stat.Immune => "免疫",
            Stat.AllStats => "全属性", Stat.DamageUp => "伤害", Stat.Vulnerability => "易伤",
            Stat.Confusion => "混乱", Stat.Paralysis => "麻痹", Stat.Counter => "反击", Stat.DeathGuard => "免死",
            Stat.Pain => "痛苦", Stat.Awaken => "觉醒", Stat.Bloodline => "战神血脉", Stat.Drumstick => "鸡腿", Stat.PowerPill => "大力丸",
            Stat.RoastFish => "烤鱼", Stat.Frozen => "冰冻", Stat.Reflect => "反弹", Stat.BossEvade => "首领闪避", Stat.Revival => "复活", Stat.Regen => "再生",
            _ => stat.ToString()
        };

        internal static string StatusText(Status status, bool cultivation)
        {
            var key = status.Key;
            string text = StatName(key);
            if ((key >= Stat.PAtk && key <= Stat.DamageReduce) || key is Stat.AllStats or Stat.DamageUp or Stat.Vulnerability or Stat.Reflect)
                text += (status.Value / 100m).ToString("+0.##;-0.##;0") + "%";
            else if ((key >= Stat.PAtkFlat && key <= Stat.SDefFlat) || key == Stat.Counter) text += status.Value.ToString("+0;-0;0");
            else if (!cultivation && StatusMeta.IsDoT(key)) text += $" 每回合−{status.Value / 100m:0.##}%";
            else if (StatusMeta.IsDoT(key) || key == Stat.Regen)
                text += $" 每回合{(key == Stat.Regen ? "+" : "−")}{Math.Abs((long)status.Value)}";
            else if (key is Stat.Drumstick or Stat.PowerPill) text += "×" + status.Value;
            return status.Turns >= 50 ? text : $"{text}（{status.Turns}回合）";
        }
        readonly BattleStageView stage;
        readonly Action<string> log, sound;
        readonly IReadOnlyList<BattleEvent> events;
        readonly Dictionary<string,string> rolls = new Dictionary<string,string>();
        readonly HashSet<(UnitActorView target, string kind)> impactWords = new();
        readonly List<(UnitActorView target, HitRoll roll)> verdicts = new();
        readonly Dictionary<UnitActorView, HitTotal> totals = new();
        BattleCastPlan plan;
        int strikeIndex, pulseIndex;
        readonly System.Random visualRng = new System.Random(20120427);
        string animationKey, castKey, pendingMovie, skillName;
        float[] hitPulses;
        SkillTimeline timeline;
        float approachStart, jumpPause, returnStart, contact, effectStart, effectDuration;
        bool awaitingContact, composite;
        sealed class HitTotal
        {
            internal int Hp, Shield, ElementBP = 10000;
            internal int Hits, LastHit;
            internal BattleComboView Combo;
            internal int[] HpParts, ShieldParts;
        }
        readonly List<UnitActorView> targets = new List<UnitActorView>();
        UnitActorView actor;
        ActionClip clip, skill;
        int cursor, nextFrame;
        const float ReturnTime = .10f;
        const float ShowcasePause = .34f;
        const float ShowcaseFastPause = .10f;
        const int ShowcaseFastRate = 3;
        float elapsed, windup, intermission;
        bool single, healing, dash, super;
        bool fastForward;
        Vector2 travel;
        // Scripted Prologue Vision showcase: readable beat between actions and skip = fast-play.
        internal bool Showcase { get; set; }
        internal bool Finished { get; private set; }
        internal bool Paused { get; private set; }
        internal IReadOnlyList<BattleEvent> Events => events;
        internal event Action<HeroActivation> HeroSkillActivated;
        internal event Action<int> RoundChanged;
        internal event Action<int, RoundSnapshot?> RoundSnapshotChanged;
        internal event Action<string> ActionActorStarted;
        internal event Action<string> UnitDied;
        internal event Action<Outcome> BattleEnded;
        internal int Cursor => cursor;
        internal int EventCount => events.Count;
        internal int CurrentRound { get; private set; }
        internal string CurrentPhase => Finished ? "已结束" : Paused ? "已暂停" : "运行中";

        internal BattlePlaybackController(BattleInput input, BattleStageView stage, Action<string> log, Action<string> sound)
            : this(BattleEngine.Run(input).Events, input.Rules, input.Catalog, stage, log, sound) { }

        // CultivationV1 path: events are precomputed by the v1 engine and adapted to this contract.
        internal BattlePlaybackController(IReadOnlyList<BattleEvent> events, RuleSet rules, UnitCatalog catalog,
            BattleStageView stage, Action<string> log, Action<string> sound)
        {
            this.stage = stage;
            this.log = log;
            this.sound = sound;
            this.events = events;
            stage.Show((Opening)events[0].Payload, rules, catalog, null);
            cursor = 1;
        }

        internal void Start() => BetweenActions();

        internal void Toggle()
        {
            single = false;
            Paused = !Paused;
        }

        internal void Step()
        {
            single = true;
            Paused = false;
        }

        void BetweenActions()
        {
            rolls.Clear();
            while (cursor < events.Count && events[cursor].Kind != EventKind.ActionStarted)
            {
                var entry = events[cursor++];
                if (entry.Kind == EventKind.RoundStarted)
                {
                    CurrentRound = entry.Round;
                    RoundChanged?.Invoke(CurrentRound);
                    RoundSnapshotChanged?.Invoke(CurrentRound, entry.Payload is RoundSnapshot snap ? snap : (RoundSnapshot?)null);
                    log($"<color=#FFD459>── 第 {entry.Round} 回合 ──</color>");
                }
                else if (entry.Kind == EventKind.BattleEnded) End((Outcome)entry.Payload);
                else Apply(entry);
            }
        }

        void End(Outcome result)
        {
            Finished = true;
            stage.Feedback.ClearFlashes();
            Paused = false;
            clip = null;
            string title = result.Winner == Winner.Draw ? "回合上限 · 平局" : result.Winner + " 队胜利";
            log($"<color=#FFD459>★ {title}</color>");
            BattleEnded?.Invoke(result);
        }

        // Showcase skip button never teleports: it switches the playback into a sustained fast act.
        internal void Fasten()
        {
            if (Finished) return;
            fastForward = true;
        }

        internal void SkipToEnd()
        {
            if (Finished) return;
            FinishAction();
            while (cursor < events.Count)
            {
                var entry = events[cursor++];
                if (entry.Kind == EventKind.RoundStarted) CurrentRound = entry.Round;
                else if (entry.Kind == EventKind.BattleEnded)
                {
                    stage.Settle();
                    RoundChanged?.Invoke(CurrentRound);
                    RoundSnapshotChanged?.Invoke(CurrentRound, null);
                    End((Outcome)entry.Payload);
                    return;
                }
                else if (entry.TargetId != null) stage[entry.TargetId].Apply(entry, animate: false);
            }
        }

        string AttackSound => healing ? (super ? "super_heal" : "heal")
            : super ? "super" : actor.IsMagicNormal ? "hit_magic" : "hit_physical";

        void Begin()
        {
            var cast = events[cursor++];
            actor = stage[cast.SourceId];
            castKey = cast.SkillKey;
            bool counter = castKey == "counter";
            if (!counter) ActionActorStarted?.Invoke(cast.SourceId);
            animationKey = counter ? "normal" : castKey;
            clip = actor.Action(animationKey);
            skill = actor.Skill(animationKey);
            if (counter)
            {
                stage.Word(actor, "counter", "反击", lane: 1);
                log($"<color=#5CE1FF>[{actor.Name}]</color> 触发 <color=#FFB84D>【反击】</color>");
            }
            super = castKey == "super";
            var vc = actor.VisualConfig;
            timeline = super ? vc.SuperTimeline : vc.NormalTimeline;
            hitPulses = super ? vc.SuperHits : vc.NormalHits;
            var info = (Cast)cast.Payload;
            plan = new BattleCastPlan(events, cursor - 1, hitPulses.Length > 1 ? 0 : clip.Timing.ExtraHitFrames.Count);
            strikeIndex = pulseIndex = 0;
            healing = plan.Healing;
            targets.Clear();
            foreach (string id in plan.Targets) targets.Add(stage[id]);
            foreach (var target in targets)
                if (target != actor) target.Highlight(false);
            actor.Highlight(true);
            dash = (timeline == null ? actor.Melee : timeline.Jump > 0) && targets.Count > 0 && targets[0].Team != actor.Team;
            travel = Vector2.zero;
            if (dash)
            {
                var target = targets[0];
                var contactPoint = target.Home - Vector2.right * ((actor.MeleeReach + target.MeleeReach) * actor.Facing);
                // A large attacker would leave the frame if it used a top-row target's feet.
                if (actor.LargeBoss) contactPoint.y = Mathf.Min(contactPoint.y, 1.9f - actor.BodyHeightUnits);
                travel = contactPoint - actor.Home;
            }
            windup = dash && timeline == null ? ReturnTime : 0f;
            approachStart = dash && timeline != null
                ? (float)timeline.Frame(timeline.Jump, clip.Timing.FrameCount) / clip.Timing.Fps : -windup;
            jumpPause = dash && timeline != null ? ReturnTime : 0;
            returnStart = clip.Duration + jumpPause;
            awaitingContact = composite = false;
            elapsed = -windup;
            skillName = info.Name;
            pendingMovie = null;
            if (super)
            {
                actor.ExtinguishFullAnger();
                if (vc.SuperBlackScreen) stage.SetSuperBlackScreen(true);
                if (vc.SuperHideOther) stage.HideOthersForSuper(actor, targets);
                elapsed -= stage.PlaySuperCharge(actor, vc.SuperBlackScreen);
                if (timeline == null || timeline.Hide == 0) pendingMovie = vc.SuperMovie;
            }
            nextFrame = 0;
            rolls.Clear();
            if (!counter)
            {
                string kind = super ? "超杀" : "普攻";
                log($"<color=#5CE1FF>[{actor.Name}]</color> 释放 <color=#FFD459>【{kind}·{info.Name}】</color>");
            }
            while (events[cursor].Kind == EventKind.QiChanged && ((Change)events[cursor].Payload).Reason == ChangeReason.Super)
                Apply(events[cursor++]);
        }

        float FrameTime(int frame)
        {
            float time = (float)frame / clip.Timing.Fps;
            return time > 0 && time >= approachStart ? time + jumpPause : time;
        }

        internal void Tick(float delta, int rate)
        {
            if (Paused || delta <= 0 || float.IsNaN(delta)) return;
            delta = Mathf.Min(delta, .1f) * rate * (fastForward ? ShowcaseFastRate : 1);
            if (Finished) { stage.Tick(delta); return; }
            stage.Feedback.BeginPlaybackFrame(delta);
            // Directed beat between showcase actions: keep the stage alive (idle/fx) while holding
            // the next Begin; fast-forward drains this pause proportionally.
            if (Showcase && intermission > 0f)
            {
                float consumed = Mathf.Min(intermission, delta);
                intermission -= consumed;
                stage.Tick(consumed);
                delta -= consumed;
                if (delta <= 0f) return;
            }
            if (clip == null) Begin();
            // Consume the charge up to the movie boundary before starting the approach.
            if (!string.IsNullOrEmpty(pendingMovie) && elapsed + delta >= -windup)
            {
                delta += elapsed + windup;
                Advance(-windup);
                elapsed -= stage.PlaySuperMovie(pendingMovie, actor.Team);
                pendingMovie = null;
            }
            var timing = clip.Timing;
            int hit = timeline == null ? timing.HitFrame ?? timing.FrameCount / 2
                : timeline.Frame(timeline.Effect, timing.FrameCount);
            float until = elapsed + delta;
            while (nextFrame < timing.FrameCount && FrameTime(nextFrame) <= until)
            {
                int current = nextFrame++;
                Advance(FrameTime(current));
                if (current == 0)
                {
                    if (super) stage.Feedback.SetCutinMuted(false);
                    actor.Play(animationKey, approachStart, jumpPause);
                }
                if (super && (timeline == null || timeline.Hide == 0)
                    && current == (jumpPause > 0 ? Mathf.Max(1, timeline.Frame(timeline.Jump, timing.FrameCount)) : 0))
                    stage.ShowSkillName(actor, skillName);
                if (timeline != null && timeline.Hide > 0 && !string.IsNullOrEmpty(actor.VisualConfig.SuperMovie))
                {
                    int hide = timeline.Frame(timeline.Hide, timing.FrameCount);
                    int show = timeline.Frame(timeline.Show, timing.FrameCount);
                    if (current == hide && stage.PlaySuperMovie(actor.VisualConfig.SuperMovie, actor.Team,
                        (float)(show - hide) / timing.Fps) > 0)
                    {
                        actor.SetCastHidden(true);
                        foreach (var target in targets) target.SetCastHidden(true);
                    }
                    if (current == show)
                    {
                        RestoreCast();
                        if (super) stage.ShowSkillName(actor, skillName);
                    }
                }
                if (timeline == null && hitPulses.Length == 0 && current == (timing.SfxFrame ?? hit))
                    sound(AttackSound);
                if (current == hit) StartEffect();
                else if (!awaitingContact && pulseIndex == 0 && current > hit && strikeIndex < plan.Strikes.Count)
                    foreach (int extra in timing.ExtraHitFrames)
                        if (current == extra) { StartEffect(); break; }
            }
            float endTime = returnStart + (dash || composite ? ReturnTime : 0f);
            Advance(Mathf.Min(until, endTime));
            // Compare the requested time, not the clamped float stored by Advance.
            // Mono can round that stored value just below the end of a dash forever.
            if (until < returnStart + (dash || composite ? ReturnTime : 0f) || awaitingContact || pulseIndex > 0) return;
            while (events[cursor].Kind != EventKind.ActionEnded) Apply(events[cursor++]);
            cursor++;
            FinishAction();
            BetweenActions();
            if (Showcase && !Finished)
                intermission = fastForward ? ShowcaseFastPause : ShowcasePause;
            Paused = single && !Finished;
            single = false;
        }

        void RestoreCast()
        {
            actor?.SetCastHidden(false);
            foreach (var target in targets) target.SetCastHidden(false);
        }

        void FinishAction()
        {
            RestoreCast();
            foreach (var target in totals.Keys) target.PreviewHit(0, 0);
            totals.Clear();
            verdicts.Clear();
            pulseIndex = 0;
            awaitingContact = false;
            foreach (var target in targets)
                if (target != actor) target.Finish(false);
            actor?.Finish(true);
            stage.SetSuperBlackScreen(false);
            stage.RestoreSuperHidden();
            targets.Clear();
            actor = null;
            clip = null;
        }

        void Advance(float time)
        {
            if (awaitingContact && time >= contact)
            {
                awaitingContact = false;
                stage.Tick(contact - elapsed);
                elapsed = contact;
                sound(AttackSound);
                Impact();
            }
            while (pulseIndex > 0)
            {
                float at = effectStart + effectDuration * hitPulses[pulseIndex];
                if (at > time) break;
                stage.Tick(at - elapsed);
                elapsed = at;
                sound(AttackSound);
                Pulse();
            }
            stage.Tick(time - elapsed);
            elapsed = time;
            if (time < -windup) return;
            if (composite && time >= returnStart)
            {
                actor.Move(Vector2.zero);
                actor.SetCastHidden(false);
                actor.SetBlinkAlpha(Mathf.Clamp01((time - returnStart) / ReturnTime));
                return;
            }
            if (!dash) return;
            bool returning = time >= returnStart;
            float p = Mathf.Clamp01((time - (returning ? returnStart : approachStart)) / ReturnTime);
            actor.Move(travel * (returning ? 1f - p : p));
            actor.SetBlinkAlpha(Mathf.Abs(1f - 2f * p));
        }

        void StartEffect()
        {
            var vc = actor.VisualConfig;
            var strike = plan.Strikes[strikeIndex];
            bool atFeet = (super ? vc.SuperPos : vc.NormalPos) == 10;
            if (timeline != null && skill != null && timeline.CastWidth > 0 && strike.Targets.Count > 0)
            {
                // These effects include the attacker. Draw one composite even for area hits.
                float width = timeline.CastWidth;
                var anchor = stage[strike.Targets[0]].Center;
                var offset = timeline.ImpactOffset;
                if (timeline.BeamStart > 0)
                {
                    // The beam ends at the right edge of the source canvas. Extend past the viewport.
                    width = Mathf.Max(width, (stage.ViewHalfWidth + .18f - anchor.x * actor.Facing) / (.5f - offset.x));
                }
                var origin = anchor - new Vector2(offset.x * actor.Facing, offset.y) * width;
                composite = true;
                actor.SetCastHidden(true);
                // Hold the first full-width beam through the two cropped lead-in frames.
                stage.Effect(skill, origin, width, actor.Facing, firstFrame: Mathf.Max(0, timeline.BeamStart - 1));
            }
            else
            {
                foreach (string id in strike.Targets)
                {
                    var target = stage[id];
                    // The packed effects use center pivots even for ground-registered Flash clips.
                    float size = timeline?.EffectSize ?? (super ? 2.72f : 1.64f);
                    var point = atFeet ? target.Feet : target.Center;
                    if (atFeet && skill != null)
                        point.y += (timeline?.GroundLift ?? .40f) * size * skill.SourceHeight / skill.SourceMaxSide;
                    stage.Effect(skill, point, size, actor.Facing);
                }
            }
            effectStart = elapsed;
            effectDuration = skill?.Duration ?? (hitPulses.Length > 1 ? .55f : 0f);
            returnStart = Mathf.Max(returnStart, effectStart + effectDuration);
            contact = effectStart + (hitPulses.Length > 0 ? hitPulses[0] * effectDuration : 0f);
            awaitingContact = contact > elapsed;
            if (!awaitingContact)
            {
                if (timeline != null || hitPulses.Length > 0 || strikeIndex > 0) sound(AttackSound);
                Impact();
            }
        }

        // RaceTypeConfigXML overwrites its defaults from restraint_coefficient.
        // Use the recorded multiplier, never infer damage from the two fighters.
        static string Palette(int bp, Element? source) => bp switch
        {
            <= 8000 => "gray",
            < 12000 => "yellow",
            _ => source switch
            {
                Element.神草 => "grass", Element.神水 => "water", Element.神火 => "fire",
                Element.神暗 => "dark", Element.神光 => "light", _ => "red"
            }
        };

        void ElementWord(UnitActorView target, string palette)
        {
            if (palette == "yellow") return;
            if (palette == "gray") stage.Word(target, "weak", "弱效");
            else stage.Word(target, palette == "red" ? "strong" : "strong_" + palette, "强效");
        }

        void Verdict(UnitActorView target, HitRoll roll)
        {
            if (roll.Immune || !roll.Hit)
            {
                if (roll.Immune) stage.Word(target, "immune", "免疫");
                else stage.Word(target, "dodge", "闪避");
                target.SlideBackward();
                return;
            }
            if (roll.Blocked) stage.Word(target, "block", "格挡");
            if (roll.Critical) stage.Word(target, "crit", "暴击");
        }

        void Impact()
        {
            verdicts.Clear();
            impactWords.Clear();
            rolls.Clear();
            bool critical = false, blocked = false;
            int end = plan.Strikes[strikeIndex].End;
            for (int i = cursor; i < end; i++)
            {
                var entry = events[i];
                if (!plan.IsPrimary(entry)) continue;
                if (entry.Kind == EventKind.HitRolled)
                {
                    var roll = (HitRoll)entry.Payload;
                    critical |= roll.Critical;
                    blocked |= roll.Blocked;
                    verdicts.Add((stage[entry.TargetId], roll));
                    Apply(entry, deferVerdict: true);
                    continue;
                }
                if (entry.Kind == EventKind.DamageResolved)
                {
                    var damage = (Damage)entry.Payload;
                    if (damage.Loss <= 0 && damage.Absorbed <= 0) continue;
                    var total = Total(stage[entry.TargetId]);
                    total.Hp += damage.Loss;
                    if (damage.ElementBP != 10000) total.ElementBP = damage.ElementBP;
                }
                else if (entry.Kind == EventKind.ShieldChanged)
                {
                    var change = (Change)entry.Payload;
                    if (change.After < change.Before) Total(stage[entry.TargetId]).Shield += change.Before - change.After;
                }
            }
            if (blocked) sound("block");
            else if (critical) sound("crit");
            if (totals.Count == 0 && verdicts.Count == 0) { ResolveStrike(); return; }
            if (hitPulses.Length > 1)
                foreach (var total in totals.Values)
                {
                    // One damage budget per hit. A shield must be gone before the first HP loss.
                    total.HpParts = BattleCastPlan.Split(checked(total.Hp + total.Shield), hitPulses.Length, visualRng);
                    total.ShieldParts = new int[hitPulses.Length];
                    for (int i = 0; i < hitPulses.Length && total.Shield > 0; i++)
                    {
                        int absorbed = Math.Min(total.Shield,total.HpParts[i]);
                        total.ShieldParts[i] = absorbed;
                        total.HpParts[i] -= absorbed;
                        total.Shield -= absorbed;
                    }
                    total.Hp = total.Shield = 0;
                    total.LastHit = hitPulses.Length - 1;
                    while (total.LastHit > 0 && total.HpParts[total.LastHit] == 0 && total.ShieldParts[total.LastHit] == 0)
                        total.LastHit--;
                }
            Pulse();
        }

        HitTotal Total(UnitActorView target)
        {
            if (!totals.TryGetValue(target, out var total)) totals.Add(target, total = new HitTotal());
            return total;
        }

        void Pulse()
        {
            bool multi = hitPulses.Length > 1;
            bool last = pulseIndex + 1 >= hitPulses.Length;
            // Each Flash bubble starts fresh clips, including a repeated miss. Do not
            // replay the event itself (combat state, text log and sound are per strike).
            var vc = actor.VisualConfig;
            bool shock = super ? vc.SuperShock : vc.NormalShock;
            foreach (var (target, roll) in verdicts)
            {
                Verdict(target, roll);
                // Flash checks each target on every bubble. The scene accepts only
                // the first request until its lock expires, even on a multi-target crit.
                if (!roll.Hit || roll.Immune) continue;
                if (roll.Critical || shock) stage.Shake(roll.Critical);
                if (roll.Critical) stage.Feedback.FlashRedScreen(plan.Strikes[strikeIndex]);
            }
            foreach (var (target, total) in totals)
            {
                int hp = total.Hp, shield = total.Shield;
                if (multi)
                {
                    hp = total.HpParts[pulseIndex];
                    shield = total.ShieldParts[pulseIndex];
                    total.Hp += hp;
                    total.Shield += shield;
                    target.PreviewHit(last ? 0 : total.Hp, last ? 0 : total.Shield);
                }
                if (hp <= 0 && shield <= 0) continue;
                if (multi) stage.Feedback.FlashRedScreen(total);
                total.Hits++;
                string palette = Palette(total.ElementBP, actor.Template.Element);
                ElementWord(target, palette);
                if (target.Alive) target.Play("hurt");

                if (total.Hits == 2) total.Combo = stage.Feedback.BeginCombo(target);
                // A bubble displays shield first, including a split that also breaks through to HP.
                // Both losses still reach the running totals and the recorded event is committed once.
                if (shield > 0) stage.Number(target, "shield", "-" + shield, Color.cyan, shieldHead: true);
                else ShowDamage(target, hp, palette);
                total.Combo?.Refresh(total.Hits, total.Hp, total.Shield, pulseIndex == total.LastHit);
            }
            if (last) ResolveStrike();
            else pulseIndex++;
        }

        void ResolveStrike()
        {
            // Commit once, in the recorded order. A skip during a combo still sees this
            // entire range at cursor, including paired shield, death and revive events.
            int end = plan.Strikes[strikeIndex++].End;
            while (cursor < end)
            {
                var entry = events[cursor++];
                bool primary = plan.IsPrimary(entry);
                if (primary && entry.Kind == EventKind.HitRolled) continue;
                Apply(entry, shown: primary && totals.Count > 0);
            }
            pulseIndex = 0;
            totals.Clear();
        }

        void ShowDamage(UnitActorView target, int loss, string palette)
        {
            Color tint = palette switch
            {
                "gray" => new Color(.76f, .80f, .86f),
                "yellow" => SandboxWidgets.Gold,
                _ => new Color(1f, .36f, .28f)
            };
            stage.Number(target, palette, "-" + loss, tint);
        }

        void Apply(BattleEvent entry, bool shown = false, bool deferVerdict = false)
        {
            if (entry.Kind == EventKind.HeroSkillActivated)
            {
                var hero = (HeroActivation)entry.Payload;
                HeroSkillActivated?.Invoke(hero);
                log($"<color=#FFD459>★ {hero.Side}队激活英雄技【{hero.Name}】({hero.Faction}×{hero.Count})</color>");
                return;
            }
            if (entry.TargetId == null) return;
            var target = stage[entry.TargetId];
            if (Showcase) target.SuppressControlVfx = true;
            target.Apply(entry, deferHurt: shown);
            void ImpactWord(string kind, string text, int lane = 0)
            {
                if (clip == null || impactWords.Add((target, kind)))
                    stage.Word(target, kind, text, lane);
            }
            switch (entry.Kind)
            {
                case EventKind.TechniqueTriggered:
                    var technique = (Technique)entry.Payload;
                    string name = technique switch
                    {
                        Technique.UndyingStar => "不死小强",
                        Technique.DrainLife => "吸血",
                        Technique.GuardianStarHeal => target.SuperSkill.Name,
                        _ => null
                    };
                    if (name == null) break;
                    // Guardian Star already shows the skill title and the actual green HP gain.
                    if (technique != Technique.GuardianStarHeal)
                        ImpactWord(technique.ToString(), name, lane: 1);
                    log($"<color=#5CE1FF>[{target.Name}]</color> 触发 <color=#FFD459>【{name}】</color>");
                    break;
                case EventKind.PotentialTriggered:
                    string potential = (string)entry.Payload;
                    stage.Word(target, null, potential, lane: 1);
                    log($"<color=#5CE1FF>[{target.Name}]</color> 触发潜能 <color=#FFD459>【{potential}】</color>");
                    break;
                case EventKind.PassiveTriggered:
                    var passive = (PassiveActivation)entry.Payload;
                    log($"<color=#5CE1FF>[{target.Name}]</color> 触发被动 <color=#FFD459>【{passive.Name}】</color>");
                    if (passive.Hook is PassiveHook.OnKill or PassiveHook.OnDamaged or PassiveHook.OnRoundStart)
                        ImpactWord("passive", "潜能爆发", lane: 1);
                    break;
                case EventKind.DotDamageResolved:
                    var dot = (DotDamage)entry.Payload;
                    string dotName = StatName(dot.Kind);
                    stage.StatusWord(target, dot.Kind);
                    if (dot.Loss > 0) stage.Number(target, "red", "-" + dot.Loss, new Color(1, .44f, .36f));
                    sound("hit");
                    log($"<color=#5CE1FF>[{target.Name}]</color> 受到 <color=#FF8844>{dotName} {Math.Min(0, -dot.Loss)}</color>");
                    break;
                case EventKind.ActionSkipped:
                    var control = (Stat)entry.Payload;
                    ActionActorStarted?.Invoke(entry.TargetId);
                    // In the directed showcase the root is an off-screen sequencing device, not a
                    // gameplay status: never show a stun word over the Shadow Emperor.
                    if (Showcase) break;
                    stage.StatusWord(target, control);
                    log($"<color=#5CE1FF>[{target.Name}]</color> 陷入 <color=#C59CFF>{StatName(control)}</color>，无法行动");
                    break;
                case EventKind.StatusBlocked:
                    target.SlideBackward();
                    stage.StatusWord(target, Stat.Immune);
                    log($"<color=#5CE1FF>[{target.Name}]</color> <color=#FFE88A>免疫</color> 了负面状态");
                    break;
                case EventKind.StatusDispelled:
                    var removed = (Status)entry.Payload;
                    if (!StatusMeta.IsNegative(removed.Key, removed.Value))
                    {
                        ImpactWord("dispel", "清除增益", lane: 1);
                        log($"<color=#5CE1FF>[{target.Name}]</color> 增益被 <color=#FFCE66>清除</color>");
                    }
                    else log($"<color=#5CE1FF>[{target.Name}]</color> 负面状态已 <color=#62F28A>净化</color>");
                    break;
                case EventKind.LethalPrevented:
                    string guard = target.IsCultivation && target.ActiveStatuses.ContainsKey(Stat.DeathGuard)
                        ? target.SuperSkill.Name : "不灭意志";
                    stage.Word(target, guard == "不灭意志" ? "undying" : null, guard, lane: 1);
                    sound("heal");
                    log($"<color=#5CE1FF>[{target.Name}]</color> 触发 <color=#FF9E3B>【{guard}】</color>，剩余生命 {target.Hp}");
                    break;
                case EventKind.HitRolled:
                    var roll = (HitRoll)entry.Payload;
                    rolls[entry.TargetId] = (roll.Critical ? "暴击 " : "") + (roll.Blocked ? "格挡 " : "");
                    if (!deferVerdict) Verdict(target, roll);
                    if (roll.Immune)
                        log($"<color=#5CE1FF>[{target.Name}]</color> <color=#FFE88A>免疫</color> 了本次攻击");
                    else if (!roll.Hit)
                        log($"<color=#5CE1FF>[{target.Name}]</color> <color=#A6D4FF>闪避</color>");
                    break;
                case EventKind.DamageResolved:
                    var damage = (Damage)entry.Payload;
                    string prefix = rolls.TryGetValue(entry.TargetId, out string p) ? p : "";
                    if (entry.SkillKey is "reflect" or "counter" && entry.SourceId != actor?.Id)
                    {
                        var source = stage[entry.SourceId];
                        prefix = entry.SkillKey == "reflect" ? "反弹 " : "反击 ";
                        if (impactWords.Add((source, entry.SkillKey))) stage.Word(source, entry.SkillKey, prefix.Trim(), lane: 1);
                    }
                    var palette = Palette(damage.ElementBP, damage.ElementBP >= 12000 && entry.SourceId != null
                        ? stage[entry.SourceId].Template.Element : null);
                    if (!shown && (damage.Loss > 0 || damage.Absorbed > 0))
                    {
                        ElementWord(target, palette);
                        if (damage.Loss > 0) ShowDamage(target, damage.Loss, palette);
                    }
                    string element = palette switch
                    {
                        "red" => "<color=#FFAE42>[强效]</color>",
                        "gray" => "<color=#9EB2C7>[弱效]</color>",
                        "yellow" => "",
                        _ => "<color=#FFAE42>[神强效]</color>"
                    };
                    log($"<color=#5CE1FF>[{target.Name}]</color> 受到 {element}<color=#FF7A52>{prefix}{Math.Min(0, -damage.Loss)}</color>");
                    break;
                case EventKind.Revived:
                case EventKind.HealResolved:
                    var heal = (Change)entry.Payload;
                    int gained = heal.After - heal.Before;
                    if (entry.Kind == EventKind.Revived) ImpactWord("revive", "复活", lane: 1);
                    if (gained > 0) stage.Number(target, "green", "+" + gained, Color.green);
                    log($"<color=#5CE1FF>[{target.Name}]</color> <color=#62F28A>{(entry.Kind == EventKind.Revived ? "复活 +" : "恢复生命 +")}{gained}</color>");
                    break;
                case EventKind.ShieldChanged:
                    var shield = (Change)entry.Payload;
                    int diff = shield.After - shield.Before;
                    if (diff > 0 || (!shown && diff < 0)) stage.Number(target, "shield", $"{diff:+0;-0;0}", Color.cyan, shieldHead: true);
                    log($"<color=#5CE1FF>[{target.Name}]</color> <color=#5EE6FF>护盾 {diff:+0;-0;0}</color>");
                    break;
                case EventKind.QiChanged:
                    var change = (Change)entry.Payload;
                    log($"<color=#5CE1FF>[{target.Name}]</color> <color=#FFE066>气势 {change.Before} → {change.After}</color>");
                    break;
                case EventKind.StatusSet:
                    var statusChange = (StatusChange)entry.Payload;
                    if (statusChange.After.HasValue)
                    {
                        var st = statusChange.After.Value;
                        if (UnitActorView.SpecialKey(st.Key) != null || StatusMeta.IsControl(st.Key) || StatusMeta.IsDoT(st.Key))
                        {
                            // Showcase root status (boss stun) stays invisible to the audience.
                            if (!Showcase)
                            {
                                stage.StatusWord(target, st.Key);
                                log($"<color=#5CE1FF>[{target.Name}]</color> 获得 <color=#FFD459>{StatusText(st, target.IsCultivation)}</color>");
                            }
                            break;
                        }
                        bool up = !StatusMeta.IsNegative(st.Key, st.Value);
                        stage.Buff(target, st.Key, up);
                        log($"<color=#5CE1FF>[{target.Name}]</color> <color={(up ? "#FFB84D" : "#6EC6FF")}>{StatusText(st, target.IsCultivation)}</color>");
                    }
                    break;
                case EventKind.Died:
                    if (Showcase && clip != null) returnStart = Mathf.Max(returnStart, elapsed + UnitActorView.DeathDuration);
                    UnitDied?.Invoke(entry.TargetId);
                    log($"<color=#5CE1FF>[{target.Name}]</color> <color=#FF5A5A>阵亡</color>");
                    break;
            }
        }
    }
}
