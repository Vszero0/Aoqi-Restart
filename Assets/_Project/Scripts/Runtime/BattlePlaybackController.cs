using System;
using System.Collections.Generic;
using Aoqi.Core;
using UnityEngine;

namespace Aoqi.Runtime
{
    internal sealed class BattlePlaybackController
    {
        readonly BattleStageView stage;
        readonly Action<string> log, sound;
        readonly IReadOnlyList<BattleEvent> events;
        readonly Dictionary<string,string> rolls = new Dictionary<string,string>();
        readonly Queue<int> impacts = new Queue<int>();
        BattleEvent cast;
        readonly List<UnitActorView> targets = new List<UnitActorView>();
        UnitActorView actor;
        ActionClip clip, skill;
        int cursor, nextFrame;
        float elapsed, hold, windup;
        bool single, healing, dash, super;
        Vector2 travel;
        internal bool Finished { get; private set; }
        internal bool Paused { get; private set; }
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
            BetweenActions();
        }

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
                    log($"第 {entry.Round} 轮");
                }
                else if (entry.Kind == EventKind.BattleEnded)
                {
                    Finished = true;
                    var result = (Outcome)entry.Payload;
                    string title = result.Winner == Winner.Draw ? "回合上限 · 平局" : result.Winner + " 队胜利";
                    stage.Announce(title);
                    log(title);
                }
                else Apply(entry);
            }
        }

        void Begin()
        {
            cast = events[cursor++];
            actor = stage[cast.SourceId];
            clip = actor.Action(cast.SkillKey);
            skill = actor.Skill(cast.SkillKey);
            super = cast.SkillKey == "super";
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
            travel = dash ? targets[0].Home - actor.Home - Vector2.right * (.75f * actor.Facing) : Vector2.right * (.12f * actor.Facing);
            windup = dash ? .21f : .13f;
            if (super) stage.Announce(info.Name, actor);
            elapsed = -windup - (super ? .48f : 0);
            nextFrame = 0;
            healing = false;
            rolls.Clear();
            impacts.Clear();
            string kind = cast.SkillKey == "super" ? "超杀" : "普攻";
            log($"第 {cast.Round} 轮    {actor.Name} 释放{kind} · {((Cast)cast.Payload).Name}");
            int? lastEffect = null;
            for (int index = cursor; events[index].Kind != EventKind.ActionEnded; index++)
            {
                var entry = events[index];
                if (entry.Kind == EventKind.HealResolved || entry.Kind == EventKind.Revived) healing = true;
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
            float endTime = clip.Duration + .22f;
            float until = Mathf.Min(endTime, elapsed + delta);
            while (nextFrame < timing.FrameCount && (float)nextFrame / timing.Fps <= until)
            {
                int current = nextFrame++;
                Advance((float)current / timing.Fps);
                if (current == 0) actor.Play(cast.SkillKey);
                if (!dash && current == Mathf.Max(0, hit - 2))
                    foreach (var target in targets)
                        stage.Bolt(actor.Center, target.Center, (float)(hit - current) / timing.Fps, healing);
                if (current == (timing.SfxFrame ?? hit))
                    sound(super ? "super" : healing ? "heal" : "hit");
                if (current == hit) Impact();
                foreach (int extra in timing.ExtraHitFrames)
                    if (current == extra) { sound("hit"); Impact(); }
                if (hold > 0) return;
            }
            Advance(until);
            if (elapsed + 1e-4f < endTime) return;
            while (events[cursor].Kind != EventKind.ActionEnded) Apply(events[cursor++]);
            cursor++;
            foreach (var target in targets)
                if (target != actor) target.Finish(false);
            actor.Finish(true);
            clip = null;
            BetweenActions();
            Paused = single && !Finished;
            single = false;
        }

        void Advance(float time)
        {
            stage.Tick(time - elapsed);
            elapsed = time;
            float amount = time < 0 ? 1 + time / windup : 1 - (time - clip.Duration) / .22f;
            actor.Move(travel * Mathf.SmoothStep(0, 1, amount));
        }

        void Impact()
        {
            bool connected = false, critical = false;
            foreach (var target in targets)
                stage.Effect(skill, target.Center, super ? 2.72f : 1.64f, actor.Facing);
            int end = impacts.Count > 0 ? impacts.Dequeue() : events.Count;
            while (cursor < end && events[cursor].Kind != EventKind.ActionEnded)
            {
                var entry = events[cursor++];
                if (entry.Kind == EventKind.HitRolled)
                {
                    var roll = (HitRoll)entry.Payload;
                    connected |= roll.Hit;
                    critical |= roll.Critical;
                }
                Apply(entry);
            }
            if (critical || super && connected)
            {
                hold = .045f;
                stage.Shake(super ? .09f : .05f);
            }
        }

        void Apply(BattleEvent entry)
        {
            if (entry.TargetId == null) return;
            var target = stage[entry.TargetId];
            target.Apply(entry);
            void Feedback(string text, Color color, int lane = 0)
            {
                stage.Float(target, text, color, lane);
                log(target.Name + "  " + text);
            }
            switch (entry.Kind)
            {
                case EventKind.HitRolled:
                    var roll = (HitRoll)entry.Payload;
                    rolls[entry.TargetId] = (roll.Critical ? "暴击 " : "") + (roll.Blocked ? "格挡 " : "");
                    if (!roll.Hit)
                    {
                        stage.Word(target, "dodge", "闪避");
                        log(target.Name + "  闪避");
                    }
                    if (roll.Critical) stage.Word(target, "crit", "暴击");
                    if (roll.Blocked) stage.Word(target, "block", "格挡", roll.Critical ? 1 : 0);
                    break;
                case EventKind.DamageResolved:
                    var damage = (Damage)entry.Payload;
                    string prefix = rolls.TryGetValue(entry.TargetId, out string p) ? p : "";
                    stage.Float(target, "-" + damage.Loss, prefix.Length > 0 ? SandboxWidgets.Gold : new Color(1,.44f,.36f));
                    log(target.Name + "  " + prefix + "-" + damage.Loss);
                    break;
                case EventKind.Revived:
                case EventKind.HealResolved:
                    var heal = (Change)entry.Payload;
                    Feedback((entry.Kind == EventKind.Revived ? "复活 +" : "+治疗 ") + (heal.After - heal.Before), Color.green);
                    break;
                case EventKind.ShieldChanged:
                    var shield = (Change)entry.Payload;
                    Feedback($"护盾 {shield.After - shield.Before:+0;-0;0}", Color.cyan, -1);
                    break;
                case EventKind.QiChanged:
                    var change = (Change)entry.Payload;
                    log($"{target.Name}  气势 {change.Before} → {change.After}");
                    break;
                case EventKind.Died: log(target.Name + " 阵亡"); break;
            }
        }
    }
}
