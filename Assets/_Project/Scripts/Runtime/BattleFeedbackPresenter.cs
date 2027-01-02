using System;
using System.Collections.Generic;
using Aoqi.Core;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;

namespace Aoqi.Runtime
{
    // === SECTION MAP ===
    // Lifecycle / Words & digits / Buffs / Motion / Combo / RedScreenRes / Feedback anchors
    /// <summary>
    /// Actor-local verdicts and bubbles, stage-local combo boards, Flash status timelines,
    /// damage digits, multi-hit combo counter, super skill name banner, and critical red-screen flash.
    /// World feedback can be muted for cutins. RedScreenRes belongs to the independent FightingTop layer.
    /// </summary>
    internal sealed class BattleFeedbackPresenter
    {
        const float FlashFps = 25f;
        const float DigitExitLift = .70f;
        readonly BattleStageView stage;
        readonly ExternalAssetProvider assets;
        readonly SandboxWidgets ui;
        readonly RectTransform fightingTop;
        readonly List<(Image image, object owner, double end)> flashes = new();
        readonly List<Transform> comboBoards = new();
        readonly Dictionary<UnitActorView, Transform> bubbles = new();
        internal BattleStatusFeedback Status { get; private set; }
        BattleFeedbackLayout layout;
        Transform layer;
        double clock;

        internal BattleFeedbackPresenter(BattleStageView stage, Transform hudRoot, SandboxWidgets ui, ExternalAssetProvider assets)
        {
            this.stage = stage;
            this.assets = assets;
            this.ui = ui;
            fightingTop = ui.Box(hudRoot, "FightingTop", 0, 0, 0, 0);
            SandboxWidgets.Stretch(fightingTop);
        }

        internal void BindBoard(Transform board)
        {
            layout = BattleFeedbackLayout.Load();
            Status = new BattleStatusFeedback(stage, assets, layout);
            layer = BattleStageView.Node(board, "BattleFeedback", Vector2.zero);
        }

        // Keep the avatar's local coordinates while allowing a cutin to mute the whole channel.
        internal Transform CreateActorLayer(string id, Vector2 feet) => BattleStageView.Node(layer, id, feet);

        internal void SetCutinMuted(bool muted)
        {
            if (layer) layer.gameObject.SetActive(!muted);
        }

        internal void Reset()
        {
            SetCutinMuted(false);
            comboBoards.Clear();
            bubbles.Clear();
            Status?.Reset();
            ClearFlashes();
            clock = 0;
        }

        internal void ShowSkillName(UnitActorView caster, string fallbackText)
        {
            if (!layer) return;
            var node = BattleStageView.Node(caster.FeedbackRoot, "SkillName", BattleFeedbackRig.Top(caster));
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

        static int WordOrder(FeedbackSlot slot) => slot switch
        {
            FeedbackSlot.DamageDigit => BattleStageLayers.FeedbackNumber,
            FeedbackSlot.Feet => BattleStageLayers.ElementWord,
            FeedbackSlot.Crit => BattleStageLayers.CriticalWord,
            _ => BattleStageLayers.FeedbackWord
        };

        internal void Word(UnitActorView target, string kind)
        {
            if (!layer) return;
            bool divine = kind.StartsWith("strong_", StringComparison.Ordinal);
            var slot = (divine ? "strong" : kind) switch
            {
                "strong" or "weak" => FeedbackSlot.Feet,
                "crit" => FeedbackSlot.Crit,
                "immune" => FeedbackSlot.Center,
                "dodge" or "block" => FeedbackSlot.SideFront,
                "counter" or "reflect" => FeedbackSlot.SideBack,
                _ => FeedbackSlot.Center
            };
            var sprite = assets.Word(kind);
            if (divine && !sprite) { sprite = assets.Word("strong"); divine = false; }
            if (kind == "block") BlockShield(target);
            if (!sprite) return;
            float scale = 1f;
            // An older external pack can still have the 4x lettering. Keep it within the HUD.
            scale = Mathf.Min(scale, Mathf.Min(1.20f / sprite.bounds.size.x, .47f / sprite.bounds.size.y));
            if (slot == FeedbackSlot.Feet) scale *= layout.elementScale * .01f;
            int order = WordOrder(slot);
            var word = stage.Draw(target.FeedbackRoot, kind, sprite, order, Vector2.zero, Vector2.one, Color.white);
            var bounds = (Vector2)sprite.bounds.size * scale;
            // Effect5/6/7 and 10000/10001 are not centered on their registration point.
            // Position each instance independently, including repeats on the same bubble track.
            Vector2 offset = kind switch
            {
                "strong" => new Vector2(.35f, -16.35f),
                "weak" => new Vector2(0, -15),
                "crit" or "block" => new Vector2(.45f, -.5f),
                "dodge" => new Vector2(0, -.6f),
                _ => divine ? new Vector2(4.45f, -21.5f) : Vector2.zero
            };
            Vector2 center = BattleFeedbackRig.Anchor(target, slot, layout) + offset * (.01f * scale);
            Vector2 edge = target.Feet + center - bounds * .5f;
            word.transform.localPosition = (Vector2)Vector2Int.RoundToInt(edge * 100f) * .01f + bounds * .5f - target.Feet;
            word.transform.localScale = Vector3.one * scale;
            EffectMovie(target, word.transform, alpha => word.color = new Color(1, 1, 1, alpha));
        }

        void BlockShield(UnitActorView target)
        {
            var first = assets.Hud("block_shield_0");
            Vector2 center = BattleFeedbackRig.Anchor(target, FeedbackSlot.Center, layout);
            if (!first)
            {
                stage.Effect(assets.Effect("block_shield"), target.Feet + center, 1.38f, 1, BattleStageLayers.BlockShield);
                return;
            }
            var shield = stage.Draw(target.FeedbackRoot, "BlockShield", first, BattleStageLayers.BlockShield,
                center, Vector2.one, Color.white);
            int last = -1;
            EffectMovie(target, shield.transform, alpha => shield.color = new Color(1, 1, 1, alpha), frame =>
            {
                // Effect10 has no stop script. Frames 1..14 hold in pairs, F15 lasts one tick.
                int index = frame % 15 / 2;
                if (index == last) return;
                last = index;
                shield.sprite = assets.Hud("block_shield_" + index);
                shield.transform.localPosition = center + (index >= 5 ? Vector2.right * .01f : Vector2.zero);
            });
        }

        static float Ease(float t) => 1 - (1 - t) * (1 - t);

        void EffectMovie(UnitActorView target, Transform node, Action<float> fade, Action<int> draw = null)
        {
            bool visible = target.VisibleForFeedback;
            int frames = visible ? 29 : 24;
            stage.Animate(node, frames / FlashFps, progress =>
            {
                float f = frames * progress;
                float alpha = !visible ? 1 - Ease(progress) : f < 3 ? .1f + .9f * Ease(f / 3)
                    : 1 - Ease(Mathf.Clamp01((f - 19) / 10));
                fade(alpha);
                draw?.Invoke(Mathf.FloorToInt(f + .0001f));
            }, visible ? target : null);
        }

        internal void Number(UnitActorView target, string palette, string text, Color fallbackColor, bool shieldHead = false, int harmSource = -1)
        {
            if (!layer) return;
            var bg = assets.Hud("num_" + palette + "_bg");
            if (!bg && palette is ("grass" or "water" or "fire" or "dark" or "light"))
                palette = "red"; // Pre-P3 external packs.
            var glyphs = new List<Sprite>();
            if (shieldHead)
            {
                var head = assets.Hud($"num_{palette}_head");
                if (head) glyphs.Add(head);
            }
            // NumberUtil.genArtNum applies spacing only between actual digits.
            int firstDigit = glyphs.Count + (text.Length > 0 && text[0] is '+' or '-' ? 1 : 0);
            foreach (char ch in text)
            {
                string key = ch == '-' ? "minus" : ch == '+' ? "plus" : ch >= '0' && ch <= '9' ? ch.ToString() : null;
                var spr = key != null ? assets.Hud($"num_{palette}_{key}") : null;
                if (!spr)
                {
                    // A damaged number atlas must not hide actual HP loss.
                    var label = stage.Label(target.FeedbackRoot, text, BattleStageLayers.FeedbackNumber,
                        Vector2.zero, 34, fallbackColor);
                    AnimateDigits(label.transform, target, 1, a => label.color = new Color(fallbackColor.r, fallbackColor.g, fallbackColor.b, a));
                    return;
                }
                glyphs.Add(spr);
            }
            var node = BattleStageView.Node(target.FeedbackRoot, "Digits", Vector2.zero);
            var renderers = new List<SpriteRenderer>(glyphs.Count);

            float totalWidth = 0, height = 0;
            const float overlap = .04f; // Flash spacing -2 px at 2x density.
            for (int i = 0; i < glyphs.Count; i++)
            {
                totalWidth += glyphs[i].bounds.size.x - (i > firstDigit ? overlap : 0);
                height = Mathf.Max(height, glyphs[i].bounds.size.y);
            }
            if (bg)
            {
                // addArtNumBackground sets the Flash origin at x=40 and stretches only X.
                var (left, width, centerY) = palette switch
                {
                    "grass" => (56.25f, 88f, 20.5f), "water" => (53.8f, 86.7f, 12.9f),
                    "fire" => (54.2f, 84f, 18.25f), "light" => (52.15f, 80f, 19.95f),
                    _ => (51.1f, 100.45f, 14.65f)
                };
                renderers.Add(stage.Draw(node, "NumberBackground", bg, BattleStageLayers.FeedbackNumber - 1,
                    new Vector2(.8f + totalWidth * (.5f - left / width), centerY * .02f),
                    new Vector2(totalWidth / bg.bounds.size.x, 1), Color.white));
            }
            // BattleAvatar.getSpriteGroup attaches BuffHarm to the signed strip, not the avatar.
            var harm = harmSource >= 0 ? assets.Effect("BuffHarm" + harmSource)?.Frames[0] : null;
            if (harm) totalWidth += harm.bounds.size.x + .04f;
            float cursorX = -totalWidth * .5f;
            if (harm)
            {
                renderers.Add(stage.Draw(node, "BuffHarm", harm, BattleStageLayers.FeedbackNumber,
                    Vector2.right * (cursorX - harm.bounds.min.x), Vector2.one, Color.white));
                cursorX += harm.bounds.size.x + .04f;
            }
            for (int i = 0; i < glyphs.Count; i++)
            {
                float w = glyphs[i].bounds.size.x;
                var sr = stage.Draw(node, "G", glyphs[i], BattleStageLayers.FeedbackNumber + i,
                    new Vector2(cursorX + w * .5f, height * .5f), Vector2.one, Color.white);
                renderers.Add(sr);
                cursorX += w - (i >= firstDigit ? overlap : 0);
            }
            float scale = harm ? .5f : Mathf.Min(.5f, 1.72f / totalWidth);
            scale *= layout.digitScale * .01f;
            AnimateDigits(node, target, scale, alpha =>
            {
                var c = new Color(1, 1, 1, alpha);
                foreach (var sr in renderers) sr.color = c;
            });
        }

        void AnimateDigits(Transform node, UnitActorView target, float size,
            Action<float> fade)
        {
            // BattleAvatar.showBubble uses ONE layer per target for HP, shield and healing.
            // Sort whole numbers, so a retiring glyph cannot interleave with the new strip.
            if (bubbles.TryGetValue(target, out var old) && old)
                old.GetComponent<SortingGroup>().sortingOrder = BattleStageLayers.FeedbackNumber - 1;
            node.gameObject.AddComponent<SortingGroup>().sortingOrder = BattleStageLayers.FeedbackNumber;
            bubbles[target] = node;
            var origin = BattleFeedbackRig.Anchor(target, FeedbackSlot.DamageDigit, layout);
            node.localPosition = origin;
            node.localScale = Vector3.one * (.5f * size);
            target.PushOverlayHide();
            float frame = 0, alpha = 1, exitAlpha = 1;
            Transform latest = node;
            stage.AddAnimation(delta =>
            {
                // Flash retargets every older bubble from its current height and opacity on each hit.
                bubbles.TryGetValue(target, out var current);
                if (latest != current)
                {
                    latest = current;
                    frame = 0;
                    origin = node.localPosition;
                    exitAlpha = alpha;
                }
                bool retiring = latest != node;
                frame += delta * FlashFps;
                if (frame + .0001f >= (retiring ? 14 : 30))
                {
                    if (current == node) bubbles.Remove(target);
                    target.PopOverlayHide();
                    node.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(node.gameObject);
                    return false;
                }
                if (retiring)
                {
                    float progress = Ease(frame / 14);
                    alpha = exitAlpha * (1 - progress);
                    node.localPosition = origin + Vector2.up * (DigitExitLift * progress);
                }
                else
                {
                    float scale = frame < 1 ? Mathf.Lerp(.5f, .9f, Ease(frame))
                        : frame < 15 ? Mathf.Lerp(.9f, 1, Ease((frame - 1) / 14)) : Mathf.Lerp(1, .71f, Ease((frame - 15) / 15));
                    node.localScale = Vector3.one * (size * scale);
                    node.localPosition = origin + Vector2.up * (.03f * Ease(Mathf.Min(1, frame)));
                    alpha = 1 - Ease(Mathf.Clamp01((frame - 15) / 15));
                }
                fade(alpha);
                return true;
            });
        }

        internal BattleComboView BeginCombo(UnitActorView target)
        {
            if (!layer) return null;
            // BattleMultiHitEffectUI.setUIDisplayParam uses the current stage Y before clamping.
            // The board stays on the stage when the fighter moves. Bubbles stay on the fighter.
            var start = target.Feet + BattleFeedbackRig.Anchor(target, FeedbackSlot.Combo, layout);
            foreach (var other in comboBoards)
            {
                if (!Mathf.Approximately(other.localPosition.y, start.y)) continue;
                start.y -= .30f;
                break;
            }
            var root = BattleStageView.Node(layer, "Combo", start);
            var combo = new BattleComboView(stage, assets, layout, root, start);
            comboBoards.Add(root);
            target.PushOverlayHide();
            stage.AddAnimation(delta =>
            {
                if (combo.Tick(delta)) return true;
                target.PopOverlayHide();
                comboBoards.Remove(root);
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
                return false;
            });
            return combo;
        }

        // RedScreenRes #500: frame 1 places #499, frame 2 removes it. One instance
        // per attack command for criticals and one per damaged target for combos.
        internal void FlashRedScreen(object owner)
        {
            int slot = -1;
            for (int i = 0; i < flashes.Count; i++)
            {
                if (flashes[i].owner == owner) { slot = i; break; }
                if (flashes[i].owner == null) slot = i;
            }
            if (slot < 0)
            {
                var sprite = assets.Hud("red_screen");
                if (!sprite) return;
                var image = ui.Panel(fightingTop, Color.white, 0, 0, 0, 0);
                image.name = "RedScreenRes";
                SandboxWidgets.Stretch(image.rectTransform);
                image.sprite = sprite;
                slot = flashes.Count;
                flashes.Add((image, null, 0));
            }
            var flash = flashes[slot].image;
            flash.gameObject.SetActive(true);
            flashes[slot] = (flash, owner, clock + 1d / FlashFps);
        }

        // Playback may process several timeline steps per rendered frame. Expire only
        // previous frames' flashes here, so even a 4x step crossing F1 and F2 draws F1.
        internal void BeginPlaybackFrame(float delta) => ExpireFlashes(clock + delta);
        internal void ClearFlashes() => ExpireFlashes(double.PositiveInfinity);

        void ExpireFlashes(double now)
        {
            for (int i = 0; i < flashes.Count; i++)
            {
                var (image, owner, end) = flashes[i];
                if (owner == null || now + 1e-6 < end) continue;
                image.gameObject.SetActive(false);
                flashes[i] = (image, null, 0);
            }
        }

        internal void Tick(float delta)
        {
            Status?.Tick(delta);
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
        Center,
        DamageDigit,
        Crit,
        SideFront,
        SideBack,
        Combo
    }

    internal static class BattleFeedbackRig
    {
        internal static Vector2 Top(UnitActorView actor) =>
            new(actor.Facing * actor.FeedbackBounds.center.x, actor.FeedbackBounds.yMax);

        // Offsets in the avatar's unmirrored display layer. Only the midpoint is mirrored.
        internal static Vector2 Anchor(UnitActorView actor, FeedbackSlot slot, BattleFeedbackLayout layout)
        {
            float facing = actor.Facing;
            Rect body = actor.FeedbackBounds;
            var center = new Vector2(facing * body.center.x, body.center.y);
            var top = Top(actor);
            float front = facing > 0 ? body.xMax : body.xMin;
            return slot switch
            {
                FeedbackSlot.Feet => new Vector2(facing * layout.elementX, layout.elementY) * .01f,
                FeedbackSlot.Center => center,
                FeedbackSlot.DamageDigit => top + new Vector2(facing * layout.digitX, layout.digitY) * .01f,
                FeedbackSlot.Crit => new Vector2(front, top.y),
                FeedbackSlot.SideFront => new Vector2(front, center.y),
                FeedbackSlot.SideBack => new Vector2(facing > 0 ? body.xMin : body.xMax, center.y),
                FeedbackSlot.Combo => top + new Vector2(facing * layout.comboX, layout.comboY) * .01f,
                _ => center
            };
        }
    }
}
