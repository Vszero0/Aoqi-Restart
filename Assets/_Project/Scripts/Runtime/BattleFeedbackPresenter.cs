using System;
using System.Collections.Generic;
using Aoqi.Core;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;

namespace Aoqi.Runtime
{
    // === SECTION MAP ===
    // Lifecycle / Words & digits / Placement / Buffs / Motion / Combo / RedScreenRes / Feedback anchors
    /// <summary>
    /// Dedicated floating combat feedback channel (L4): strict anchor zones, deduplicated status/buff popups,
    /// damage digits, multi-hit combo counter, super skill name banner, and critical red-screen flash.
    /// World feedback can be muted for cutins. RedScreenRes belongs to the independent FightingTop layer.
    /// </summary>
    internal sealed class BattleFeedbackPresenter
    {
        const float FlashFps = 25f;
        const float DigitExitLift = .70f;
        const float PopDuration = .86f;
        const float PopLift = .10f;

        readonly BattleStageView stage;
        readonly ExternalAssetProvider assets;
        readonly SandboxWidgets ui;
        readonly RectTransform fightingTop;
        readonly List<(Image image, object owner, double end)> flashes = new();
        int comboIndex;
        readonly Dictionary<(UnitActorView target, Stat stat, bool up), double> statusPopEnds = new();
        readonly Dictionary<(UnitActorView, FeedbackSlot, int), (Transform node, Rect bounds)> active = new();
        readonly Dictionary<UnitActorView, List<(Sprite sprite, bool up)>> pendingBuffs = new();
        readonly Dictionary<UnitActorView, Transform> latestBuff = new();
        readonly Dictionary<UnitActorView, Transform> outgoingBuff = new();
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
            layer = BattleStageView.Node(board, "BattleFeedback", Vector2.zero);
        }

        internal void SetCutinMuted(bool muted)
        {
            if (layer) layer.gameObject.SetActive(!muted);
        }

        internal void Reset()
        {
            SetCutinMuted(false);
            comboIndex = 0;
            latestBuff.Clear();
            outgoingBuff.Clear();
            pendingBuffs.Clear();
            statusPopEnds.Clear();
            active.Clear();
            ClearFlashes();
            clock = 0;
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
            bool divine = kind != null && kind.StartsWith("strong_", StringComparison.Ordinal);
            var slot = (divine ? "strong" : kind) switch
            {
                "strong" or "weak" => FeedbackSlot.Feet,
                "crit" => FeedbackSlot.Crit,
                "immune" => FeedbackSlot.Center,
                "dodge" or "block" => FeedbackSlot.SideFront,
                "counter" or "reflect" => FeedbackSlot.SideBack,
                _ => FeedbackSlot.Status
            };
            int index = slot == FeedbackSlot.Status && kind != null ? StringComparer.Ordinal.GetHashCode(kind) : 0;
            var sprite = kind == null ? null : assets.Word(kind);
            if (divine && !sprite) { sprite = assets.Word("strong"); divine = false; }
            if (kind == "block") BlockShield(target);
            if (!sprite)
            {
                Float(target, fallback, SandboxWidgets.Gold, 1 + lane, slot, index);
                return;
            }
            // Native JPEG3 callouts are 1x. Flash vector status art is rasterized at 2x.
            float scale = slot == FeedbackSlot.Status ? .5f : 1f;
            // An older external pack can still have the 4x lettering. Keep it within the HUD.
            scale = Mathf.Min(scale, Mathf.Min(1.20f / sprite.bounds.size.x, .47f / sprite.bounds.size.y));
            if (slot == FeedbackSlot.Feet) scale *= layout.elementScale * .01f;
            var word = stage.Draw(layer, kind, sprite, BattleStageLayers.FeedbackWord, Vector2.zero, Vector2.one, Color.white);
            var bounds = (Vector2)sprite.bounds.size * scale;
            if (slot == FeedbackSlot.Status)
            {
                Pop(word.transform, target, slot, index, bounds, scale, alpha => word.color = new Color(1, 1, 1, alpha));
                return;
            }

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
            center.x = Mathf.Clamp(center.x, -4.68f + bounds.x / 2, 4.68f - bounds.x / 2);
            center.y = Mathf.Clamp(center.y, -2.55f + bounds.y / 2, 2.55f - bounds.y / 2);
            Vector2 edge = center - bounds * .5f;
            word.transform.localPosition = (Vector2)Vector2Int.RoundToInt(edge * 100f) * .01f + bounds * .5f;
            word.transform.localScale = Vector3.one * scale;
            EffectMovie(target, word.transform, alpha => word.color = new Color(1, 1, 1, alpha));
        }

        void BlockShield(UnitActorView target)
        {
            var first = assets.Hud("block_shield_0");
            Vector2 center = BattleFeedbackRig.Anchor(target, FeedbackSlot.Center, layout);
            if (!first)
            {
                stage.Effect(assets.Effect("block_shield"), center, 1.38f, 1);
                return;
            }
            var shield = stage.Draw(layer, "BlockShield", first, BattleStageLayers.FeedbackWord - 1,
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

        internal void Number(UnitActorView target, string palette, string text, Color fallbackColor, bool shieldHead = false)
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
                if (!spr) { Float(target, (shieldHead ? "护盾 " : "") + text, fallbackColor, shieldHead ? -1 : 0, FeedbackSlot.DamageDigit); return; }
                glyphs.Add(spr);
            }
            var node = BattleStageView.Node(layer, "Digits", Vector2.zero);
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
            float cursorX = -totalWidth * .5f;
            for (int i = 0; i < glyphs.Count; i++)
            {
                float w = glyphs[i].bounds.size.x;
                var sr = stage.Draw(node, "G", glyphs[i], BattleStageLayers.FeedbackNumber + i,
                    new Vector2(cursorX + w * .5f, height * .5f), Vector2.one, Color.white);
                renderers.Add(sr);
                cursorX += w - (i >= firstDigit ? overlap : 0);
            }
            float scale = Mathf.Min(.5f, 1.72f / totalWidth);
            scale *= layout.digitScale * .01f;
            AnimateDigits(node, target, new Vector2(totalWidth, height) * scale, scale, alpha =>
            {
                var c = new Color(1, 1, 1, alpha);
                foreach (var sr in renderers) sr.color = c;
            });
        }

        // Reserve the animation envelope. A retiring number releases its slot before the next placement.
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
            // Leave room for the count on the baseline without sending the last hit into the body.
            bool singleHit = slot == FeedbackSlot.DamageDigit;
            if (singleHit)
            {
                // NumberUtil.adjustPosition centers X and places the bottom at TOP.
                anchor.y += size.y * .5f - .02f;
                foreach (var item in active)
                {
                    if (item.Key.Item1 != target || item.Key.Item2 != FeedbackSlot.Combo) continue;
                    var board = item.Value.bounds;
                    if (anchor.y < board.yMin - size.y / 2 || anchor.y - size.y / 2 > board.yMax) continue;
                    float left = board.xMin - size.x / 2;
                    float right = board.xMax + size.x / 2;
                    anchor.x = left >= -4.68f + size.x / 2 ? left : right;
                    break;
                }
            }
            Rect best = default;
            float least = float.MaxValue;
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
            var position = best.center;
            if (singleHit)
                best.yMax += DigitExitLift;
            active[key] = (node, best);
            return position;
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
            float size, Action<float> fade)
        {
            if (slot == FeedbackSlot.DamageDigit)
            {
                AnimateDigits(node, target, bounds, size, fade);
                return;
            }
            if (slot != FeedbackSlot.Status)
            {
                node.localPosition = BattleFeedbackRig.Anchor(target, slot, layout);
                node.localScale = Vector3.one * size;
                EffectMovie(target, node, fade);
                return;
            }
            const float peak = 1.1f;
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

        void AnimateDigits(Transform node, UnitActorView target, Vector2 bounds, float size,
            Action<float> fade)
        {
            // BattleAvatar.showBubble uses ONE layer per target for HP, shield and healing.
            // Sort whole numbers, so a retiring glyph cannot interleave with the new strip.
            const FeedbackSlot slot = FeedbackSlot.DamageDigit;
            var key = (target, slot, 0);
            if (active.Remove(key, out var old) && old.node)
                old.node.GetComponent<SortingGroup>().sortingOrder = BattleStageLayers.FeedbackNumber - 1;
            node.gameObject.AddComponent<SortingGroup>().sortingOrder = BattleStageLayers.FeedbackNumber;
            var origin = Place(node, target, slot, 0, bounds + Vector2.up * .03f)
                - Vector2.up * (bounds.y * .5f + .015f);
            node.localPosition = origin;
            node.localScale = Vector3.one * (.5f * size);
            target.PushOverlayHide();
            float frame = 0, alpha = 1, exitAlpha = 1;
            Transform latest = node;
            stage.AddAnimation(delta =>
            {
                // Flash retargets every older bubble from its current height and opacity on each hit.
                active.TryGetValue((target, slot, 0), out var current);
                if (latest != current.node)
                {
                    latest = current.node;
                    frame = 0;
                    origin = node.localPosition;
                    exitAlpha = alpha;
                }
                bool retiring = latest != node;
                frame += delta * FlashFps;
                if (frame + .0001f >= (retiring ? 14 : 30))
                {
                    Release(node, target, slot, 0);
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
            var start = BattleFeedbackRig.Anchor(target, FeedbackSlot.Combo, layout);
            // Flash clamps the target point 200 px from the left and 175 px from the top.
            // Also keep the right edge of the unmirrored title inside the 16:9 stage.
            var destination = new Vector2(Mathf.Clamp(start.x, -2.8f, 3.12f), Mathf.Min(start.y, .95f));
            // Keep single jumps to the left of the label. The first bubble is already on screen.
            if (active.ContainsKey((target, FeedbackSlot.DamageDigit, 0)))
                destination.x = Mathf.Min(3.12f, destination.x + .68f);
            // Stagger boards that share a row and would actually overlap after clamping.
            foreach (var item in active)
            {
                var other = item.Value.bounds;
                if (item.Key.Item2 != FeedbackSlot.Combo || Mathf.Abs(other.yMin - destination.y) > .001f ||
                    other.xMax <= destination.x - 1.18f || other.xMin >= destination.x + 1.66f) continue;
                start.y -= .30f;
                destination.y -= .30f;
                break;
            }
            int index = ++comboIndex;
            var root = BattleStageView.Node(layer, "Combo", start);
            var combo = new BattleComboView(stage, assets, layout, root, start, destination);
            active.Add((target, FeedbackSlot.Combo, index), (root, new Rect(destination.x - 1.18f, destination.y, 2.84f, 1.00f)));
            target.PushOverlayHide();
            stage.AddAnimation(delta =>
            {
                if (combo.Tick(delta)) return true;
                target.PopOverlayHide();
                Release(root, target, FeedbackSlot.Combo, index);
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
        Center,
        DamageDigit,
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
            Rect body = actor.FeedbackBounds;
            var center = feet + new Vector2(facing * body.center.x, body.center.y);
            var top = new Vector2(center.x, feet.y + body.yMax);
            // getAvatarPos swaps left and right for FRONT/BACK. Only the midpoint is mirrored.
            float front = feet.x + (facing > 0 ? body.xMax : body.xMin);
            float headY = feet.y + actor.BarOffsetY;
            float hitY = Mathf.Min(feet.y + Mathf.Max(.72f, actor.BarOffsetY * .78f), 1.52f);
            return slot switch
            {
                FeedbackSlot.Feet => feet + new Vector2(facing * layout.elementX, layout.elementY) * .01f,
                FeedbackSlot.Center => center,
                FeedbackSlot.DamageDigit => top + new Vector2(facing * layout.digitX, layout.digitY) * .01f,
                FeedbackSlot.Crit => new Vector2(front, top.y),
                FeedbackSlot.SideFront => new Vector2(front, center.y),
                FeedbackSlot.SideBack => new Vector2(feet.x + (facing > 0 ? body.xMin : body.xMax), center.y),
                FeedbackSlot.Status => new Vector2(feet.x - facing * 1.14f, hitY + .62f),
                FeedbackSlot.Combo => top + new Vector2(facing * layout.comboX, layout.comboY) * .01f,
                FeedbackSlot.SkillTitle => new Vector2(Mathf.Clamp(feet.x, -3.48f, 3.48f), Mathf.Min(headY + .24f, 2.15f)),
                _ => actor.Center
            };
        }
    }
}
