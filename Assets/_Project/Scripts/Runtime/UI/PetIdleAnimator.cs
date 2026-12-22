using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class PetIdleAnimator : MonoBehaviour
    {
        Image image;
        PetAssetCache.IdleAnimClip clip;
        Vector2 anchor, fallbackPivot;
        float scale, frameTime;
        int frame;

        public void Play(Image target, PetAssetCache cache, int unitId, Vector2 footAnchor,
            float uniformScale, float maxW, float maxH, bool anchorBottomCenter = true)
        {
            var next = cache != null ? cache.GetIdleAnimation(unitId) : null;
            var portrait = next == null && cache != null ? cache.GetPortrait(unitId) : null;
            if (target == null || (next == null && portrait == null))
            {
                StopAndClear(target);
                return;
            }

            if (clip != next || image != target)
            {
                frame = 0;
                frameTime = 0;
            }
            clip = next;
            image = target;
            anchor = footAnchor;
            fallbackPivot = anchorBottomCenter ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 0.5f);
            var size = clip != null ? clip.MaxSize : portrait.rect.size;
            float desiredScale = clip != null ? uniformScale * 0.5f * clip.NativeScale : uniformScale;
            scale = Mathf.Min(desiredScale, Mathf.Min(maxW / size.x, maxH / size.y));
            image.rectTransform.anchorMin = image.rectTransform.anchorMax = Vector2.up;
            image.enabled = true;
            enabled = clip != null;
            if (clip != null) Show(clip.Frames[frame], clip.Pivots[frame]);
            else Show(portrait, fallbackPivot);
        }

        public void StopAndClear(Image target)
        {
            enabled = false;
            clip = null;
            image = null;
            if (target == null) return;
            target.sprite = null;
            target.enabled = false;
        }

        void Update()
        {
            if (clip == null) return;
            frameTime += Time.unscaledDeltaTime * (clip.Fps > 0 ? clip.Fps : 18f);
            int steps = (int)frameTime;
            if (steps == 0) return;
            frameTime -= steps;
            frame = (frame + steps) % clip.Frames.Length;
            Show(clip.Frames[frame], clip.Pivots[frame]);
        }

        void Show(Sprite sprite, Vector2 pivot)
        {
            image.sprite = sprite;
            var rt = image.rectTransform;
            rt.pivot = pivot == Vector2.zero ? fallbackPivot : pivot;
            rt.anchoredPosition = anchor;
            rt.sizeDelta = sprite.rect.size * scale;
        }
    }
}
