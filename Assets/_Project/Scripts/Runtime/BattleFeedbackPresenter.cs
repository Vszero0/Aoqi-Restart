using System;
using System.Collections.Generic;
using Aoqi.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    /// <summary>
    /// Dedicated floating combat feedback channel (L4): strict anchor zones, deduplicated status/buff popups,
    /// damage digits, multi-hit combo counter, super skill name banner, and critical red-screen flash.
    /// Automatically muted as a single layer whenever a fullscreen super cutin/movie is active.
    /// </summary>
    internal sealed class BattleFeedbackPresenter
    {
        const float PopDuration = .86f;
        const float PopLift = .10f;

        readonly BattleStageView stage;
        readonly ExternalAssetProvider assets;
        readonly Image redScreen;
        readonly Dictionary<string, Combo> combos = new();
        readonly Dictionary<(UnitActorView target, Stat stat, bool up), double> statusPopEnds = new();
        readonly Dictionary<(UnitActorView, FeedbackSlot, int), (Transform node, Rect bounds)> active = new();
        readonly Dictionary<UnitActorView, List<(Sprite sprite, bool up)>> pendingBuffs = new();
        readonly Dictionary<UnitActorView, Transform> latestBuff = new();
        readonly Dictionary<UnitActorView, Transform> outgoingBuff = new();
        BattleFeedbackLayout layout;
        Transform layer;
        double clock;
        float redTime;
        double lastRedFlash = -10;

        sealed class Combo
        {
            internal Transform Root;
            internal readonly List<SpriteRenderer> Parts = new();
            internal Vector2 Origin;
            internal float Age, Scale;
        }

        internal BattleFeedbackPresenter(BattleStageView stage, Transform hudRoot, SandboxWidgets ui, ExternalAssetProvider assets)
        {
            this.stage = stage;
            this.assets = assets;
            redScreen = ui.Panel(hudRoot, Color.white, 0, 0, 0, 0);
            redScreen.rectTransform.anchorMin = Vector2.zero;
            redScreen.rectTransform.anchorMax = Vector2.one;
            redScreen.raycastTarget = false;
            redScreen.gameObject.SetActive(false);
        }

        internal void BindBoard(Transform board)
        {
            layout = BattleFeedbackLayout.Load();
            layer = BattleStageView.Node(board, "BattleFeedback", Vector2.zero);
        }

        internal void SetCutinMuted(bool muted)
        {
            if (layer) layer.gameObject.SetActive(!muted);
            if (muted)
            {
                redTime = 0;
                redScreen.gameObject.SetActive(false);
            }
        }

        internal void Reset()
        {
            SetCutinMuted(false);
            combos.Clear();
            latestBuff.Clear();
            outgoingBuff.Clear();
            pendingBuffs.Clear();
            statusPopEnds.Clear();
            active.Clear();
            lastRedFlash = -10;
            redScreen.gameObject.SetActive(false);
            clock = redTime = 0;
        }

        internal void ShowSkillName(UnitActorView caster, string fallbackText)
        {
            if (!layer) return;
            var node = BattleStageView.Node(layer, "SkillName", Vector2.zero);
            node.localPosition = Place(node, caster, FeedbackSlot.SkillTitle, 0, new Vector2(2.4f, .6f));
            var sprite = caster.SuperName;
            var art = sprite ? stage.Draw(node, "Title", sprite, BattleStageLayers.SkillNameTitle, Vector2.zero,
                Vector2.one * Mathf.Min(2.4f / sprite.bounds.size.x, .6f / sprite.bounds.size.y), Color.white) : null;
            var label = sprite ? null : stage.Label(node, fallbackText, BattleStageLayers.SkillNameTitle, Vector2.zero, 26, SandboxWidgets.Gold);
            stage.Animate(node, 1.16f, p =>
            {
                float t = p * 1.16f;
                Color color = art ? Color.white : SandboxWidgets.Gold;
                color.a = t < .12f ? Mathf.Lerp(.1f, 1, t / .12f) : Mathf.Clamp01((1.16f - t) / .4f);
                if (art) art.color = color;
                else label.color = color;
            }, caster, () => Release(node, caster, FeedbackSlot.SkillTitle, 0));
        }

        internal void Word(UnitActorView target, string kind, string fallback, int lane = 0)
        {
            if (!layer) return;
            var slot = kind switch
            {
                "strong" or "weak" => FeedbackSlot.Feet,
                "crit" => FeedbackSlot.Crit,
                "dodge" or "block" => FeedbackSlot.SideFront,
                "counter" or "reflect" => FeedbackSlot.SideBack,
                _ => FeedbackSlot.Status
            };
            int index = slot == FeedbackSlot.Status && kind != null ? StringComparer.Ordinal.GetHashCode(kind) : 0;
            var sprite = kind == null ? null : assets.Word(kind);
            if (kind == "block")
                stage.Effect(assets.Effect("block_shield"), BattleFeedbackRig.Anchor(target, FeedbackSlot.SideFront, layout), 1.7f, target.Facing);
            if (!sprite)
            {
                Float(target, fallback, SandboxWidgets.Gold, 1 + lane, slot, index);
                return;
            }
            const float peak = 1.1f;
            float scale = Mathf.Min(1f, Mathf.Min(1.20f / sprite.bounds.size.x, .46f / sprite.bounds.size.y)) / peak;
            if (slot == FeedbackSlot.Feet) scale *= layout.elementScale * .01f;
            var word = stage.Draw(layer, kind, sprite, BattleStageLayers.FeedbackWord, Vector2.zero, Vector2.one, Color.white);
            Pop(word.transform, target, slot, index, (Vector2)sprite.bounds.size * scale, scale,
                alpha => word.color = new Color(1, 1, 1, alpha), peak);
        }

        internal void Number(UnitActorView target, string palette, string text, Color fallbackColor,
            float scale = .62f, int lane = 0, bool shieldHead = false)
        {
            if (!layer) return;
            var channel = shieldHead ? FeedbackSlot.ShieldDigit : palette == "green" ? FeedbackSlot.HealDigit : FeedbackSlot.DamageDigit;
            var glyphs = new List<Sprite>();
            if (shieldHead)
            {
                var head = assets.Hud($"num_{palette}_head");
                if (head) glyphs.Add(head);
            }
            foreach (char ch in text)
            {
                string key = ch == '-' ? "minus" : ch == '+' ? "plus" : ch >= '0' && ch <= '9' ? ch.ToString() : null;
                var spr = key != null ? assets.Hud($"num_{palette}_{key}") : null;
                if (!spr) { Float(target, (shieldHead ? "护盾 " : "") + text, fallbackColor, lane, channel); return; }
                glyphs.Add(spr);
            }
            var node = BattleStageView.Node(layer, "Digits", Vector2.zero);
            var renderers = new List<SpriteRenderer>(glyphs.Count);
            float totalWidth = 0, height = 0;
            const float overlap = .06f;
            for (int i = 0; i < glyphs.Count; i++)
            {
                totalWidth += glyphs[i].bounds.size.x - (i > 0 ? overlap : 0);
                height = Mathf.Max(height, glyphs[i].bounds.size.y);
            }
            float cursorX = -totalWidth * .5f;
            for (int i = 0; i < glyphs.Count; i++)
            {
                float w = glyphs[i].bounds.size.x;
                var sr = stage.Draw(node, "G", glyphs[i], BattleStageLayers.FeedbackNumber + i,
                    new Vector2(cursorX + w * .5f, 0), Vector2.one, Color.white);
                renderers.Add(sr);
                cursorX += w - overlap;
            }
            const float peak = 1.16f;
            scale = Mathf.Min(scale, Mathf.Min(1.72f / totalWidth, .46f / height) / peak);
            if (channel == FeedbackSlot.DamageDigit) scale *= layout.digitScale * .01f;
            Pop(node, target, channel, 0, new Vector2(totalWidth, height) * scale, scale, alpha =>
            {
                var c = new Color(1, 1, 1, alpha);
                foreach (var sr in renderers) sr.color = c;
            }, peak);
        }

        // Reserve the whole animation envelope. Repeated hits replace their prior pulse immediately,
        // but let Animate finish its own overlay accounting and destruction.
        Vector2 Place(Transform node, UnitActorView target, FeedbackSlot slot, int index, Vector2 size)
        {
            var key = (target, slot, index);
            if (active.TryGetValue(key, out var previous))
            {
                if (previous.node && previous.node != node) previous.node.gameObject.SetActive(false);
                active.Remove(key);
            }
            Vector2 anchor = BattleFeedbackRig.Anchor(target, slot, layout);
            size += new Vector2(.04f, .04f);
            if (slot == FeedbackSlot.ShieldDigit && active.TryGetValue((target, FeedbackSlot.Combo, 0), out var summary))
                anchor = new Vector2(summary.bounds.center.x, summary.bounds.yMin - size.y / 2 - .04f);
            Rect best = default;
            float least = float.MaxValue;
            // Keep the preferred slot unless a nearby popup is already using it.
            for (int i = 0; i < 5; i++)
            {
                float dy = ((i + 1) / 2) * (i % 2 == 0 ? -.62f : .62f);
                var rect = new Rect(0, 0, size.x, size.y);
                float x = Mathf.Clamp(anchor.x, -4.68f + size.x / 2, 4.68f - size.x / 2);
                // Leave room for the centered round / team strip.
                float ceiling = Mathf.Abs(x) < 1.82f + size.x / 2 ? 2.24f : 2.55f;
                rect.center = new Vector2(x, Mathf.Clamp(anchor.y + dy, -2.55f + size.y / 2, ceiling - size.y / 2));
                float overlap = 0;
                foreach (var other in active.Values)
                {
                    if (!rect.Overlaps(other.bounds)) continue;
                    var intersection = Vector2.Min(rect.max, other.bounds.max) - Vector2.Max(rect.min, other.bounds.min);
                    overlap += intersection.x * intersection.y;
                }
                if (overlap >= least) continue;
                best = rect;
                least = overlap;
                if (least == 0) break;
            }
            active[key] = (node, best);
            return best.center;
        }

        void Release(Transform node, UnitActorView target, FeedbackSlot slot, int index)
        {
            var key = (target, slot, index);
            if (active.TryGetValue(key, out var current) && current.node == node) active.Remove(key);
        }

        bool BeginStatusPop(UnitActorView target, Stat stat, bool up)
        {
            var key = (target, stat, up);
            if (statusPopEnds.TryGetValue(key, out double end) && clock < end) return false;
            statusPopEnds[key] = clock + PopDuration;
            return true;
        }

        internal void StatusWord(UnitActorView target, Stat stat)
        {
            if (BeginStatusPop(target, stat, true))
                Word(target, UnitActorView.SpecialKey(stat), BattlePlaybackController.StatName(stat), lane: 1);
        }

        internal void Buff(UnitActorView target, Stat stat, bool up)
        {
            if (!layer || !BeginStatusPop(target, stat, up)) return;
            var icon = stat switch
            {
                Stat.PAtkFlat => Stat.PAtk, Stat.PDefFlat => Stat.PDef, Stat.MAtkFlat => Stat.MAtk,
                Stat.MDefFlat => Stat.MDef, Stat.SAtkFlat => Stat.SAtk, Stat.SDefFlat => Stat.SDef, _ => stat
            };
            string dir = up ? "up" : "dn";
            var spr = icon >= Stat.PAtk && icon <= Stat.Taunt && icon != Stat.Speed
                ? assets.Hud($"buff_pop_{(int)icon}_{dir}") : null;
            if (!spr)
            {
                string suffix = icon <= Stat.DamageReduce || icon is Stat.AllStats or Stat.DamageUp ? (up ? "↑" : "↓") : "";
                Float(target, BattlePlaybackController.StatName(stat) + suffix, up ? SandboxWidgets.Gold : Color.cyan,
                    1, FeedbackSlot.Status, (int)stat);
                return;
            }
            if (!pendingBuffs.TryGetValue(target, out var group))
                pendingBuffs.Add(target, group = new());
            group.Add((spr, up));
        }

        // Batch one playback tick per actor. Reserve the entire block, so collision handling
        // cannot move one icon out of its row. Center the final partial row independently.
        void DrawBuffs(UnitActorView target, List<(Sprite sprite, bool up)> group)
        {
            var root = BattleStageView.Node(layer, "Buffs", Vector2.zero);
            if (outgoingBuff.TryGetValue(target, out var older) && older) older.gameObject.SetActive(false);
            if (latestBuff.TryGetValue(target, out var previous) && previous) outgoingBuff[target] = previous;
            latestBuff[target] = root;
            float factor = layout.buffScale * .01f;
            float gap = Mathf.Max(layout.buffGap * .01f, .44f * factor);
            float pitch = .70f * factor;
            int rows = (group.Count + 2) / 3;
            // Attribute arrows are attached to the body. Never move them into a free
            // floating-number lane when damage and status changes arrive together.
            var offset = new Vector2(target.Facing * layout.buffX, layout.buffY) * .01f;
            var icons = new (SpriteRenderer art, float scale, Vector2 pos, float travel)[group.Count];
            for (int i = 0; i < icons.Length; i++)
            {
                var (spr, up) = group[i];
                int columns = Math.Min(3, group.Count - i / 3 * 3);
                var pos = new Vector2(target.Facing * (i % 3 - (columns - 1) * .5f) * gap,
                    (i / 3 - (rows - 1) * .5f) * pitch);
                var art = stage.Draw(root, "BuffPop", spr, BattleStageLayers.FeedbackBuff + i, pos, Vector2.one, Color.white);
                icons[i] = (art, .5f * factor, pos, up ? .30f : -.30f);
            }
            float displacedAt = -1;
            const float frames = 38;
            stage.Animate(root, frames / 24f, progress =>
            {
                root.localPosition = target.BodyAnchor + offset;
                float frame = progress * frames;
                float alpha = frame < 3 ? Mathf.Lerp(.2f, 1, frame / 3) : Mathf.Clamp01((frames - frame) / 10);
                float travel = 1 - Mathf.Pow(1 - Mathf.Clamp01((frame - 3) / 25), 2);
                if (latestBuff.TryGetValue(target, out var current) && current != root && displacedAt < 0)
                    displacedAt = frame;
                // Separate consecutive waves immediately; finish the older wave at the body edge.
                float displaced = displacedAt < 0 ? 0 : Mathf.Lerp(.72f, 1f, (frame - displacedAt) / 30);
                alpha *= 1 - displaced * .5f;
                foreach (var icon in icons)
                {
                    icon.art.transform.localScale = Vector3.one * icon.scale;
                    icon.art.transform.localPosition = icon.pos + Vector2.up *
                        Mathf.Lerp(icon.travel * travel, Mathf.Sign(icon.travel) * Mathf.Max(target.BodyHeightUnits * .5f, 1.06f * factor), displaced);
                    icon.art.color = new Color(1, 1, 1, alpha);
                }
            }, target);
        }

        internal void Float(UnitActorView target, string value, Color color, int lane = 0) =>
            Float(target, value, color, lane, FeedbackSlot.Status, lane);

        void Float(UnitActorView target, string value, Color color, int lane, FeedbackSlot slot, int index = 0)
        {
            if (!layer) return;
            var node = BattleStageView.Node(layer, "Feedback", Vector2.zero);
            int size = lane == 0 ? 34 : 25;
            var shadow = stage.Label(node, value, BattleStageLayers.FeedbackShadow, new Vector2(.022f, -.022f), size, Color.black);
            var label = stage.Label(node, value, BattleStageLayers.FeedbackNumber, Vector2.zero, size, color);
            label.fontStyle = shadow.fontStyle = FontStyle.Bold;
            Pop(node, target, slot, index, new Vector2(Mathf.Min(2.4f, value.Length * size * .01f), size * .012f), 1, alpha =>
            {
                color.a = alpha;
                label.color = color;
                shadow.color = new Color(.08f, .025f, .05f, .95f * alpha);
            });
        }

        void Pop(Transform node, UnitActorView target, FeedbackSlot slot, int index, Vector2 bounds,
            float size, Action<float> fade, float peak = 1.1f)
        {
            Vector2 origin = Place(node, target, slot, index, bounds * peak + Vector2.up * PopLift)
                - Vector2.up * (PopLift / 2);
            stage.Animate(node, PopDuration, progress =>
            {
                float scale = progress < .11f ? Mathf.Lerp(.48f, peak, progress / .11f)
                    : progress < .20f ? Mathf.Lerp(peak, 1.0f, (progress - .11f) / .09f) : 1.0f;
                node.localScale = Vector3.one * (scale * size);
                float lift = PopLift * Mathf.SmoothStep(0, 1, progress);
                node.localPosition = origin + Vector2.up * lift;
                float alpha = progress < .72f ? 1f : Mathf.Clamp01((1f - progress) / .28f);
                fade(alpha);
            }, target, () => Release(node, target, slot, index));
        }

        void RetirePulse(UnitActorView target, FeedbackSlot channel)
        {
            if (active.Remove((target, channel, 0), out var pulse) && pulse.node)
                pulse.node.gameObject.SetActive(false);
        }

        internal void ShowMultiHit(UnitActorView target, int hitCount, int totalHp, int totalShield, bool last)
        {
            if (!layer) return;
            if (last)
            {
                if (totalHp > 0) RetirePulse(target, FeedbackSlot.DamageDigit);
                if (totalShield > 0) RetirePulse(target, FeedbackSlot.ShieldDigit);
            }
            const float peak = 1.12f;
            float hold = layout.holdMs * .001f;
            if (!combos.TryGetValue(target.Id, out var combo))
            {
                combo = new Combo { Root = BattleStageView.Node(layer, "Combo", Vector2.zero) };
                combos.Add(target.Id, combo);
                stage.AddAnimation(delta =>
                {
                    combo.Age += delta;
                    if (combo.Age >= hold + .25f)
                    {
                        Release(combo.Root, target, FeedbackSlot.Combo, 0);
                        if (combos.TryGetValue(target.Id, out var current) && current == combo) combos.Remove(target.Id);
                        combo.Root.gameObject.SetActive(false);
                        UnityEngine.Object.Destroy(combo.Root.gameObject);
                        return false;
                    }
                    float fade = Mathf.Clamp01((combo.Age - hold) / .25f);
                    combo.Root.localPosition = combo.Origin + Vector2.left * (.20f * fade);
                    combo.Root.localScale = new Vector3(Mathf.Lerp(peak, 1f, combo.Age / .12f), 1f, 1f) * combo.Scale;
                    foreach (var part in combo.Parts) part.color = new Color(1, 1, 1, 1 - fade);
                    return true;
                });
            }

            combo.Age = 0;
            int used = 0, start = 0;
            float x = 0, widest = 0, tallest = 0;
            void Add(Sprite sprite, float scale)
            {
                if (!sprite) return;
                if (used == combo.Parts.Count)
                    combo.Parts.Add(stage.Draw(combo.Root, "Glyph", sprite, BattleStageLayers.MultiHitCombo, Vector2.zero, Vector2.one, Color.white));
                var part = combo.Parts[used++];
                part.sprite = sprite;
                part.color = Color.white;
                part.transform.localScale = Vector3.one * scale;
                float width = sprite.bounds.size.x * scale;
                tallest = Mathf.Max(tallest, sprite.bounds.size.y * scale);
                part.transform.localPosition = Vector2.right * (x + width / 2);
                x += width;
            }
            void Digits(string prefix, int value, float scale)
            {
                foreach (char digit in value.ToString()) Add(assets.Hud(prefix + digit), scale);
            }
            void CenterRow(float y)
            {
                widest = Mathf.Max(widest, x);
                for (; start < used; start++)
                    combo.Parts[start].transform.localPosition += new Vector3(-x / 2, y);
                x = 0;
            }

            float title = layout.titleScale * .01f, total = layout.totalScale * .01f;
            float halfGap = layout.rowGap * .005f;
            Digits("hit_num_", hitCount, title);
            Add(assets.Hud("multihit_word"), title);
            CenterRow(halfGap);
            if (totalHp > 0) Digits("total_hp_", totalHp, total);
            else if (totalShield > 0)
            {
                Add(assets.Hud("num_shield_head"), total);
                Digits("total_sp_", totalShield, total);
            }
            CenterRow(-halfGap);
            combo.Scale = Mathf.Min(1f, layout.comboWidth * .01f / Mathf.Max(widest, .01f));
            combo.Root.localScale = new Vector3(peak, 1f, 1f) * combo.Scale;
            combo.Origin = Place(combo.Root, target, FeedbackSlot.Combo, 0,
                new Vector2(widest * peak, tallest + 2 * halfGap) * combo.Scale);
            combo.Root.localPosition = combo.Origin;
            for (; used < combo.Parts.Count; used++) combo.Parts[used].sprite = null;
            if (last && totalHp > 0 && totalShield > 0)
                Number(target, "shield", "-" + totalShield, Color.cyan, .56f, -1, true);
        }

        internal void FlashRedScreen()
        {
            // Multi-hit timelines invoke this once per pulse; collapse same-burst calls so the edge flash does not strobe.
            if (!layer || !layer.gameObject.activeSelf || clock - lastRedFlash < .14) return;
            if (!redScreen.sprite) redScreen.sprite = assets.Hud("red_screen");
            if (!redScreen.sprite) return;
            lastRedFlash = clock;
            redTime = .16f;
            redScreen.color = new Color(1, 1, 1, .95f);
            redScreen.gameObject.SetActive(true);
        }

        internal void Tick(float delta)
        {
            if (redTime > 0)
            {
                redTime = Mathf.Max(0, redTime - delta);
                redScreen.color = new Color(1, 1, 1, .95f * redTime / .16f);
                if (redTime == 0) redScreen.gameObject.SetActive(false);
            }
            foreach (var pair in pendingBuffs) DrawBuffs(pair.Key, pair.Value);
            pendingBuffs.Clear();
            clock += delta;
        }
    }

    /// <summary>
    /// Fixed feedback channels relative to each actor. Centered channels (digits/banners) stay on the
    /// unit's own center line; side channels multiply horizontal offsets by Facing, so team B is a
    /// mirror of team A instead of popping toward the wrong screen edge.
    /// </summary>
    internal enum FeedbackSlot
    {
        Feet,
        DamageDigit,
        ShieldDigit,
        HealDigit,
        Crit,
        SideFront,
        SideBack,
        Status,
        Combo,
        SkillTitle
    }

    internal static class BattleFeedbackRig
    {
        internal static Vector2 Anchor(UnitActorView actor, FeedbackSlot slot, BattleFeedbackLayout layout)
        {
            float facing = actor.Facing;
            Vector2 feet = actor.Feet;
            float headY = feet.y + actor.BarOffsetY;
            float hitY = Mathf.Min(feet.y + Mathf.Max(.72f, actor.BarOffsetY * .78f), 1.52f);
            return slot switch
            {
                FeedbackSlot.Feet => feet + new Vector2(facing * layout.elementX, layout.elementY) * .01f,
                FeedbackSlot.DamageDigit => new Vector2(feet.x + facing * layout.digitX * .01f, hitY + layout.digitY * .01f),
                FeedbackSlot.ShieldDigit => new Vector2(feet.x, hitY + .62f),
                FeedbackSlot.HealDigit => new Vector2(feet.x, hitY - .62f),
                FeedbackSlot.Crit => new Vector2(feet.x + facing * 1.52f, hitY),
                FeedbackSlot.SideFront => new Vector2(feet.x + facing * .78f, hitY - .62f),
                FeedbackSlot.SideBack => new Vector2(feet.x - facing * .78f, hitY - .62f),
                FeedbackSlot.Status => new Vector2(feet.x - facing * 1.14f, hitY + .62f),
                FeedbackSlot.Combo => new Vector2(feet.x + facing * layout.comboX * .01f, hitY + layout.comboY * .01f),
                FeedbackSlot.SkillTitle => new Vector2(Mathf.Clamp(feet.x, -3.48f, 3.48f), Mathf.Min(headY + .24f, 2.15f)),
                _ => actor.Center
            };
        }
    }
}
