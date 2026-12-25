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
        const float PopDuration = 1.38f;

        readonly BattleStageView stage;
        readonly ExternalAssetProvider assets;
        readonly Image redScreen;
        readonly List<(double time, Action pulse)> pending = new();
        readonly Dictionary<string, Combo> combos = new();
        readonly Dictionary<(UnitActorView target, Stat stat, bool up), double> statusPopEnds = new();
        Transform layer;
        double clock;
        float redTime;

        sealed class Combo
        {
            internal Transform Root;
            internal readonly List<SpriteRenderer> Parts = new();
            internal Vector2 Origin;
            internal float Age;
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
            layer = BattleStageView.Node(board, "BattleFeedback", Vector2.zero);
        }

        internal void SetCutinMuted(bool muted)
        {
            if (layer) layer.gameObject.SetActive(!muted);
        }

        internal void Reset()
        {
            pending.Clear();
            combos.Clear();
            statusPopEnds.Clear();
            redScreen.gameObject.SetActive(false);
            clock = redTime = 0;
        }

        internal void ShowSkillName(UnitActorView caster, string fallbackText)
        {
            if (!stage.Board) return;
            Vector2 pos = caster.Home + Vector2.up * (caster.BarOffsetY + .24f);
            pos.y = Mathf.Min(pos.y, 2.15f);
            var node = BattleStageView.Node(stage.Board, "SkillName", pos);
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
            }, caster);
        }

        internal void Word(UnitActorView target, string kind, string fallback, int lane = 0)
        {
            if (!layer) return;
            Vector2? anchor = kind switch
            {
                "strong" or "weak" => target.Home + Vector2.up * .22f,
                "crit" => target.Center + new Vector2(target.Facing * .26f, .34f),
                "dodge" or "block" => target.Center + Vector2.right * (target.Facing * .34f),
                "counter" => target.Center - Vector2.right * (target.Facing * .30f),
                _ => null
            };
            var sprite = assets.Word(kind);
            if (kind == "block")
                stage.Effect(assets.Effect("block_shield"), target.Center + Vector2.right * (target.Facing * .35f), 1.7f, target.Facing);
            if (!sprite)
            {
                Float(target, fallback, SandboxWidgets.Gold, 1 + lane, anchor);
                return;
            }
            const float peak = 1.1f;
            float scale = Mathf.Min(1f, Mathf.Min(1.45f / sprite.bounds.size.x, .66f / sprite.bounds.size.y)) / peak;
            var word = stage.Draw(layer, kind, sprite, BattleStageLayers.FeedbackWord, Vector2.zero, Vector2.one, Color.white);
            Pop(word.transform, target, 1 + lane, scale, alpha => word.color = new Color(1, 1, 1, alpha), anchor, peak);
        }

        internal void Number(UnitActorView target, string palette, string text, Color fallbackColor,
            float scale = .62f, int lane = 0, bool shieldHead = false)
        {
            if (!layer) return;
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
                if (!spr) { Float(target, (shieldHead ? "护盾 " : "") + text, fallbackColor, lane); return; }
                glyphs.Add(spr);
            }
            var node = BattleStageView.Node(layer, "Digits", Vector2.zero);
            var renderers = new List<SpriteRenderer>(glyphs.Count);
            float totalWidth = 0;
            const float overlap = .06f;
            for (int i = 0; i < glyphs.Count; i++)
                totalWidth += glyphs[i].bounds.size.x - (i > 0 ? overlap : 0);
            float cursorX = -totalWidth * .5f;
            for (int i = 0; i < glyphs.Count; i++)
            {
                float w = glyphs[i].bounds.size.x;
                var sr = stage.Draw(node, "G", glyphs[i], BattleStageLayers.FeedbackNumber + i,
                    new Vector2(cursorX + w * .5f, 0), Vector2.one, Color.white);
                renderers.Add(sr);
                cursorX += w - overlap;
            }
            Pop(node, target, lane, scale, alpha =>
            {
                var c = new Color(1, 1, 1, alpha);
                foreach (var sr in renderers) sr.color = c;
            });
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

        internal bool Buff(UnitActorView target, Stat stat, bool up, int slotIndex = 0)
        {
            if (!layer || stat < Stat.PAtk || stat > Stat.Taunt || stat == Stat.Speed) return false;
            string dir = up ? "up" : "dn";
            var spr = assets.Hud($"buff_pop_{(int)stat}_{dir}");
            if (!spr || !BeginStatusPop(target, stat, up)) return false;
            var node = stage.Draw(layer, "BuffPop", spr, BattleStageLayers.FeedbackBuff + slotIndex, Vector2.zero, Vector2.one, Color.white);
            Vector2 origin = target.Center + new Vector2((slotIndex == 0 ? 0 : (slotIndex % 2 == 1 ? .46f : -.46f)), .18f + (slotIndex / 2) * .30f);
            float travelY = up ? .38f : -.28f;
            stage.Animate(node.transform, PopDuration, progress =>
            {
                float scale = progress < .12f ? Mathf.Lerp(.55f, 1.15f, progress / .12f)
                    : progress < .22f ? Mathf.Lerp(1.15f, 1.0f, (progress - .12f) / .10f) : 1.0f;
                node.transform.localScale = Vector3.one * (.68f * scale);
                node.transform.localPosition = origin + Vector2.up * (travelY * Mathf.SmoothStep(0, 1, progress));
                float alpha = progress < .70f ? 1f : Mathf.Clamp01((1f - progress) / .30f);
                node.color = new Color(1, 1, 1, alpha);
            }, target);
            return true;
        }

        internal void Float(UnitActorView target, string value, Color color, int lane = 0) =>
            Float(target, value, color, lane, null);

        void Float(UnitActorView target, string value, Color color, int lane, Vector2? anchor)
        {
            if (!layer) return;
            var node = BattleStageView.Node(layer, "Feedback", Vector2.zero);
            int size = lane == 0 ? 34 : 25;
            var shadow = stage.Label(node, value, BattleStageLayers.FeedbackShadow, new Vector2(.022f, -.022f), size, Color.black);
            var label = stage.Label(node, value, BattleStageLayers.FeedbackNumber, Vector2.zero, size, color);
            label.fontStyle = shadow.fontStyle = FontStyle.Bold;
            Pop(node, target, lane, 1, alpha =>
            {
                color.a = alpha;
                label.color = color;
                shadow.color = new Color(.08f, .025f, .05f, .95f * alpha);
            }, anchor);
        }

        void Pop(Transform node, UnitActorView target, int lane, float size, Action<float> fade,
            Vector2? anchor = null, float peak = 1.28f)
        {
            Vector2 origin = target.Center;
            if (anchor.HasValue) origin = anchor.Value;
            else origin.y = Mathf.Min(origin.y + .42f, .93f) + lane * .36f;
            stage.Animate(node, PopDuration, progress =>
            {
                float scale = progress < .11f ? Mathf.Lerp(.48f, peak, progress / .11f)
                    : progress < .20f ? Mathf.Lerp(peak, 1.0f, (progress - .11f) / .09f) : 1.0f;
                node.localScale = Vector3.one * (scale * size);
                float lift = .24f * Mathf.SmoothStep(0, 1, Mathf.Min(1, progress * 1.4f))
                    + .10f * Mathf.Sin(Mathf.Min(1, progress * 2.2f) * Mathf.PI);
                node.localPosition = origin + Vector2.up * lift;
                float alpha = progress < .72f ? 1f : Mathf.Clamp01((1f - progress) / .28f);
                fade(alpha);
            }, target);
        }

        internal void ShowMultiHit(UnitActorView target, int hitCount, int totalHp, int totalShield)
        {
            if (!layer) return;
            if (!combos.TryGetValue(target.Id, out var combo))
            {
                Vector2 pos = target.Home + Vector2.up * (target.BarOffsetY + .38f);
                pos.y = Mathf.Clamp(pos.y, -1, 1.82f);
                combo = new Combo { Root = BattleStageView.Node(layer, "Combo", pos), Origin = pos };
                combos.Add(target.Id, combo);
                stage.AddAnimation(delta =>
                {
                    combo.Age += delta;
                    if (combo.Age >= 1.97f)
                    {
                        combos.Remove(target.Id);
                        combo.Root.gameObject.SetActive(false);
                        UnityEngine.Object.Destroy(combo.Root.gameObject);
                        return false;
                    }
                    float fade = Mathf.Clamp01((combo.Age - 1.72f) / .25f);
                    combo.Root.localPosition = combo.Origin + Vector2.left * (.2f * fade);
                    combo.Root.localScale = Vector3.one * Mathf.Lerp(1.45f, 1, combo.Age / .12f);
                    foreach (var part in combo.Parts) part.color = new Color(1, 1, 1, 1 - fade);
                    return true;
                });
            }

            combo.Age = 0;
            combo.Root.localScale = Vector3.one * 1.45f;
            int used = 0, start = 0;
            float x = 0, widest = 0;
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

            Digits("hit_num_", hitCount, .64f);
            Add(assets.Hud("multihit_word"), .64f);
            CenterRow(.27f);
            if (totalHp > 0) Digits("total_hp_", totalHp, .54f);
            if (totalShield > 0)
            {
                if (totalHp > 0) x += .08f;
                Digits("total_sp_", totalShield, .54f);
            }
            CenterRow(-.27f);
            float limit = Mathf.Max(0, 4.8f - widest * .5f * 1.45f);
            combo.Origin.x = Mathf.Clamp(target.Home.x, -limit, limit);
            combo.Root.localPosition = combo.Origin;
            for (; used < combo.Parts.Count; used++) combo.Parts[used].sprite = null;
        }

        internal void Schedule(float delay, Action pulse)
        {
            if (delay <= 0) { pulse(); return; }
            double time = clock + delay;
            int i = pending.Count;
            while (i > 0 && pending[i - 1].time > time) i--;
            pending.Insert(i, (time, pulse));
        }

        internal void FlashRedScreen()
        {
            if (!redScreen.sprite) redScreen.sprite = assets.Hud("red_screen");
            if (!redScreen.sprite) return;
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
            clock += delta;
            while (pending.Count > 0 && pending[0].time <= clock + .00001)
            {
                var pulse = pending[0].pulse;
                pending.RemoveAt(0);
                pulse();
            }
        }
    }
}
