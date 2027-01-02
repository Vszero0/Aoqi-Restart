using Aoqi.Data;
using Aoqi.Runtime.UI;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.World
{
    public sealed class WorldMagicShootFx : MonoBehaviour
    {
        public static void Launch(PaperdollAssetStore store, PaperdollShootCardDef card, Vector2 start, Vector2 target)
        {
            var fx = new GameObject("Magic_" + card.Id).AddComponent<WorldMagicShootFx>();
            fx.StartCoroutine(fx.Play(store, card, start, target));
        }

        IEnumerator Play(PaperdollAssetStore store, PaperdollShootCardDef card, Vector2 start, Vector2 target)
        {
            var sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sortingOrder = WorldDepthSort.TopMagicFxOrder;
            var beam = store.Frames(card.Beam);
            var bump = store.Frames(card.Bump);

            var dir = target - start;
            transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            float duration = Mathf.Clamp(dir.magnitude / 12f, 0.14f, 0.9f);
            if (beam != null)
            {
                for (float t = 0f; t < duration; t += Time.deltaTime)
                {
                    transform.position = Vector2.Lerp(start, target, t / duration);
                    sr.sprite = beam.At(t);
                    yield return null;
                }
            }

            transform.position = target;
            transform.rotation = Quaternion.identity;

            // Resolve interactive world target (WildPet -> FollowPet -> NPC -> Ground)
            string kind = card.EffectKind ?? "";
            Vector2 hitPos = target;
            Transform followTarget = null;
            string bubbleText = null;
            bool hitEntity = false;

            if (WorldWildPetManager.Instance != null &&
                WorldWildPetManager.Instance.TryApplyMagicEffect(target, kind, start, out var wpPos, out var wpTf, out _))
            {
                hitPos = wpPos;
                followTarget = wpTf;
                hitEntity = true;
                bubbleText = WildPetLine(kind);
            }
            else
            {
                var comp = FindObjectOfType<WorldCompanionLayer>();
                if (comp != null && comp.TryApplyMagicHit(target, kind, out var fpPos, out var fpTf))
                {
                    hitPos = fpPos;
                    followTarget = fpTf;
                    hitEntity = true;
                    bubbleText = CompanionLine(kind);
                }
                else
                {
                    var map = FindObjectOfType<WorldMapController>();
                    if (map != null && map.TryFindNpcNear(target, 1.35f, out _, out var npcPos))
                    {
                        hitPos = npcPos;
                        hitEntity = true;
                        bubbleText = NpcLine(kind);
                    }
                }
            }

            if (hitEntity && !string.IsNullOrEmpty(bubbleText))
                SpawnWorldBubble(hitPos, followTarget, bubbleText);

            // Launch persistent hit EffectMovie alongside impact burst (using clean pure-FX movies!)
            string moviePath = ResolveSafeHitMovie(card);
            var hitMovie = string.IsNullOrEmpty(moviePath) ? null : store.Frames(moviePath);
            if (hitMovie != null && (hitEntity || kind is "cheer" or "pumpkin" or "shrink"))
            {
                var hold = new GameObject("MagicHit_" + card.Id).AddComponent<WorldMagicHitHoldFx>();
                float holdDur = kind switch
                {
                    "freeze" => 4.0f,
                    "water" or "mummy" => 3.5f,
                    "burn" => 2.2f,
                    "arrow" => 1.5f,
                    _ => 1.8f,
                };
                hold.Play(hitMovie, hitPos, followTarget, holdDur);
            }

            transform.position = hitPos + Vector2.up * 0.35f;
            if (bump != null)
            {
                float bumpDur = (float)bump.Frames.Length / Mathf.Max(1f, bump.Fps);
                for (float t = 0f; t < bumpDur; t += Time.deltaTime)
                {
                    sr.sprite = bump.At(t);
                    yield return null;
                }
            }
            Destroy(gameObject);
        }

        static string ResolveSafeHitMovie(PaperdollShootCardDef card)
        {
            // Avoid silhouette-baked player movies on wild pets; map to pure official VFX movies!
            return (card.EffectKind ?? "") switch
            {
                "freeze" => "vfx/shoot/shoot_2_hit",  // EffectMovie2: giant blue ice crystal block
                "water" => "vfx/shoot/shoot_6_hit",   // EffectMovie6: translucent blue water splash/bubble
                "arrow" => "vfx/shoot/shoot_14_hit",  // EffectMovie14: sharp blue-white star flash
                "slap" => "vfx/shoot/shoot_4_hit",    // EffectMovie4: radial impact smoke puff
                "shrink" => "vfx/shoot/shoot_3_hit",  // EffectMovie3: magic transformation mist
                "cheer" => "vfx/shoot/shoot_14_hit",  // EffectMovie14: starlight burst
                "mummy" => "vfx/shoot/shoot_3_hit",   // EffectMovie3: eerie wrap mist
                "prank" => "vfx/shoot/shoot_4_hit",   // EffectMovie4: prank poof
                "pumpkin" => "vfx/shoot/shoot_4_hit", // EffectMovie4: Halloween burst poof
                "burn" => "vfx/shoot/shoot_4_hit",    // EffectMovie4: fiery smoke puff (alongside fire BumpEffect1)
                _ => card.HitMovie,
            };
        }

        static string WildPetLine(string kind) => kind switch
        {
            "burn" => "好烫好烫！快溜！",
            "freeze" => "冻、冻住啦！",
            "water" => "咕噜咕噜…湿透啦！",
            "arrow" => "我的膝盖中了一箭！",
            "slap" => "啪！谁拍我？！",
            "shrink" => "呀，怎么变小啦！",
            "cheer" => "哇，好神奇！",
            "mummy" => "被绷带缠住动不了啦…",
            "prank" => "哎呀，头好晕！",
            "pumpkin" => "不给糖就捣蛋！",
            _ => "呜哇！"
        };

        static string CompanionLine(string kind) => kind switch
        {
            "shrink" => "主人，我变迷你啦！",
            "slap" => "呜，主人轻点拍！",
            "freeze" => "好凉快呀~",
            "arrow" => "我的膝盖中了一箭！",
            _ => "嘿嘿，好玩！"
        };

        static string NpcLine(string kind) => kind switch
        {
            "burn" => "哎呀，小心着火！",
            "freeze" => "嘶…好冷啊！",
            "water" => "全身都湿透啦！",
            "arrow" => "啊！我的膝盖中了一箭！",
            "slap" => "嘿，别闹小奥奇！",
            "shrink" => "这颗糖果好甜！",
            "pumpkin" => "哈哈，节日快乐！",
            _ => "小奥奇真调皮！"
        };

        static void SpawnWorldBubble(Vector2 pos, Transform follow, string text)
        {
            var go = new GameObject("MagicBubble");
            var bubble = go.AddComponent<WorldMagicBubble>();
            bubble.Init(pos, follow, text);
        }
    }

    internal sealed class WorldMagicHitHoldFx : MonoBehaviour
    {
        PaperdollAssetStore.Strip clip;
        SpriteRenderer sr;
        Transform follow;
        Vector3 anchorOffset;
        float elapsed, duration;

        internal void Play(PaperdollAssetStore.Strip strip, Vector2 pos, Transform followTarget, float holdDuration)
        {
            clip = strip;
            follow = followTarget;
            anchorOffset = new Vector3(0f, 0.42f, 0f);
            duration = holdDuration;
            transform.position = (Vector3)pos + anchorOffset;
            sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sortingOrder = WorldDepthSort.EntityOrder(pos.y) + 8;
            sr.sprite = clip.At(0f);
        }

        void Update()
        {
            if (clip == null) { Destroy(gameObject); return; }
            elapsed += Time.deltaTime;
            if (elapsed >= duration)
            {
                Destroy(gameObject);
                return;
            }
            if (follow != null)
            {
                transform.position = follow.position + anchorOffset;
                sr.sortingOrder = WorldDepthSort.EntityOrder(follow.position.y) + 8;
            }
            sr.sprite = clip.At(elapsed);
            if (duration - elapsed < 0.35f)
            {
                var c = sr.color;
                c.a = Mathf.Clamp01((duration - elapsed) / 0.35f);
                sr.color = c;
            }
        }
    }

    internal sealed class WorldMagicBubble : MonoBehaviour
    {
        static Sprite cachedBubbleSprite;
        static Sprite cachedTailSprite;

        Transform follow;
        Vector3 worldPos;
        RectTransform canvasRect;
        RectTransform bubbleRt;
        CanvasGroup group;
        float elapsed;
        const float Lifetime = 2.5f;

        internal void Init(Vector2 pos, Transform followTarget, string caption)
        {
            follow = followTarget;
            worldPos = new Vector3(pos.x, pos.y + 1.18f, 0f);

            var canvas = ResolveMainCanvas();
            if (canvas == null)
            {
                Destroy(gameObject);
                return;
            }

            canvasRect = (RectTransform)canvas.transform;
            transform.SetParent(canvasRect, false);

            bubbleRt = gameObject.AddComponent<RectTransform>();
            bubbleRt.anchorMin = bubbleRt.anchorMax = new Vector2(0.5f, 0.5f);
            bubbleRt.pivot = new Vector2(0.5f, 0f);

            group = gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            var bg = gameObject.AddComponent<Image>();
            bg.sprite = EnsureTalkBubbleSprite();
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
            bg.raycastTarget = false;

            // Fixed-aspect bottom pointer tail (never stretches horizontally with long text)
            var tailGo = new GameObject("Tail", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            tailGo.transform.SetParent(bubbleRt, false);
            var tailRt = (RectTransform)tailGo.transform;
            tailRt.anchorMin = tailRt.anchorMax = new Vector2(0.5f, 0f);
            tailRt.pivot = new Vector2(0.5f, 1f);
            tailRt.anchoredPosition = new Vector2(0f, 4f);
            tailRt.sizeDelta = new Vector2(22f, 13f);
            var tailImg = tailGo.GetComponent<Image>();
            tailImg.sprite = EnsureTailSprite();
            tailImg.raycastTarget = false;

            var txtGo = new GameObject("Txt", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(bubbleRt, false);
            var txtRt = (RectTransform)txtGo.transform;
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(20f, 10f);
            txtRt.offsetMax = new Vector2(-20f, -10f);

            var lbl = txtGo.GetComponent<TextMeshProUGUI>();
            var anyTmp = FindObjectOfType<TMP_Text>(true);
            if (anyTmp != null && anyTmp.font != null) lbl.font = anyTmp.font;
            lbl.text = caption;
            lbl.fontSize = 23f;
            lbl.color = new Color32(22, 34, 62, 255);
            lbl.alignment = TextAlignmentOptions.Center;
            lbl.enableWordWrapping = false;
            lbl.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: false, withShadow: false, sharpness: 0.36f);

            var pref = lbl.GetPreferredValues(caption);
            float w = Mathf.Clamp(pref.x + 44f, 144f, 380f);
            float h = Mathf.Clamp(pref.y + 24f, 54f, 82f);
            bubbleRt.sizeDelta = new Vector2(w, h);
            bubbleRt.localScale = Vector3.one * 0.85f;
            UpdatePosition();
        }

        void Update()
        {
            elapsed += Time.deltaTime;
            if (elapsed >= Lifetime)
            {
                Destroy(gameObject);
                return;
            }
            if (elapsed < 0.14f)
            {
                float t = elapsed / 0.14f;
                float s = Mathf.Lerp(0.82f, 1.0f, 1f - (1f - t) * (1f - t));
                bubbleRt.localScale = Vector3.one * s;
            }
            else
            {
                bubbleRt.localScale = Vector3.one;
            }

            UpdatePosition();
            if (elapsed > Lifetime - 0.4f && group != null)
                group.alpha = Mathf.Clamp01((Lifetime - elapsed) / 0.4f);
        }

        void UpdatePosition()
        {
            var cam = Camera.main;
            if (cam == null || canvasRect == null || bubbleRt == null) return;
            Vector3 wp = follow != null
                ? new Vector3(follow.position.x, follow.position.y + 1.18f, 0f)
                : worldPos;
            Vector3 screenPos = cam.WorldToScreenPoint(wp);
            var canvas = canvasRect.GetComponent<Canvas>();
            var uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPos, uiCam, out var lp))
            {
                var r = canvasRect.rect;
                float hw = bubbleRt.sizeDelta.x * 0.5f + 16f;
                lp.x = Mathf.Clamp(lp.x, r.xMin + hw, r.xMax - hw);
                lp.y = Mathf.Clamp(lp.y, r.yMin + 24f, r.yMax - bubbleRt.sizeDelta.y - 16f);
                bubbleRt.anchoredPosition = lp;
            }
        }

        static Canvas ResolveMainCanvas()
        {
            var canvases = FindObjectsOfType<Canvas>(false);
            Canvas best = null;
            for (int i = 0; i < canvases.Length; i++)
            {
                var c = canvases[i];
                if (!c.isRootCanvas) continue;
                if (best == null || c.sortingOrder < best.sortingOrder) best = c;
            }
            return best;
        }

        internal static Sprite EnsureTalkBubbleSprite()
        {
            if (cachedBubbleSprite != null) return cachedBubbleSprite;
            // Exact PrologueStarterMeetup comic speech bubble palette:
            // warm cream fill (252,250,240,248) + deep navy border (52,74,114,245)
            const int w = 96, h = 64;
            const float radius = 18f, border = 3f;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var fill = new Color32(252, 250, 240, 248);
            var stroke = new Color32(52, 74, 114, 245);
            var clear = new Color32(0, 0, 0, 0);
            var px = new Color32[w * h];
            float cx = (w - 1) * 0.5f, cy = (h - 1) * 0.5f;
            float hw = cx - radius, hh = cy - radius;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - cx) - hw, 0f);
                    float dy = Mathf.Max(Mathf.Abs(y - cy) - hh, 0f);
                    float sd = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    if (sd <= -border) px[y * w + x] = fill;
                    else if (sd <= 0.6f)
                    {
                        var c = stroke;
                        c.a = (byte)Mathf.RoundToInt(stroke.a * Mathf.Clamp01(0.6f - sd));
                        px[y * w + x] = c;
                    }
                    else px[y * w + x] = clear;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            cachedBubbleSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(24, 24, 24, 24));
            return cachedBubbleSprite;
        }

        internal static Sprite EnsureTailSprite()
        {
            if (cachedTailSprite != null) return cachedTailSprite;
            const int w = 22, h = 13;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var fill = new Color32(252, 250, 240, 248);
            var stroke = new Color32(52, 74, 114, 245);
            var clear = new Color32(0, 0, 0, 0);
            var px = new Color32[w * h];
            float cx = (w - 1) * 0.5f;
            for (int y = 0; y < h; y++)
            {
                float t = (float)y / (h - 1); // 0=bottom tip, 1=top base attached to bubble
                float half = t * 9.5f;
                for (int x = 0; x < w; x++)
                {
                    float d = Mathf.Abs(x - cx) - half;
                    if (d <= -2.2f && y >= 2) px[y * w + x] = fill;
                    else if (d <= 0.5f && y >= 1)
                    {
                        var c = stroke;
                        c.a = (byte)Mathf.RoundToInt(stroke.a * Mathf.Clamp01(0.5f - d));
                        px[y * w + x] = c;
                    }
                    else px[y * w + x] = clear;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            cachedTailSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 1f), 100f);
            return cachedTailSprite;
        }
    }
}
