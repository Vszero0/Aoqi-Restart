using System;
using System.Collections.Generic;
using Aoqi.Core;
using UnityEngine;

namespace Aoqi.Runtime
{
    // === SECTION MAP ===
    // BetweenActions / Begin | Tick / Advance | Impact / ScheduleHits | Apply
    internal sealed class BattlePlaybackController
    {
        static readonly string[] StatNames = { "生命", "物攻", "魔攻", "物防", "魔防", "超攻", "超防", "速度", "命中", "闪避", "暴击", "格挡", "减伤", "嘲讽", "烧伤", "冻伤", "中毒", "控制", "睡眠", "免疫" };
        internal static string StatName(Stat stat) => StatNames[(int)stat];
        readonly BattleStageView stage;
        readonly Action<string> log, sound;
        readonly IReadOnlyList<BattleEvent> events;
        readonly Dictionary<string,string> rolls = new Dictionary<string,string>();
        readonly Dictionary<string,int> buffCount = new Dictionary<string,int>();
        readonly HashSet<(UnitActorView target, string kind)> impactWords = new();
        readonly Queue<int> impacts = new Queue<int>();
        readonly System.Random visualRng = new System.Random(20120427);
        string animationKey, castKey, pendingMovie, skillName;
        float[] hitPulses;
        SkillTimeline timeline;
        float lastPulse, approachStart, returnStart, contact;
        bool awaitingContact, composite;
        readonly List<BattleEvent> pendingDeaths = new();
        sealed class HitTotal
        {
            internal int Hp, Shield;
            internal int[] HpParts, ShieldParts;
            internal string Palette;
            internal Color Tint;
            internal float Scale;
        }
        readonly List<UnitActorView> targets = new List<UnitActorView>();
        UnitActorView actor;
        ActionClip clip, skill;
        int cursor, nextFrame;
        const float ReturnTime = .10f;
        const float ShowcasePause = .34f;
        const float ShowcaseFastPause = .10f;
        const int ShowcaseFastRate = 3;
        float elapsed, hold, windup, intermission;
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
            ActionActorStarted?.Invoke(cast.SourceId);
            castKey = cast.SkillKey;
            bool counter = castKey == "counter";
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
            targets.Clear();
            foreach (var group in info.TargetsByEffect)
                foreach (string id in group)
                    if (!targets.Contains(stage[id])) targets.Add(stage[id]);
            if (targets.Exists(target => target.Team != actor.Team))
                targets.RemoveAll(target => target.Team == actor.Team);
            foreach (var target in targets)
                if (target != actor) target.Highlight(false);
            actor.Highlight(true);
            dash = (timeline == null ? actor.Melee : timeline.Jump > 0) && targets.Count > 0 && targets[0].Team != actor.Team;
            travel = dash ? targets[0].Home - actor.Home - Vector2.right * (.75f * actor.Facing) : Vector2.zero;
            windup = dash && timeline == null ? ReturnTime : 0f;
            approachStart = dash && timeline != null
                ? (float)timeline.Frame(timeline.Jump, clip.Timing.FrameCount) / clip.Timing.Fps : -windup;
            returnStart = clip.Duration;
            awaitingContact = composite = false;
            elapsed = -windup;
            lastPulse = 0;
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
            healing = false;
            rolls.Clear();
            buffCount.Clear();
            impacts.Clear();
            if (!counter)
            {
                string kind = super ? "超杀" : "普攻";
                log($"<color=#5CE1FF>[{actor.Name}]</color> 释放 <color=#FFD459>【{kind}·{info.Name}】</color>");
            }
            int? lastEffect = null;
            for (int index = cursor; events[index].Kind != EventKind.ActionEnded; index++)
            {
                var entry = events[index];
                if (!counter && entry.SkillKey == castKey && (entry.Kind == EventKind.HealResolved || entry.Kind == EventKind.Revived)) healing = true;
                // A bubble timeline covers the whole skill. Extra frames only split real damage groups.
                if (hitPulses.Length > 1 || entry.Kind != EventKind.HitRolled || entry.SourceId != cast.SourceId
                    || entry.SkillKey != castKey || entry.EffectIndex == lastEffect) continue;
                if (lastEffect.HasValue && impacts.Count < clip.Timing.ExtraHitFrames.Count) impacts.Enqueue(index);
                lastEffect = entry.EffectIndex;
            }
            while (events[cursor].Kind == EventKind.QiChanged && ((Change)events[cursor].Payload).Reason == ChangeReason.Super)
                Apply(events[cursor++]);
        }

        internal void Tick(float delta, int rate)
        {
            if (Paused || delta <= 0 || float.IsNaN(delta)) return;
            if (hold > 0)
            {
                float frozen = Mathf.Min(hold, delta);
                hold -= frozen;
                delta -= frozen;
                if (delta <= 0) return;
            }
            delta = Mathf.Min(delta, .1f) * rate * (fastForward ? ShowcaseFastRate : 1);
            if (Finished) { stage.Tick(delta); return; }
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
            while (nextFrame < timing.FrameCount && (float)nextFrame / timing.Fps <= until)
            {
                int current = nextFrame++;
                Advance((float)current / timing.Fps);
                if (current == 0)
                {
                    if (super && (timeline == null || timeline.Hide == 0)) stage.ShowSkillName(actor, skillName);
                    actor.Play(animationKey);
                }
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
                    if (current == show) RestoreCast();
                }
                if (timeline == null && !dash && current == Mathf.Max(0, hit - 2))
                    foreach (var target in targets)
                        stage.Bolt(actor.Center, target.Center, (float)(hit - current) / timing.Fps, healing);
                if (timeline == null && current == (timing.SfxFrame ?? hit))
                    sound(AttackSound);
                if (current == hit) StartEffect();
                else if (!awaitingContact && current > hit && events[cursor].Kind != EventKind.ActionEnded)
                    foreach (int extra in timing.ExtraHitFrames)
                        if (current == extra) { sound(AttackSound); StartEffect(); break; }
                if (hold > 0) return;
            }
            // Impact can extend this action past both the clip and the return dash in this very tick.
            float endTime = Mathf.Max(lastPulse, returnStart + (dash || composite ? ReturnTime : 0f));
            Advance(Mathf.Min(until, endTime));
            // A single late contact can schedule its final pulse after the last action frame.
            if (elapsed < endTime || elapsed < lastPulse) return;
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
            foreach (var death in pendingDeaths) stage[death.TargetId].Apply(death, animate: false);
            pendingDeaths.Clear();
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
            bool atFeet = (super ? vc.SuperPos : vc.NormalPos) == 10;
            if (timeline != null && skill != null && timeline.CastWidth > 0 && targets.Count > 0)
            {
                // These effects include the attacker. Draw one composite even for area hits.
                float width = timeline.CastWidth;
                var anchor = targets[0].Center;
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
                foreach (var target in targets)
                {
                    // The packed effects use center pivots even for ground-registered Flash clips.
                    float size = timeline?.EffectSize ?? (super ? 2.72f : 1.64f);
                    var point = atFeet ? target.Home : target.Center;
                    if (atFeet && timeline != null && skill != null)
                        point.y += timeline.GroundLift * size * skill.SourceHeight / skill.SourceMaxSide;
                    stage.Effect(skill, point, size, actor.Facing);
                }
            }
            if (timeline == null) { Impact(); return; }
            float duration = skill?.Duration ?? 0f;
            returnStart = Mathf.Max(returnStart, elapsed + duration);
            contact = elapsed + (hitPulses.Length > 0 ? hitPulses[0] * duration : 0f);
            awaitingContact = contact > elapsed;
            if (!awaitingContact)
            {
                sound(AttackSound);
                Impact();
            }
        }

        void Impact()
        {
            var vc = actor.VisualConfig;
            var totals = hitPulses.Length > 1 ? new Dictionary<UnitActorView, HitTotal>() : null;
            impactWords.Clear();
            bool connected = false, critical = false, blocked = false;
            int end = impacts.Count > 0 ? impacts.Dequeue() : events.Count;
            while (cursor < end && events[cursor].Kind != EventKind.ActionEnded)
            {
                var entry = events[cursor++];
                if (entry.Kind == EventKind.HitRolled)
                {
                    var roll = (HitRoll)entry.Payload;
                    connected |= roll.Hit;
                    critical |= roll.Critical;
                    blocked |= roll.Blocked;
                }
                if (totals != null && entry.Kind == EventKind.Died && totals.ContainsKey(stage[entry.TargetId]))
                {
                    pendingDeaths.Add(entry);
                    continue;
                }
                if (entry.Kind == EventKind.Revived)
                    pendingDeaths.RemoveAll(death => death.TargetId == entry.TargetId);
                Apply(entry, entry.SourceId == actor.Id && entry.SkillKey == castKey ? totals : null);
            }
            if (totals != null && totals.Count > 0) ScheduleHits(totals, hitPulses);
            else if (critical) stage.FlashRedScreen();
            if (blocked) sound("block");
            else if (critical) sound("crit");
            if (critical || (connected && (super ? vc.SuperShock : vc.NormalShock)))
            {
                hold = .045f;
                stage.Shake(super ? .09f : .05f);
            }
        }

        int[] Split(int total, int count)
        {
            var chunks = new int[count];
            double average = (double)total / count;
            int min = (int)Math.Ceiling(average * .85), max = (int)Math.Floor(average * 1.15);
            if (min > average) min--;
            if (max < average) max++;
            int remaining = total;
            for (int i = 0; i < count - 1; i++)
            {
                int left = count - i - 1;
                int low = (int)Math.Max(min, remaining - (long)left * max);
                int high = Math.Min(max, remaining - left * min);
                chunks[i] = visualRng.Next(low, high + 1);
                remaining -= chunks[i];
            }
            chunks[count - 1] = remaining;
            return chunks;
        }

        void ScheduleHits(Dictionary<UnitActorView, HitTotal> totals, float[] hits)
        {
            foreach (var total in totals.Values)
            {
                total.HpParts = Split(total.Hp, hits.Length);
                total.ShieldParts = Split(total.Shield, hits.Length);
                total.Hp = total.Shield = 0;
            }
            string cue = AttackSound;
            float span = skill?.Duration ?? (timeline == null ? .55f : 0f);
            float first = timeline == null ? 0f : hits[0];
            for (int i = 0; i < hits.Length; i++)
            {
                int index = i;
                float delay = (hits[i] - first) * span;
                float fade = Showcase && pendingDeaths.Count > 0 ? UnitActorView.DeathDuration : 0f;
                lastPulse = Mathf.Max(lastPulse, elapsed + delay + fade);
                stage.Schedule(delay, () =>
                {
                    if (index == hits.Length - 1 && (super || timeline == null)) stage.FlashRedScreen();
                    if (index > 0) sound(cue);
                    foreach (var (target, total) in totals)
                    {
                        if (target.Alive || pendingDeaths.Exists(death => death.TargetId == target.Id)) target.Play("hurt");
                        int hp = total.HpParts[index], shield = total.ShieldParts[index];
                        total.Hp += hp;
                        total.Shield += shield;
                        if (hp > 0) stage.Number(target, total.Palette, "-" + hp, total.Tint, total.Scale);
                        if (shield > 0) stage.Number(target, "shield", "-" + shield, Color.cyan, .56f, -1, true);
                        if (index > 0) stage.ShowMultiHit(target, index + 1, total.Hp, total.Shield);
                    }
                    if (index == hits.Length - 1)
                    {
                        foreach (var death in pendingDeaths) Apply(death);
                        pendingDeaths.Clear();
                    }
                });
            }
        }

        void Apply(BattleEvent entry, Dictionary<UnitActorView, HitTotal> totals = null)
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
            target.Apply(entry, deferHurt: totals != null);
            void ImpactWord(string kind, string text, int lane = 0)
            {
                if (clip == null || impactWords.Add((target, kind))) stage.Word(target, kind, text, lane);
            }
            HitTotal Total()
            {
                if (!totals.TryGetValue(target, out var total)) totals.Add(target, total = new HitTotal());
                return total;
            }
            switch (entry.Kind)
            {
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
                    stage.Number(target, "red", "-" + dot.Loss, new Color(1, .44f, .36f));
                    sound("hit");
                    log($"<color=#5CE1FF>[{target.Name}]</color> 受到 <color=#FF8844>{dotName} -{dot.Loss}</color>");
                    break;
                case EventKind.ActionSkipped:
                    var control = (Stat)entry.Payload;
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
                    if (StatusMeta.IsPositiveBuff(removed.Key, removed.Value))
                    {
                        ImpactWord("dispel", "清除增益", lane: 1);
                        log($"<color=#5CE1FF>[{target.Name}]</color> 增益被 <color=#FFCE66>清除</color>");
                    }
                    else log($"<color=#5CE1FF>[{target.Name}]</color> 负面状态已 <color=#62F28A>净化</color>");
                    break;
                case EventKind.LethalPrevented:
                    stage.Word(target, "undying", "不灭意志", lane: 1);
                    sound("heal");
                    log($"<color=#5CE1FF>[{target.Name}]</color> 触发 <color=#FF9E3B>【不灭意志】</color> 锁血存活！");
                    break;
                case EventKind.HitRolled:
                    var roll = (HitRoll)entry.Payload;
                    rolls[entry.TargetId] = (roll.Critical ? "暴击 " : "") + (roll.Blocked ? "格挡 " : "");
                    if (!roll.Hit)
                    {
                        target.SlideBackward();
                        ImpactWord("dodge", "闪避");
                        log($"<color=#5CE1FF>[{target.Name}]</color> <color=#A6D4FF>闪避</color>");
                    }
                    if (roll.Critical) ImpactWord("crit", "暴击");
                    if (roll.Blocked) ImpactWord("block", "格挡", roll.Critical ? 1 : 0);
                    break;
                case EventKind.DamageResolved:
                    var damage = (Damage)entry.Payload;
                    string prefix = rolls.TryGetValue(entry.TargetId, out string p) ? p : "";
                    bool isCrit = prefix.Contains("暴击");
                    var (palette, tint) = damage.ElementBP switch
                    {
                        < 10000 => ("gray", new Color(.76f, .80f, .86f)),
                        > 10000 => ("red", new Color(1f, .36f, .28f)),
                        _ => ("yellow", SandboxWidgets.Gold)
                    };
                    float scale = isCrit ? .78f : .62f;
                    // A scripted SurviveLethal reset can yield Loss 0; never pop a "-0" digit.
                    if (totals == null && damage.Loss > 0) stage.Number(target, palette, "-" + damage.Loss, tint, scale);
                    else if (damage.Loss > 0)
                    {
                        var total = Total();
                        total.Hp += damage.Loss;
                        total.Palette = palette;
                        total.Tint = tint;
                        total.Scale = scale;
                    }
                    string element = "";
                    if (damage.ElementBP > 10000)
                    {
                        ImpactWord("strong", "强效", lane: 2);
                        element = "<color=#FFAE42>[强效]</color>";
                    }
                    else if (damage.ElementBP < 10000)
                    {
                        ImpactWord("weak", "弱效", lane: 2);
                        element = "<color=#9EB2C7>[弱效]</color>";
                    }
                    log($"<color=#5CE1FF>[{target.Name}]</color> 受到 {element}<color=#FF7A52>{prefix}-{damage.Loss}</color>");
                    break;
                case EventKind.Revived:
                case EventKind.HealResolved:
                    var heal = (Change)entry.Payload;
                    int gained = heal.After - heal.Before;
                    stage.Number(target, "green", "+" + gained, Color.green, .64f, 0);
                    log($"<color=#5CE1FF>[{target.Name}]</color> <color=#62F28A>{(entry.Kind == EventKind.Revived ? "复活 +" : "恢复生命 +")}{gained}</color>");
                    break;
                case EventKind.ShieldChanged:
                    var shield = (Change)entry.Payload;
                    int diff = shield.After - shield.Before;
                    if (totals != null && diff < 0) Total().Shield -= diff;
                    else stage.Number(target, "shield", $"{diff:+0;-0;0}", Color.cyan, .56f, -1, true);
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
                        if (UnitActorView.SpecialKey(st.Key) != null)
                        {
                            // Showcase root status (boss stun) stays invisible to the audience.
                            if (!Showcase)
                            {
                                stage.StatusWord(target, st.Key);
                                log($"<color=#5CE1FF>[{target.Name}]</color> 获得 <color=#FFD459>{StatName(st.Key)}（{st.Turns}回合）</color>");
                            }
                            break;
                        }
                        bool up = st.Value >= 0;
                        int idx = buffCount.TryGetValue(entry.TargetId, out int c) ? c : 0;
                        if (stage.Buff(target, st.Key, up, idx)) buffCount[entry.TargetId] = idx + 1;
                        string sName = StatNames[(int)st.Key];
                        log($"<color=#5CE1FF>[{target.Name}]</color> <color={(up ? "#FFB84D" : "#6EC6FF")}>{sName}{(up ? "↑" : "↓")}</color>");
                    }
                    break;
                case EventKind.Died:
                    UnitDied?.Invoke(entry.TargetId);
                    log($"<color=#5CE1FF>[{target.Name}]</color> <color=#FF5A5A>阵亡</color>");
                    break;
            }
        }
    }
}
