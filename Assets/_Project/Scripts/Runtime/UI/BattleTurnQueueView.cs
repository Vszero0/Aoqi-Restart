using System.Collections.Generic;
using Aoqi.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    /// <summary>
    /// Official Flash RoundRes top turn-order HUD (P2):
    /// - Flush with top screen edge (zero top gap)
    /// - 2x supersampled crisp round &amp; per-team counters (no muddy ghosting)
    /// - Circular-masked HD pet avatars with thin white rim, facing each other symmetrically
    ///   (Team A on left faces right, Team B on right faces left)
    /// - Persistent per-unit tokens with silky 60fps easing and exact concentric speed-trail alignment.
    /// </summary>
    internal sealed class BattleTurnQueueView
    {
        // Exact 1:1 Flash 960x540 native dimensions of 2x MSAA round_res_bg (815x95 -> 408x48):
        const float BarWidth = 408f;
        const float BarHeight = 48f;
        const float QueueY = 3f;
        const float QueueStartX = 88f;
        const float QueueSpacing = 31f;
        const float QueueSize = 29f;
        const float SpotX = 58f;
        const float SpotY = -42f;
        const float SpotSize = 40f;
        const float TrailAspect = 189f / 98f;
        const float EaseSpeed = 14f;
        static readonly Color WarmTrailTint = new Color(1f, .86f, .54f, .92f);

        sealed class Token
        {
            internal Side Side;
            internal int TemplateId;
            internal RectTransform Root, MaskRect, AvatarRect, RimRect, TrailRect;
            internal CanvasGroup Group;
            internal Image Trail, Avatar;
            internal Vector2 Pos, TargetPos;
            internal float Size, TargetSize;
            internal float Alpha, TargetAlpha;
            internal float TrailAlpha, TargetTrailAlpha;
        }

        readonly RectTransform bar, tokenLayer;
        readonly SandboxWidgets ui;
        readonly Image ribbon;
        readonly Text roundText, countAText, countBText;
        readonly Dictionary<string, Token> tokens = new();
        readonly List<string> pendingA = new(5);
        readonly List<string> pendingB = new(5);
        readonly Texture2D maskTex, rimTex;
        readonly Sprite circleMaskSprite, circleRimSprite;
        ExternalAssetProvider assets;
        string activeActorId;
        int actionsA, actionsB;

        internal BattleTurnQueueView(Transform parent, SandboxWidgets ui)
        {
            this.ui = ui;
            (maskTex, circleMaskSprite) = BuildCircleSprite(128, filled: true);
            (rimTex, circleRimSprite) = BuildCircleSprite(128, filled: false);

            // Slight +1px bleed at top edge ensures zero gap under any 16:9 aspect rounding.
            bar = ui.Box(parent, "RoundRes", 0, 1f, BarWidth, BarHeight);
            SandboxWidgets.Anchor(bar, .5f, 1);
            bar.pivot = new Vector2(.5f, 1);

            // sizeDelta MUST be (0,0) when using Stretch (anchorMin=0, anchorMax=1), otherwise Unity adds sizeDelta to parent size!
            ribbon = ui.Panel(bar, Color.white, 0, 0, 0, 0);
            SandboxWidgets.Stretch(ribbon.rectTransform);
            ribbon.raycastTarget = false;

            tokenLayer = ui.Box(bar, "Tokens", 0, 0, 0, 0);
            SandboxWidgets.Stretch(tokenLayer);

            // 2x supersampled crisp labels (fontSize*2 at 0.5 scale) without muddy ghost shadows.
            roundText = CrispLabel(bar, "1", 0, 7f, 100, 60, 44, Color.white, addSubtleShadow: true);
            countAText = CrispLabel(bar, "0", -46f, 7f, 64, 42, 30, new Color(.24f, .13f, .02f), addSubtleShadow: false);
            countBText = CrispLabel(bar, "0", 46f, 7f, 64, 42, 30, new Color(.24f, .13f, .02f), addSubtleShadow: false);
        }

        Text CrispLabel(Transform parent, string value, float x, float y, float width, float height, int fontSize2x,
            Color color, bool addSubtleShadow)
        {
            var rt = ui.Box(parent, "CrispNum", x, y, width, height);
            rt.localScale = Vector3.one * .5f;
            var text = rt.gameObject.AddComponent<Text>();
            text.font = ui.Font;
            text.fontSize = fontSize2x;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.color = color;
            text.text = value;
            if (addSubtleShadow)
            {
                var shadow = rt.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(.20f, .08f, 0f, .75f);
                shadow.effectDistance = new Vector2(1.5f, -1.5f);
            }
            return text;
        }

        static (Texture2D, Sprite) BuildCircleSprite(int size, bool filled)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * .5f;
            float outerR = half - 1.5f;
            float innerR = outerR - 3.6f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float dy = y - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = filled
                        ? Mathf.Clamp01(outerR - dist + .75f)
                        : Mathf.Clamp01(outerR - dist + .75f) * Mathf.Clamp01(dist - innerR + .75f);
                    byte ab = (byte)Mathf.RoundToInt(a * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, ab);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f);
            return (tex, sprite);
        }

        internal void ApplySprites(ExternalAssetProvider provider)
        {
            assets = provider;
            var bg = provider?.Hud("round_res_bg");
            ribbon.sprite = bg;
            ribbon.color = bg ? Color.white : new Color(.14f, .11f, .06f, .86f);
            var trailSpr = provider?.Hud("round_queue_trail");
            foreach (var token in tokens.Values)
            {
                token.Trail.sprite = trailSpr;
                token.Avatar.sprite = provider?.Avatar(token.TemplateId, token.Side);
                token.Avatar.color = token.Avatar.sprite ? Color.white : BattleStageView.TeamColor(token.Side);
            }
        }

        internal void Clear()
        {
            foreach (var token in tokens.Values)
                if (token.Root) UnityEngine.Object.Destroy(token.Root.gameObject);
            tokens.Clear();
            pendingA.Clear();
            pendingB.Clear();
            activeActorId = null;
            actionsA = actionsB = 0;
            roundText.text = "1";
            countAText.text = countBText.text = "0";
        }

        internal void Dispose()
        {
            Clear();
            if (circleMaskSprite) UnityEngine.Object.Destroy(circleMaskSprite);
            if (maskTex) UnityEngine.Object.Destroy(maskTex);
            if (circleRimSprite) UnityEngine.Object.Destroy(circleRimSprite);
            if (rimTex) UnityEngine.Object.Destroy(rimTex);
        }

        internal void BindOpening(Opening opening)
        {
            Clear();
            var trailSpr = assets?.Hud("round_queue_trail");
            foreach (var unit in opening.Units)
            {
                Side side = unit.Id[0] == 'A' ? Side.A : Side.B;
                bool isA = side == Side.A;
                var root = ui.Box(tokenLayer, "Tok_" + unit.Id, 0, QueueY, QueueSize, QueueSize);
                var group = root.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = group.interactable = false;
                group.alpha = 0;

                // round_queue_trail (189x98) has its circular head on the LEFT and fade tail on the RIGHT.
                // Team A (left side): flip X (-1) so head is on RIGHT and tail fades LEFT; offset left by -(W-H)/2.
                // Team B (right side): keep X (+1) so head is on LEFT and tail fades RIGHT; offset right by +(W-H)/2.
                float initTrailW = SpotSize * TrailAspect;
                float initTrailOff = (initTrailW - SpotSize) * .5f;
                var trail = ui.Panel(root, WarmTrailTint, isA ? -initTrailOff : initTrailOff, 0, initTrailW, SpotSize);
                trail.sprite = trailSpr;
                trail.raycastTarget = false;
                trail.rectTransform.localScale = new Vector3(isA ? -1f : 1f, 1f, 1f);
                trail.color = new Color(WarmTrailTint.r, WarmTrailTint.g, WarmTrailTint.b, 0f);
                trail.gameObject.SetActive(false);

                // Circular UI Mask clips square peticon avatar.png into a crisp circle.
                var maskImg = ui.Panel(root, Color.white, 0, 0, QueueSize, QueueSize);
                maskImg.sprite = circleMaskSprite;
                maskImg.raycastTarget = false;
                var mask = maskImg.gameObject.AddComponent<Mask>();
                mask.showMaskGraphic = false;

                // Official peticon avatars naturally face RIGHT:
                // Team A (left side) = +1 (faces RIGHT toward Team B); Team B (right side) = -1 (faces LEFT toward Team A).
                var avatar = ui.Panel(maskImg.transform, Color.white, 0, 0, QueueSize * 1.08f, QueueSize * 1.08f);
                avatar.sprite = assets?.Avatar(unit.TemplateId, side);
                avatar.color = avatar.sprite ? Color.white : BattleStageView.TeamColor(side);
                avatar.preserveAspect = true;
                avatar.raycastTarget = false;
                avatar.rectTransform.localScale = new Vector3(isA ? 1f : -1f, 1f, 1f);

                // Crisp circular rim border matching official RoundRes icons.
                var rim = ui.Panel(root, new Color(.94f, .96f, 1f, .92f), 0, 0, QueueSize, QueueSize);
                rim.sprite = circleRimSprite;
                rim.raycastTarget = false;

                root.gameObject.SetActive(false);
                tokens[unit.Id] = new Token
                {
                    Side = side, TemplateId = unit.TemplateId, Root = root, Group = group,
                    MaskRect = maskImg.rectTransform, AvatarRect = avatar.rectTransform,
                    RimRect = rim.rectTransform, TrailRect = trail.rectTransform,
                    Trail = trail, Avatar = avatar, Size = QueueSize, TargetSize = QueueSize
                };
            }
        }

        internal void SetRound(int round, RoundSnapshot? snapshot)
        {
            roundText.text = round.ToString();
            if (!snapshot.HasValue) return;
            if (!string.IsNullOrEmpty(activeActorId) && tokens.TryGetValue(activeActorId, out var prev))
                FadeOut(prev, prev.Side == Side.A ? 18f : -18f);
            activeActorId = null;

            pendingA.Clear();
            pendingB.Clear();
            pendingA.AddRange(snapshot.Value.TeamA);
            pendingB.AddRange(snapshot.Value.TeamB);

            LayoutQueue(pendingA, Side.A);
            LayoutQueue(pendingB, Side.B);
        }

        internal void SetActiveActor(string actorId)
        {
            if (!string.IsNullOrEmpty(activeActorId) && activeActorId != actorId
                && tokens.TryGetValue(activeActorId, out var prev))
            {
                FadeOut(prev, prev.Side == Side.A ? 20f : -20f);
            }
            activeActorId = actorId;
            if (string.IsNullOrEmpty(actorId) || !tokens.TryGetValue(actorId, out var active)) return;

            if (active.Side == Side.A)
            {
                pendingA.Remove(actorId);
                actionsA++;
                countAText.text = actionsA.ToString();
                LayoutQueue(pendingA, Side.A);
            }
            else
            {
                pendingB.Remove(actorId);
                actionsB++;
                countBText.text = actionsB.ToString();
                LayoutQueue(pendingB, Side.B);
            }

            if (!active.Root.gameObject.activeSelf)
            {
                float dir = active.Side == Side.A ? -1f : 1f;
                active.Pos = new Vector2(dir * QueueStartX, QueueY);
                active.Size = QueueSize;
                active.Alpha = .2f;
                active.Root.gameObject.SetActive(true);
            }
            active.TargetPos = new Vector2(active.Side == Side.A ? -SpotX : SpotX, SpotY);
            active.TargetSize = SpotSize;
            active.TargetAlpha = 1f;
            active.TargetTrailAlpha = WarmTrailTint.a;
            active.Root.SetAsLastSibling();
        }

        internal void OnUnitDied(string unitId)
        {
            if (string.IsNullOrEmpty(unitId) || !tokens.TryGetValue(unitId, out var token)) return;
            pendingA.Remove(unitId);
            pendingB.Remove(unitId);
            if (activeActorId == unitId) activeActorId = null;
            token.TargetSize = 14f;
            token.TargetAlpha = 0f;
            token.TargetTrailAlpha = 0f;
            LayoutQueue(pendingA, Side.A);
            LayoutQueue(pendingB, Side.B);
        }

        void LayoutQueue(List<string> ids, Side side)
        {
            float dir = side == Side.A ? -1f : 1f;
            for (int i = 0; i < ids.Count; i++)
            {
                if (!tokens.TryGetValue(ids[i], out var tok)) continue;
                var target = new Vector2(dir * (QueueStartX + i * QueueSpacing), QueueY);
                if (!tok.Root.gameObject.activeSelf)
                {
                    tok.Pos = target + new Vector2(dir * 18f, 0f);
                    tok.Size = QueueSize;
                    tok.Alpha = 0f;
                    tok.TrailAlpha = 0f;
                    ApplyTransform(tok);
                    tok.Root.gameObject.SetActive(true);
                }
                tok.TargetPos = target;
                tok.TargetSize = QueueSize;
                tok.TargetAlpha = 1f;
                tok.TargetTrailAlpha = 0f;
            }
        }

        static void FadeOut(Token tok, float driftX)
        {
            tok.TargetPos = tok.Pos + new Vector2(driftX, -4f);
            tok.TargetAlpha = 0f;
            tok.TargetTrailAlpha = 0f;
        }

        internal void Tick(float delta)
        {
            if (delta <= 0 || tokens.Count == 0) return;
            float dt = Mathf.Min(delta, .05f);
            float t = 1f - Mathf.Exp(-EaseSpeed * dt);
            foreach (var tok in tokens.Values)
            {
                if (!tok.Root.gameObject.activeSelf) continue;
                tok.Pos = Vector2.Lerp(tok.Pos, tok.TargetPos, t);
                tok.Size = Mathf.Lerp(tok.Size, tok.TargetSize, t);
                tok.Alpha = Mathf.Lerp(tok.Alpha, tok.TargetAlpha, t);
                tok.TrailAlpha = Mathf.Lerp(tok.TrailAlpha, tok.TargetTrailAlpha, t);
                ApplyTransform(tok);
                if (tok.TargetAlpha <= .001f && tok.Alpha < .02f)
                {
                    tok.Alpha = tok.TrailAlpha = 0f;
                    ApplyTransform(tok);
                    tok.Root.gameObject.SetActive(false);
                }
            }
        }

        static void ApplyTransform(Token tok)
        {
            tok.Root.anchoredPosition = tok.Pos;
            var sz = new Vector2(tok.Size, tok.Size);
            tok.Root.sizeDelta = sz;
            tok.MaskRect.sizeDelta = sz;
            tok.RimRect.sizeDelta = sz;
            tok.AvatarRect.sizeDelta = sz * 1.08f;
            tok.Group.alpha = tok.Alpha;

            bool showTrail = tok.TrailAlpha > .01f;
            if (tok.Trail.gameObject.activeSelf != showTrail) tok.Trail.gameObject.SetActive(showTrail);
            if (showTrail)
            {
                float tw = tok.Size * TrailAspect;
                float off = (tw - tok.Size) * .5f;
                tok.TrailRect.sizeDelta = new Vector2(tw, tok.Size);
                tok.TrailRect.anchoredPosition = new Vector2(tok.Side == Side.A ? -off : off, 0f);
                tok.Trail.color = new Color(WarmTrailTint.r, WarmTrailTint.g, WarmTrailTint.b, tok.TrailAlpha);
            }
        }
    }
}
