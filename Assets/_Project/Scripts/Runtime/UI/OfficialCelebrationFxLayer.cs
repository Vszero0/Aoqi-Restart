using System;
using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mathf;

namespace Aoqi.Runtime.UI
{
    public sealed class OfficialCelebrationFxLayer : MonoBehaviour
    {
        readonly Image[] motes = new Image[22];
        Sprite burst, star, orb;
        Image halo;
        RectTransform target;
        Vector2 area;
        float start, seed;
        bool celebrating;

        public void Mount(RectTransform backParent, RectTransform frontParent, Vector2 haloSize, Vector2 scatterArea)
        {
            if (halo != null) return;
            area = scatterArea;
            burst = Bake(256, (x, y) =>
            {
                float radius = Sqrt(x * x + y * y);
                float ray = Pow(.5f + .5f * Cos(12 * Atan2(y, x)), 3);
                return new Color(1, .74f + .25f * ray, .27f + .45f * ray,
                    (1 - SmoothStep(0, 1, radius)) * (.34f + .66f * ray));
            });
            halo = Create(backParent, "BackFx", burst, haloSize);
            if (frontParent != null)
            {
                star = Bake(48, (x, y) => new Color(1, 1, 1,
                    Clamp01((1 - Sqrt(Abs(x)) - Sqrt(Abs(y))) * 12)));
                orb = Bake(32, (x, y) => new Color(1, 1, 1, Pow(Clamp01(1 - x*x - y*y), 4)));
                for (int i = 0; i < motes.Length; i++)
                    motes[i] = Create(frontParent, "FrontFx", i % 3 == 0 ? orb : star, Vector2.one * (14 + i * 7 % 21 + i % 5));
            }
            StopFx();
        }

        static Sprite Bake(int size, Func<float, float, Color> sample)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = sample((i % size + .5f) * 2 / size - 1, (i / size + .5f) * 2 / size - 1);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
        }

        static Image Create(RectTransform parent, string name, Sprite sprite, Vector2 size)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent, false);
            image.rectTransform.sizeDelta = size;
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        void SetCelebration(bool active)
        {
            celebrating = active;
            halo.enabled = active;
            foreach (var mote in motes)
                if (mote != null) mote.enabled = active;
        }

        public void PlayIntro(RectTransform popTarget, bool showCelebration = true)
        {
            StopFx();
            target = popTarget;
            start = Time.unscaledTime;
            seed = Repeat(seed + .381966f, 1);
            SetCelebration(showCelebration);
            enabled = true;
            Update();
        }

        public void StopFx()
        {
            enabled = false;
            if (target != null) target.localScale = Vector3.one;
            target = null;
            if (halo != null) SetCelebration(false);
        }

        void Update()
        {
            float t = Time.unscaledTime - start;
            if (target != null)
            {
                target.localScale = Vector3.one * (t < .14f ? SmoothStep(.85f, 1.03f, t / .14f)
                    : SmoothStep(1.03f, 1, (t - .14f) / .08f));
                if (t >= .22f) target = null;
            }
            if (!celebrating) { enabled = target != null; return; }

            float pulse = Sin(t * 2);
            halo.rectTransform.localRotation = Quaternion.Euler(0, 0, t * 14);
            halo.rectTransform.localScale = Vector3.one * (1 + .035f * pulse);
            halo.color = new Color(1, 1, 1, .84f + .12f * pulse);
            for (int i = 0; i < motes.Length; i++)
            {
                var mote = motes[i];
                if (mote == null) continue;
                float phase = seed * 6 + i * 2.4f;
                float y = Repeat(seed + i * .618f + t * (.09f + .015f * (i % 5)), 1);
                float x = Repeat(i * .409f + seed, 1) - .5f;
                float shine = .68f + .32f * Sin(t * 4 + phase);
                mote.rectTransform.anchoredPosition = new Vector2(x * area.x + 18 * Sin(t * 1.6f + phase), (y - .5f) * area.y);
                mote.rectTransform.localScale = Vector3.one * (.76f + .3f * shine);
                mote.color = new Color(1, .8f + .1f * (i % 3), .4f + .29f * (i % 3), shine * Sin(PI * y));
            }
        }

        void OnDestroy()
        {
            foreach (var sprite in new[] { burst, star, orb })
            {
                if (sprite == null) continue;
                Destroy(sprite.texture);
                Destroy(sprite);
            }
        }
    }
}
