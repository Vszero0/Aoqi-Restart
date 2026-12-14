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
        ActionClip clip;
        int cursor, previousFrame;
        float elapsed;
        bool single, healing;
        internal bool Finished { get; private set; }
        internal bool Paused { get; private set; }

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
                if (entry.Kind == EventKind.RoundStarted) log($"第 {entry.Round} 轮");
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
            var actor = stage[cast.SourceId];
            clip = actor.Play(cast.SkillKey);
            elapsed = 0;
            previousFrame = -1;
            healing = false;
            rolls.Clear();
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

        internal void Tick(float delta)
        {
            if (Paused) return;
            if (Finished) { stage.Tick(delta); return; }
            if (clip == null) Begin();
            stage.Tick(delta);
            elapsed += delta;
            var timing = clip.Timing;
            int frame = Mathf.Min(timing.FrameCount - 1, (int)(elapsed * timing.Fps));
            int hit = timing.HitFrame ?? timing.FrameCount / 2;
            for (int current = previousFrame + 1; current <= frame; current++)
            {
                if (cast.SkillKey == "super" && current == (timing.SuperCutinFrame ?? 0))
                    stage.Announce("超杀：" + ((Cast)cast.Payload).Name, stage[cast.SourceId].Portrait);
                if (current == (timing.SfxFrame ?? hit))
                    sound(cast.SkillKey == "super" ? "super" : healing ? "heal" : "hit");
                if (current == hit) Impact();
                foreach (int extra in timing.ExtraHitFrames)
                    if (current == extra) { sound("hit"); Impact(); }
            }
            previousFrame = frame;
            if (elapsed < clip.Duration + .22f) return;
            while (events[cursor].Kind != EventKind.ActionEnded) Apply(events[cursor++]);
            cursor++;
            clip = null;
            BetweenActions();
            Paused = single && !Finished;
            single = false;
        }

        void Impact()
        {
            int end = impacts.Count > 0 ? impacts.Dequeue() : events.Count;
            while (cursor < end && events[cursor].Kind != EventKind.ActionEnded)
                Apply(events[cursor++]);
        }

        void Apply(BattleEvent entry)
        {
            if (entry.TargetId == null) return;
            var target = stage[entry.TargetId];
            target.Apply(entry);
            void Feedback(string text, Color color)
            {
                target.Float(text, color);
                log(target.Name + "  " + text);
            }
            switch (entry.Kind)
            {
                case EventKind.HitRolled:
                    var roll = (HitRoll)entry.Payload;
                    rolls[entry.TargetId] = (roll.Critical ? "暴击 " : "") + (roll.Blocked ? "格挡 " : "");
                    if (!roll.Hit) Feedback("闪避", Color.white);
                    break;
                case EventKind.DamageResolved:
                    var damage = (Damage)entry.Payload;
                    string prefix = rolls[entry.TargetId];
                    Feedback(prefix + "-" + damage.Loss, prefix.Length > 0 ? SandboxWidgets.Gold : new Color(1,.44f,.36f));
                    break;
                case EventKind.Revived:
                case EventKind.HealResolved:
                    var heal = (Change)entry.Payload;
                    Feedback((entry.Kind == EventKind.Revived ? "复活 +" : "+治疗 ") + (heal.After - heal.Before), Color.green);
                    break;
                case EventKind.ShieldChanged:
                    var shield = (Change)entry.Payload;
                    Feedback($"护盾 {shield.After - shield.Before:+0;-0;0}", Color.cyan);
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
