using System;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    // Pointer ownership survives a drag, but a cancelled press cannot be revived by re-entry.
    internal sealed class BlindBoxHold
    {
        readonly Action start, release, cancel;
        int? pointer;

        public BlindBoxHold(Action start, Action release, Action cancel)
        {
            this.start = start;
            this.release = release;
            this.cancel = cancel;
        }

        public bool Begin(int id)
        {
            if (pointer.HasValue) return false;
            pointer = id;
            start();
            return true;
        }

        public void Move(int id, bool inside)
        {
            if (pointer == id && !inside) Cancel();
        }

        public void End(int id, bool inside)
        {
            if (pointer != id) return;
            pointer = null;
            if (inside) release();
            else cancel();
        }

        public void Cancel()
        {
            if (pointer.HasValue) End(pointer.Value, false);
        }
    }

    // All positions use the 1920 x 1120 Flash stage. The lid and base share a 512px registration.
    internal sealed class BlindBoxStage
    {
        readonly Image dial, orbit, shadow, box, lid, rays, glow, seam, wave, left, right, star;
        readonly Image[] stars = new Image[12];
        readonly RectTransform gift;
        readonly Func<string, Sprite> load;
        static readonly Vector2 Center = new(960, -524);
        static readonly Color Gold = new(1f, .86f, .52f);

        readonly GiftPress press;

        // Freeze the visible silhouette at pointer down. The lid rises and the box contracts
        // during charging, so testing against the animated sprites would cancel a steady hand.
        sealed class GiftPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
            IInitializePotentialDragHandler, IDragHandler
        {
            public BlindBoxHold Hold;
            public Image Box, Lid;
            Matrix4x4 boxSpace, lidSpace;

            public void OnInitializePotentialDrag(PointerEventData data) => data.useDragThreshold = false;

            public void OnPointerDown(PointerEventData data)
            {
                if (data.button != PointerEventData.InputButton.Left || !Hold.Begin(data.pointerId)) return;
                boxSpace = Box.rectTransform.worldToLocalMatrix;
                lidSpace = Lid.rectTransform.worldToLocalMatrix;
            }

            static bool Hits(Image image, Matrix4x4 space, Vector3 world)
            {
                var uv = Rect.PointToNormalized(image.rectTransform.rect, space.MultiplyPoint3x4(world));
                return uv.x > 0 && uv.x < 1 && uv.y > 0 && uv.y < 1
                    && image.sprite.texture.GetPixelBilinear(uv.x, uv.y).a >= image.alphaHitTestMinimumThreshold;
            }

            bool Inside(PointerEventData data) =>
                RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)transform,
                    data.position, data.pressEventCamera, out var world)
                && (Hits(Box, boxSpace, world) || Hits(Lid, lidSpace, world));

            public void OnDrag(PointerEventData data) => Hold.Move(data.pointerId, Inside(data));

            public void OnPointerUp(PointerEventData data) =>
                Hold.End(data.pointerId, Application.isFocused && data.pointerCurrentRaycast.isValid && Inside(data));

            void OnDisable() => Hold.Cancel();
            void OnApplicationFocus(bool focused) { if (!focused) Hold?.Cancel(); }
            void OnApplicationPause(bool paused) { if (paused) Hold?.Cancel(); }
        }

        public void SetTappable(bool enabled)
        {
            if (!enabled) press.Hold.Cancel();
            box.raycastTarget = lid.raycastTarget = enabled;
        }

        public BlindBoxStage(RectTransform parent, Func<string, Sprite> load, Action startHold, Action release, Action cancel)
        {
            this.load = load;
            dial = Layer(parent, "dial", 900, 900);
            orbit = Layer(parent, "orbit", 800, 800);
            shadow = Layer(parent, "pool", 690, 132);
            left = Layer(parent, "wing", 534, 254);
            right = Layer(parent, "wing", 534, 254);
            gift = Node(parent, "Gift", 0, 0, 0, 0);
            box = Layer(gift, "base", 512, 512);
            rays = Layer(gift, "rays", 720, 735);
            glow = Layer(gift, "glow", 464, 258);
            lid = Layer(gift, "lid", 512, 512);
            box.alphaHitTestMinimumThreshold = lid.alphaHitTestMinimumThreshold = .2f;
            press = gift.gameObject.AddComponent<GiftPress>();
            press.Box = box;
            press.Lid = lid;
            press.Hold = new BlindBoxHold(startHold, release, cancel);
            seam = Layer(gift, "shine", 820, 151);
            wave = Layer(parent, "orbit", 970, 970);
            star = Layer(parent, "star", 284, 270);
            for (int i = 0; i < stars.Length; i++)
                stars[i] = Layer(parent, i % 3 == 0 ? "spark" : "glint", 72, 72);
        }

        Image Layer(Transform parent, string key, float width, float height)
        {
            var rt = Node(parent, key, 0, 0, width, height);
            rt.pivot = Vector2.one * .5f;
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = load(key);
            image.raycastTarget = false;
            return image;
        }

        static void Pose(Image image, Vector2 center, float scale, float angle, float alpha, Color tint, bool mirror = false)
        {
            image.enabled = alpha > .001f;
            if (!image.enabled) return;
            var rt = image.rectTransform;
            rt.anchoredPosition = center;
            rt.localScale = new Vector3(mirror ? -scale : scale, scale, 1);
            rt.localRotation = Quaternion.Euler(0, 0, angle);
            tint.a = Mathf.Clamp01(alpha);
            image.color = tint;
        }

        static float Ease(float t) => 1 - Mathf.Pow(1 - Mathf.Clamp01(t), 3);

        // Stars spiral in while charging, then travel out with the expanding ring.
        void Sky(float time, float alpha, float charge, float burst, float display, Color tint)
        {
            var center = Center + Vector2.up * (58 * display);
            float radius = .88f + .11f * display - .17f * charge + .21f * Mathf.Sin(burst * Mathf.PI);
            float spin = burst > 0 ? 1 + Ease(burst) : charge;
            Pose(dial, center, radius, time * 9 + spin * 82, alpha * .82f, Color.white);
            Pose(orbit, center, radius * 1.14f, -time * 13 - spin * 66, alpha * .72f, tint);
            Pose(shadow, new Vector2(960, -796), .84f + .21f * charge, 0, alpha * .68f, tint);
            Pose(wave, center, .25f + Ease(burst) * 1.56f, 0, 3 * burst * (1 - burst), Color.white);
            for (int i = 0; i < stars.Length; i++)
            {
                float cycle = i * Mathf.PI / 6 + .29f * time + 3.2f * spin;
                var dir = new Vector2(Mathf.Cos(cycle), Mathf.Sin(cycle));
                float size = .62f + .34f * Mathf.Sin(4 * time + i * 13.6f);
                float r = (i % 2 == 0 ? 425 : 356) * radius * (1 - .7f * charge)
                    + Mathf.Sin(burst * Mathf.PI) * 380;
                Pose(stars[i], center + dir * r, size + .4f * charge, 30 * time, alpha, i % 2 == 0 ? Color.white : tint);
            }
        }

        public void Present(float time, Vector2 origin, float fly, float charge, float burst, Color tint)
        {
            float arrive = Ease(fly);
            float lift = Ease(burst * 1.35f);
            float pull = charge * (1 - lift);
            Sky(time, arrive, pull, burst, 0, tint);
            left.enabled = right.enabled = false;
            gift.gameObject.SetActive(true);
            float bob = Mathf.Sin(time * 3) * 10 * arrive * (1 - charge);
            float depress = Mathf.SmoothStep(0, 1, pull * 6);
            float tremble = Mathf.Sin(86 * time) * 6 * Mathf.Clamp01((pull - .16f) * 1.2f);
            float pulse = Mathf.Sin(8 * time) * pull * pull;
            gift.anchoredPosition = Vector2.Lerp(origin, Center, arrive)
                + new Vector2(tremble, bob - 15 * depress + 126 * Mathf.Sin(fly * Mathf.PI));
            float scale = .29f + .69f * arrive - .07f * depress - .08f * pull + .012f * pulse + .24f * lift;
            gift.localScale = new Vector3(scale, scale, 1);
            gift.localEulerAngles = Vector3.forward * (Mathf.Sin(fly * Mathf.PI) * -13 + .18f * bob);
            float fade = 1 - Mathf.SmoothStep(0, 1, burst * 1.8f);
            Pose(box, Vector2.down * (360 * burst * burst), 1, 0, fade, Color.white);
            Pose(lid, new Vector2(182 * lift, (38 + 4 * pulse) * Mathf.SmoothStep(0, 1, (pull - .55f) / .45f) + 440 * lift), 1, -38 * lift + 1.8f * pull, fade, Color.white);
            float emerge = Ease((burst - .23f) * 1.55f);
            Pose(star, Center + Vector2.up * (92 * emerge - 40), .25f + .75f * emerge,
                144 * (emerge - 1), emerge, Color.white);
            float light = Mathf.Clamp01(charge * charge * (.66f + .12f * pulse) + lift * 1.6f) * (1 - Mathf.SmoothStep(0, 1, burst));
            Pose(glow, Vector2.up * 27, .92f + lift, 0, light, Gold);
            Pose(rays, Vector2.up * (266 + lift * 74), .8f + .3f * lift, 0, light, tint);
            Pose(seam, Vector2.up * (16 + 12 * pull), .46f + pull * .7f + lift * 1.82f, 0,
                (.25f + .18f * Mathf.Sin(4 * time) + charge) * arrive * (1 - burst), Gold);
        }

        public void Showcase(float time, float enter, BlindBoxRarity rarity, Color tint)
        {
            gift.gameObject.SetActive(false);
            Pose(star, Center + Vector2.up * 52, 1 + enter, -30 * enter, 1 - 3 * enter, Color.white);
            Sky(time, 1, 0, 1, Ease(enter), tint);
            float spread = Ease(enter);
            float extent = rarity == BlindBoxRarity.Legendary ? 1f : .79f;
            float alpha = rarity >= BlindBoxRarity.Epic ? spread : 0;
            float tilt = (1 - spread) * 45 + 4 * Mathf.Sin(time * 2);
            float offset = 225 + 210 * spread * extent;
            float y = -420 + 60 * spread + 12 * Mathf.Sin(time * 2);
            Pose(left, new Vector2(960 - offset, y), extent, tilt, alpha, Color.white);
            Pose(right, new Vector2(960 + offset, y), extent, -tilt, alpha, Color.white, true);
        }
    }
}
