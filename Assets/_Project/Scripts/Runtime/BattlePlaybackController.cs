using System;
using System.Collections.Generic;
using Aoqi.Core;
using UnityEngine;

namespace Aoqi.Runtime
{
    internal sealed class BattlePlaybackController
    {
        static readonly string[] StatNames = { "生命", "物攻", "魔攻", "物防", "魔防", "超攻", "超防", "速度", "命中", "闪避", "暴击", "格挡", "减伤", "嘲讽", "烧伤", "冻伤", "中毒", "控制", "睡眠", "免疫" };
        internal static string StatName(Stat stat) => StatNames[(int)stat];
        readonly BattleStageView stage;
        readonly Action<string> log, sound;
        readonly IReadOnlyList<BattleEvent> events;
        readonly Dictionary<string,string> rolls = new Dictionary<string,string>();
        readonly Dictionary<string,int> buffCount = new Dictionary<string,int>();
        readonly Queue<int> impacts = new Queue<int>();
        string animationKey;
        readonly List<UnitActorView> targets = new List<UnitActorView>();
        UnitActorView actor;
        ActionClip clip, skill;
        int cursor, nextFrame;
        const float ReturnTime = .10f;
        float elapsed, hold, windup;
        bool single, healing, dash, super;
        Vector2 travel;
        internal bool Finished { get; private set; }
        internal bool Paused { get; private set; }
        internal IReadOnlyList<BattleEvent> Events => events;
        internal event Action<HeroActivation> HeroSkillActivated;
        internal event Action<int> RoundChanged;
        internal event Action<Outcome> BattleEnded;
        internal int Cursor => cursor;
        internal int EventCount => events.Count;
        internal int CurrentRound { get; private set; }
        internal string CurrentPhase => Finished ? "已结束" : Paused ? "已暂停" : "运行中";

        internal BattlePlaybackController(BattleInput input, BattleStageView stage, Action<string> log, Action<string> sound)
        {
            this.stage = stage;
            this.log = log;
            this.sound = sound;
            events = BattleEngine.Run(input).Events;
            stage.Show((Opening)events[0].Payload, input.Rules, input.Catalog, null);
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
            bool counter = cast.SkillKey == "counter";
            animationKey = counter ? "normal" : cast.SkillKey;
            clip = actor.Action(animationKey);
            skill = actor.Skill(animationKey);
            if (counter)
            {
                stage.Word(actor, "counter", "反击", lane: 1);
                log($"<color=#5CE1FF>[{actor.Name}]</color> 触发 <color=#FFB84D>【反击】</color>");
            }
            super = cast.SkillKey == "super";
            if (super) actor.ExtinguishFullAnger();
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
            dash = actor.Melee && targets.Count > 0 && targets[0].Team != actor.Team;
            travel = dash ? targets[0].Home - actor.Home - Vector2.right * (.75f * actor.Facing) : Vector2.zero;
            windup = dash ? .10f : 0f;
            if (super) stage.Announce(info.Name, actor);
            elapsed = -windup - (super ? BattleStageView.SuperDuration : 0);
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
                if (!counter && entry.SkillKey == cast.SkillKey && (entry.Kind == EventKind.HealResolved || entry.Kind == EventKind.Revived)) healing = true;
                if (entry.Kind != EventKind.HitRolled || entry.EffectIndex == lastEffect) continue;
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
            delta = Mathf.Min(delta, .1f) * rate;
            if (Finished) { stage.Tick(delta); return; }
            if (clip == null) Begin();
            var timing = clip.Timing;
            int hit = timing.HitFrame ?? timing.FrameCount / 2;
            float endTime = clip.Duration + (dash ? ReturnTime : 0f);
            float until = Mathf.Min(endTime, elapsed + delta);
            while (nextFrame < timing.FrameCount && (float)nextFrame / timing.Fps <= until)
            {
                int current = nextFrame++;
                Advance((float)current / timing.Fps);
                if (current == 0) actor.Play(animationKey);
                if (!dash && current == Mathf.Max(0, hit - 2))
                    foreach (var target in targets)
                        stage.Bolt(actor.Center, target.Center, (float)(hit - current) / timing.Fps, healing);
                if (current == (timing.SfxFrame ?? hit))
                    sound(AttackSound);
                if (current == hit) Impact();
                foreach (int extra in timing.ExtraHitFrames)
                    if (current == extra) { sound(AttackSound); Impact(); }
                if (hold > 0) return;
            }
            Advance(until);
            if (elapsed + 1e-4f < endTime) return;
            while (events[cursor].Kind != EventKind.ActionEnded) Apply(events[cursor++]);
            cursor++;
            FinishAction();
            BetweenActions();
            Paused = single && !Finished;
            single = false;
        }

        void FinishAction()
        {
            foreach (var target in targets)
                if (target != actor) target.Finish(false);
            actor?.Finish(true);
            targets.Clear();
            actor = null;
            clip = null;
        }

        void Advance(float time)
        {
            stage.Tick(time - elapsed);
            elapsed = time;
            if (dash && (time < 0 || time > clip.Duration))
            {
                float p = Mathf.Clamp01(time < 0 ? 1f + time / windup : (time - clip.Duration) / ReturnTime);
                actor.Move(travel * (time < 0 ? p : 1f - p));
                actor.SetBlinkAlpha(Mathf.Abs(1f - 2f * p));
            }
            else
            {
                actor.Move(travel);
                actor.SetBlinkAlpha(1f);
            }
        }

        void Impact()
        {
            var vc = actor.VisualConfig;
            bool atFeet = (super ? vc.SuperPos : vc.NormalPos) == 10;
            bool connected = false, critical = false, blocked = false;
            foreach (var target in targets)
                stage.Effect(skill, atFeet ? target.Home : target.Center, super ? 2.72f : 1.64f, actor.Facing);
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
                Apply(entry);
            }
            if (blocked) sound("block");
            else if (critical) sound("crit");
            if (critical || (connected && (super ? vc.SuperShock : vc.NormalShock)))
            {
                hold = .045f;
                stage.Shake(super ? .09f : .05f);
            }
        }

        void Apply(BattleEvent entry)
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
            target.Apply(entry);
            switch (entry.Kind)
            {
                case EventKind.PassiveTriggered:
                    var passive = (PassiveActivation)entry.Payload;
                    log($"<color=#5CE1FF>[{target.Name}]</color> 触发被动 <color=#FFD459>【{passive.Name}】</color>");
                    if (passive.Hook is PassiveHook.OnKill or PassiveHook.OnDamaged or PassiveHook.OnRoundStart)
                        stage.Word(target, "passive", "潜能爆发", lane: 1);
                    break;
                case EventKind.DotDamageResolved:
                    var dot = (DotDamage)entry.Payload;
                    string dotName = StatName(dot.Kind);
                    stage.Word(target, UnitActorView.SpecialKey(dot.Kind), dotName, lane: 1);
                    stage.Number(target, "red", "-" + dot.Loss, new Color(1, .44f, .36f));
                    sound("hit");
                    log($"<color=#5CE1FF>[{target.Name}]</color> 受到 <color=#FF8844>{dotName} -{dot.Loss}</color>");
                    break;
                case EventKind.ActionSkipped:
                    var control = (Stat)entry.Payload;
                    stage.Word(target, UnitActorView.SpecialKey(control), StatName(control), lane: 1);
                    log($"<color=#5CE1FF>[{target.Name}]</color> 陷入 <color=#C59CFF>{StatName(control)}</color>，无法行动");
                    break;
                case EventKind.StatusBlocked:
                    target.SlideBackward();
                    stage.Word(target, "immune", "免疫", lane: 1);
                    log($"<color=#5CE1FF>[{target.Name}]</color> <color=#FFE88A>免疫</color> 了负面状态");
                    break;
                case EventKind.StatusDispelled:
                    var removed = (Status)entry.Payload;
                    if (StatusMeta.IsPositiveBuff(removed.Key, removed.Value))
                    {
                        stage.Word(target, "dispel", "清除增益", lane: 1);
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
                        stage.Word(target, "dodge", "闪避");
                        log($"<color=#5CE1FF>[{target.Name}]</color> <color=#A6D4FF>闪避</color>");
                    }
                    if (roll.Critical) stage.Word(target, "crit", "暴击");
                    if (roll.Blocked) stage.Word(target, "block", "格挡", roll.Critical ? 1 : 0);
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
                    stage.Number(target, palette, "-" + damage.Loss, tint, isCrit ? .78f : .62f, 0);
                    string element = "";
                    if (damage.ElementBP > 10000)
                    {
                        stage.Word(target, "strong", "强效", lane: 2);
                        element = "<color=#FFAE42>[强效]</color>";
                    }
                    else if (damage.ElementBP < 10000)
                    {
                        stage.Word(target, "weak", "弱效", lane: 2);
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
                    stage.Number(target, "shield", $"{diff:+0;-0;0}", Color.cyan, .56f, -1, true);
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
                        string special = UnitActorView.SpecialKey(st.Key);
                        if (special != null)
                        {
                            stage.Word(target, special, StatName(st.Key), lane: 1);
                            log($"<color=#5CE1FF>[{target.Name}]</color> 获得 <color=#FFD459>{StatName(st.Key)}（{st.Turns}回合）</color>");
                            break;
                        }
                        bool up = st.Value >= 0;
                        int idx = buffCount.TryGetValue(entry.TargetId, out int c) ? c : 0;
                        buffCount[entry.TargetId] = idx + 1;
                        stage.Buff(target, st.Key, up, idx);
                        string sName = StatNames[(int)st.Key];
                        log($"<color=#5CE1FF>[{target.Name}]</color> <color={(up ? "#FFB84D" : "#6EC6FF")}>{sName}{(up ? "↑" : "↓")}</color>");
                    }
                    break;
                case EventKind.Died:
                    log($"<color=#5CE1FF>[{target.Name}]</color> <color=#FF5A5A>阵亡</color>");
                    break;
            }
        }
    }
}
