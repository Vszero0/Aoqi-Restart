using System.Collections.Generic;
using Aoqi.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aoqi.Runtime
{
    /// <summary>BattleAvatar.playBuffEffect / showAttrBuffEffect, on the replay clock.</summary>
    internal sealed class BattleStatusFeedback
    {
        readonly BattleStageView stage;
        readonly ExternalAssetProvider assets;
        readonly BattleFeedbackLayout layout;
        readonly List<Batch> pending = new();
        readonly List<Popup> live = new();

        sealed class Batch
        {
            internal UnitActorView Target;
            internal string Source;
            internal readonly Dictionary<Stat, int> Values = new();
            internal readonly List<Stat> Order = new();
        }

        sealed class Popup
        {
            internal UnitActorView Target;
            internal Transform Node;
            internal Vector2 Origin;
            internal bool Up;
            internal float Age, DisplacedAt = -1;
            internal readonly List<(Sprite[] frames, SpriteRenderer art)> Parts = new();
        }

        internal BattleStatusFeedback(BattleStageView stage, ExternalAssetProvider assets, BattleFeedbackLayout layout)
        {
            this.stage = stage;
            this.assets = assets;
            this.layout = layout;
        }

        // V1 emits several interleaved StatusSet events for one skill (e.g. alternating
        // donor and recipient). Keep source, target and arrival order within this impact.
        internal void Queue(UnitActorView target, string source, Status status)
        {
            var batch = pending.Find(b => b.Target == target && b.Source == source);
            if (batch == null) pending.Add(batch = new Batch { Target = target, Source = source });
            if (!batch.Values.ContainsKey(status.Key)) batch.Order.Add(status.Key);
            batch.Values[status.Key] = status.Value;
        }

        // BufferDescConfigXML.beffect. Signed selector = direction and number of arrows.
        // The replay has no server buffer id. Only collapse matching, self-applied groups.
        void Present(Batch batch)
        {
            var target = batch.Target;
            var values = batch.Values;
            bool Has(Stat stat) => values.ContainsKey(stat);
            int Stack(Stat key) => target.ActiveStatuses.TryGetValue(key, out var s) ? s.Value : 1;
            var parts = new List<(int index, int level)>();
            void Pair(Stat a, Stat b, int first, int second, int level, int other = 0)
            {
                values.Remove(a);
                values.Remove(b);
                parts.Add((first, level));
                parts.Add((second, other == 0 ? level : other));
            }
            if (target.IsCultivation && target.Id == batch.Source)
            {
                int? pet = target.Template.OfficialPetId;
                if (pet == 496 && Has(Stat.Hit) && Has(Stat.MAtk)) // 281/282, no third art tier
                    Pair(Stat.Hit, Stat.MAtk, 4, 1, values[Stat.Hit] > 1000 ? 2 : 1, 1);
                if (pet == 739 && Has(Stat.Bloodline)) // 799
                    Pair(Stat.Bloodline, Stat.DamageReduce, 15, 0, 2);
                else if (pet == 739 && Has(Stat.PAtkFlat) && Has(Stat.PDefFlat)) // 798
                    Pair(Stat.PAtkFlat, Stat.PDefFlat, 0, 8, 2);
                if (pet == 193 && Has(Stat.DeathGuard)) Special(target, 0); // 21
                if (pet == 193 && values.TryGetValue(Stat.PAtk, out int attack) && attack == 10000)
                {
                    values.Remove(Stat.PAtk);
                    parts.Add((0, 3)); // 43 战魂神力
                }
                if (pet is 1013 or 1014 or 856)
                {
                    bool guard = pet != 1014;
                    var counter = guard ? Stat.Drumstick : Stat.PowerPill;
                    int count = Stack(counter);
                    if (Has(counter)) // 849–852 / 854–857 / 627
                    {
                        int level = pet == 856 ? 2 : count switch { 1 => 1, 4 => 3, _ => 2 };
                        if (guard) Pair(Stat.PDefFlat, Stat.MDefFlat, 8, 9, level);
                        else Pair(Stat.PAtkFlat, Stat.SAtkFlat, 0, 2, level);
                    }
                    else if (Has(Stat.PAtkFlat) && Has(Stat.PDefFlat) && Has(Stat.SAtkFlat) && Has(Stat.SDefFlat))
                    {
                        // 853/865–867 explicitly switch the second icon to magic defence.
                        values.Remove(Stat.PAtkFlat);
                        values.Remove(Stat.PDefFlat);
                        if (guard) Pair(Stat.SAtkFlat, Stat.SDefFlat, 8, count == 1 && pet != 856 ? 10 : 9,
                            pet == 856 ? 2 : Mathf.Clamp(count, 1, 3));
                        else Pair(Stat.SAtkFlat, Stat.SDefFlat, 0, 2, count <= 2 ? 2 : 3); // 858/868–870
                    }
                }
            }
            foreach (var stat in batch.Order)
            {
                if (!values.TryGetValue(stat, out int value)) continue;
                int attr = stat switch
                {
                    Stat.PAtk or Stat.PAtkFlat => 0, Stat.MAtk or Stat.MAtkFlat => 1,
                    Stat.SAtk or Stat.SAtkFlat => 2, Stat.Hit => 4, Stat.Crit => 5, Stat.DamageUp => 7,
                    Stat.PDef or Stat.PDefFlat => 8, Stat.MDef or Stat.MDefFlat => 9,
                    Stat.SDef or Stat.SDefFlat => 10, Stat.Dodge => 12, Stat.Block => 13,
                    Stat.DamageReduce => 15, Stat.Vulnerability => 16, Stat.AllStats => 17, _ => -1
                };
                if (attr >= 0 && value != 0) parts.Add((attr, StatusMeta.IsNegative(stat, value) ? -1 : 1));
            }
            if (parts.Count == 0) return;
            var clips = new List<Sprite[]>();
            foreach (var (attr, level) in parts)
            {
                var frames = assets.Effect($"BuffEffec{attr}_{(level > 0 ? level : 3 - level)}")?.Frames;
                if (frames == null)
                {
                    // Older base packs only contain single static arrows, indexed by Stat.
                    int id = attr switch
                    {
                        0 => 1, 1 => 2, 8 => 3, 9 => 4, 2 => 5, 10 => 6,
                        4 => 8, 12 => 9, 5 => 10, 13 => 11, 15 => 12, _ => -1
                    };
                    var sprite = id > 0 ? assets.Hud($"buff_pop_{id}_{(level > 0 ? "up" : "dn")}") : null;
                    if (!sprite) continue;
                    frames = new[] { sprite };
                }
                clips.Add(frames);
            }
            if (clips.Count > 0) Show(target, clips, parts[^1].level > 0, false);
        }

        internal void Special(UnitActorView target, int index)
        {
            var frames = assets.Effect("SpecialBuff" + index)?.Frames;
            if (frames == null)
            {
                var key = index switch { 0 => "hero", 1 => "undying", 8 => "sleep", 9 => "stun", 11 => "dispel", _ => null };
                if (key == null || !assets.Word(key)) return;
                frames = new[] { assets.Word(key) };
            }
            Show(target, new List<Sprite[]> { frames }, true, true);
        }

        internal void Potential(UnitActorView target)
        {
            var clip = assets.Effect("ProBuff0");
            if (clip == null) return;
            var body = target.FeedbackBounds;
            var point = new Vector2(target.Facing * body.center.x, body.yMin + .30f);
            var art = stage.Draw(target.FeedbackRoot, "ProBuff", clip.Frames[0], BattleStageLayers.FeedbackBuff,
                point, Vector2.one * .5f, Color.white);
            stage.Animate(art.transform, clip.Duration, p =>
                art.sprite = clip.Frames[Mathf.Min((int)(p * clip.Frames.Length), clip.Frames.Length - 1)]);
        }

        void Show(UnitActorView target, List<Sprite[]> clips, bool up, bool special)
        {
            var origin = special ? BattleFeedbackRig.Top(target) :
                BattleFeedbackRig.Anchor(target, FeedbackSlot.Center, layout) +
                new Vector2(target.Facing * layout.buffX, layout.buffY) * .01f;
            var node = BattleStageView.Node(target.FeedbackRoot, "Buffs", origin);
            node.gameObject.AddComponent<SortingGroup>().sortingOrder = BattleStageLayers.FeedbackBuff + 1;
            var group = new Popup { Target = target, Origin = origin, Node = node, Up = up };
            target.PushOverlayHide();
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var old = live[i];
                if (old.Target != target) continue;
                if (old.DisplacedAt >= 0) { Remove(i); continue; }
                old.DisplacedAt = old.Age;
                old.Origin = old.Node.localPosition;
                old.Node.GetComponent<SortingGroup>().sortingOrder = BattleStageLayers.FeedbackBuff;
                Draw(old);
            }
            // getBufferEffect measures the first frame once. Never mirror the text on team B.
            node.localScale = Vector3.one * (special ? .5f : layout.buffScale * .005f);
            float left = 0, right = 0;
            foreach (var frames in clips)
            {
                var sprite = frames[0];
                var bounds = sprite.bounds;
                float x = special ? 0 : right + bounds.size.x / 2 + (group.Parts.Count == 0 ? 0 : .04f);
                if (group.Parts.Count == 0) left = x + bounds.min.x;
                right = x + bounds.max.x;
                var art = stage.Draw(node, "BuffPop", sprite, BattleStageLayers.FeedbackBuff + group.Parts.Count,
                    Vector2.right * x, Vector2.one, Color.white);
                group.Parts.Add((frames, art));
            }
            if (!special)
                foreach (var part in group.Parts) part.art.transform.localPosition -= Vector3.right * ((left + right) / 2);
            live.Add(group);
            Draw(group);
        }

        static float Ease(float t) => 1 - Mathf.Pow(1 - Mathf.Clamp01(t), 2);

        static void Draw(Popup group)
        {
            float f = group.Age, alpha;
            var pos = group.Origin;
            if (group.DisplacedAt >= 0)
            {
                float progress = Ease((f - group.DisplacedAt) / 30);
                var body = group.Target.FeedbackBounds;
                pos.y = Mathf.Lerp(pos.y, group.Up ? body.yMax : body.yMin, progress);
                alpha = 1 - .5f * progress;
            }
            else
            {
                pos.y += (group.Up ? .30f : -.30f) * Ease((f - 3) / 25);
                alpha = f < 3 ? .2f + .8f * Ease(f / 3) : 1 - Ease((f - 28) / 10);
            }
            group.Node.localPosition = pos;
            foreach (var (frames, art) in group.Parts)
            {
                art.sprite = frames[(int)(f + .0001f) % frames.Length];
                art.color = new Color(1, 1, 1, alpha);
            }
        }

        void Remove(int i)
        {
            var group = live[i];
            group.Target.PopOverlayHide();
            group.Node.gameObject.SetActive(false);
            Object.Destroy(group.Node.gameObject);
            live.RemoveAt(i);
        }

        internal void Tick(float delta)
        {
            foreach (var batch in pending) Present(batch);
            pending.Clear();
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var group = live[i];
                group.Age += delta * 25;
                if (group.Age + .0001f >= (group.DisplacedAt < 0 ? 38 : group.DisplacedAt + 30)) Remove(i);
                else Draw(group);
            }
        }

        internal void Reset()
        {
            pending.Clear();
            while (live.Count > 0) Remove(live.Count - 1);
        }
    }
}
