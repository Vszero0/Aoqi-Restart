using Aoqi.Data;
using System.Collections;
using TMPro;
using UnityEngine;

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
        Transform follow;
        Vector3 basePos;
        TextMeshPro tmp;
        float elapsed;
        const float Lifetime = 2.4f;

        internal void Init(Vector2 pos, Transform followTarget, string caption)
        {
            follow = followTarget;
            basePos = new Vector3(pos.x, pos.y + 1.15f, 0f);
            transform.position = basePos;

            tmp = gameObject.AddComponent<TextMeshPro>();
            var anyTmp = FindObjectOfType<TMP_Text>(true);
            if (anyTmp != null && anyTmp.font != null) tmp.font = anyTmp.font;
            tmp.text = caption;
            tmp.fontSize = 2.6f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.outlineWidth = 0.24f;
            tmp.outlineColor = new Color32(18, 28, 48, 255);
            tmp.enableWordWrapping = false;
            var mr = GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = WorldDepthSort.TopMagicFxOrder + 5;
        }

        void Update()
        {
            elapsed += Time.deltaTime;
            if (elapsed >= Lifetime)
            {
                Destroy(gameObject);
                return;
            }
            float rise = Mathf.Min(0.35f, elapsed * 0.28f);
            if (follow != null)
                transform.position = new Vector3(follow.position.x, follow.position.y + 1.15f + rise, 0f);
            else
                transform.position = new Vector3(basePos.x, basePos.y + rise, 0f);

            if (elapsed > Lifetime - 0.5f && tmp != null)
            {
                var c = tmp.color;
                c.a = Mathf.Clamp01((Lifetime - elapsed) / 0.5f);
                tmp.color = c;
            }
        }
    }
}
