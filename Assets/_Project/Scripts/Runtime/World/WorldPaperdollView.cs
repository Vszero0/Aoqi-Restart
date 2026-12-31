using Aoqi.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aoqi.Runtime.World
{
    public sealed class WorldPaperdollView : MonoBehaviour
    {
        public enum Motion { Stand, Walk, Shoot, Ride, Fly }

        // Reusable by the user card. UI can read the same cells and convert offsets to pixels.
        public sealed class Pose
        {
            readonly PaperdollSkinMeta[] skins = new PaperdollSkinMeta[63];
            readonly PaperdollSkinPart[] parts = new PaperdollSkinPart[63];
            PaperdollAssetStore store;

            public void Compose(PaperdollAssetStore assets, PaperdollSaveData data)
            {
                store = assets;
                System.Array.Clear(parts, 0, parts.Length);
                foreach (var id in assets.Catalog.BaseClassic.Values) Add(id);
                foreach (var id in data.EquippedClothIds) Add(id);
                if (data.ActiveMountSkinId > 0) Add(data.ActiveMountSkinId);
            }

            void Add(int id)
            {
                var skin = store.Skin(id);
                if (skin == null) return;
                foreach (var part in skin.Parts)
                {
                    skins[part.Pos] = skin;
                    parts[part.Pos] = part;
                }
            }

            public Sprite Sample(int pos, Motion motion, bool back, int frame, out Vector3 offset)
            {
                offset = Vector3.zero;
                return parts[pos] == null ? null : store.Cell(skins[pos], parts[pos],
                    (int)motion * 2 + (back ? 1 : 0), frame, out offset);
            }

            public bool IsShadow(int pos) => skins[pos]?.Id == 2;
        }

        readonly Pose pose = new();
        readonly SpriteRenderer[] layers = new SpriteRenderer[63];
        PaperdollAssetStore store;
        PaperdollSaveData data;
        Motion motion;
        int baseOrder;
        float elapsed, moodTime;
        SpriteRenderer mood;
        PaperdollAssetStore.Strip bubble;
        public bool Back { get; private set; }
        public bool Right { get; private set; }

        public void Initialize(PaperdollAssetStore assets, int order)
        {
            store = assets;
            baseOrder = order;
            // Keep the entire stack between the background and scene foreground.
            gameObject.AddComponent<SortingGroup>().sortingOrder = order;
        }

        public void Apply(PaperdollSaveData appearance)
        {
            data = appearance;
            pose.Compose(store, data);
            Tick(Vector2.zero, 0);
        }

        void Face(Vector2 dir)
        {
            if (Mathf.Abs(dir.x) > .0001f) Right = dir.x > 0;
            if (Mathf.Abs(dir.y) > .0001f) Back = dir.y > 0;
        }

        public void Shoot(Vector2 dir)
        {
            Face(dir);
            motion = Motion.Shoot;
            elapsed = 0;
            Tick(Vector2.zero, 0);
        }

        public void PlayMood(int id)
        {
            var def = store.Catalog.Moods.Find(m => m.Id == id);
            if (def == null) return;
            bubble = store.Frames(def.Asset);
            moodTime = 0;
            if (!mood) mood = CreateLayer("Mood", 64);
        }

        SpriteRenderer CreateLayer(string label, int order)
        {
            var sr = new GameObject(label).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sortingOrder = baseOrder + order;
            return sr;
        }

        public void Tick(Vector2 delta, float dt)
        {
            if (data == null) return;
            elapsed += dt;
            if (motion != Motion.Shoot || elapsed >= .5f)
            {
                Face(delta);
                var next = data.IsFlying ? Motion.Fly : data.ActiveMountSkinId > 0 ? Motion.Ride :
                    delta.sqrMagnitude > .00000001f ? Motion.Walk : Motion.Stand;
                if (next != motion) elapsed = 0;
                motion = next;
            }

            float parentScale = Mathf.Max(.01f, transform.parent.lossyScale.x);
            float comp = 2f / parentScale;
            transform.localScale = new Vector3(Right ? -comp : comp, comp, 1);
            transform.localPosition = Vector3.up * (.60f / parentScale);
            float fps = motion switch { Motion.Stand => 6, Motion.Walk or Motion.Shoot => 10, _ => 8 };
            int frame = (int)(elapsed * fps);
            float lift = data.IsFlying ? .22f + .045f * Mathf.Sin(Time.time * 4) : 0;
            for (int pos = 0; pos < layers.Length; pos++)
            {
                var sprite = pose.Sample(pos, motion, Back, frame, out var offset);
                var sr = layers[pos];
                if (!sr && !sprite) continue;
                if (!sr) layers[pos] = sr = CreateLayer($"Part_{pos:D2}", 62 - pos);
                sr.sprite = sprite;
                if (!pose.IsShadow(pos)) offset.y += lift;
                sr.transform.localPosition = offset;
            }

            if (bubble == null) return;
            moodTime += dt;
            mood.transform.localPosition = Vector3.up * (1.32f + lift);
            mood.transform.localScale = new Vector3(Right ? -.5f : .5f, .5f, 1);
            mood.color = new Color(1, 1, 1, Mathf.Clamp01((2.8f - moodTime) / .4f));
            mood.sprite = bubble.At(moodTime);
            if (moodTime >= 2.8f)
            {
                mood.sprite = null;
                bubble = null;
            }
        }
    }
}
