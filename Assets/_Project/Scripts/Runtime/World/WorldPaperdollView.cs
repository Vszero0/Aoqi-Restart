using Aoqi.Data;
using UnityEngine;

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
        float elapsed, moodTime;
        int currentBaseOrder = int.MinValue;
        SpriteRenderer footRing;
        SpriteRenderer mood;
        PaperdollAssetStore.Strip bubble;
        bool back;
        bool right;

        public bool Back => back;
        public bool Right => right;

        public void Initialize(PaperdollAssetStore assets)
        {
            store = assets;
            // Official light-blue 4-point compass foot ring (play_res.swf -> SelectedSymbol)
            // Sits directly above Pos 61 shadow (+1) and below character shoes (Pos 35 -> +28).
            var ringSprite = store.Slice("ui/world/selected_symbol.png", null, Vector2.one * 0.5f, 200f);
            if (ringSprite != null)
            {
                footRing = CreateLayer("FootRing", WorldDepthSort.FootRingOffset);
                footRing.sprite = ringSprite;
                // Exact official Flash SelectedSymbolHelper.as offset (+2, +5) converted to Unity Y-up
                footRing.transform.localPosition = new Vector3(0.02f, -0.05f, 0f);
            }
        }

        public void SetBaseOrder(int baseOrder)
        {
            if (currentBaseOrder == baseOrder) return;
            currentBaseOrder = baseOrder;
            if (footRing) footRing.sortingOrder = baseOrder + WorldDepthSort.FootRingOffset;
            if (mood) mood.sortingOrder = baseOrder + WorldDepthSort.MoodOffset;
            for (int pos = 0; pos < layers.Length; pos++)
            {
                if (layers[pos]) layers[pos].sortingOrder = baseOrder + LocalLayerOffset(pos);
            }
        }

        static int LocalLayerOffset(int pos) => pos == 62 ? 0 : pos == 61 ? WorldDepthSort.ShadowOffset : (63 - pos);

        public void Apply(PaperdollSaveData appearance)
        {
            data = appearance;
            pose.Compose(store, data);
            Tick(false, Vector2.zero, 0f);
        }

        public void Shoot(Vector2 dir)
        {
            WorldGridPathfinder.ResolveFacing(dir.x, dir.y, ref right, ref back);
            motion = Motion.Shoot;
            elapsed = 0f;
            Tick(false, Vector2.zero, 0f);
        }

        public void PlayMood(int id)
        {
            var def = store.Catalog.Moods.Find(m => m.Id == id);
            if (def == null) return;
            bubble = store.Frames(def.Asset);
            moodTime = 0f;
            if (!mood) mood = CreateLayer("Mood", WorldDepthSort.MoodOffset);
        }

        SpriteRenderer CreateLayer(string label, int localOffset)
        {
            var sr = new GameObject(label).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            int baseOrd = currentBaseOrder == int.MinValue ? 0 : currentBaseOrder;
            sr.sortingOrder = baseOrd + localOffset;
            return sr;
        }

        public void Tick(bool moving, Vector2 moveDir, float dt)
        {
            if (data == null) return;
            elapsed += dt;
            if (motion != Motion.Shoot || elapsed >= 0.5f)
            {
                if (moving && moveDir.sqrMagnitude > 1e-6f)
                    WorldGridPathfinder.ResolveFacing(moveDir.x, moveDir.y, ref right, ref back);
                var next = data.IsFlying ? Motion.Fly : data.ActiveMountSkinId > 0 ? Motion.Ride :
                    moving ? Motion.Walk : Motion.Stand;
                if (next != motion) elapsed = 0f;
                motion = next;
            }

            // WorldPlayer.transform.position IS the exact ground foot center (0, 0)!
            float parentScale = Mathf.Max(0.01f, transform.parent.lossyScale.x);
            float comp = 2f / parentScale;
            transform.localScale = new Vector3(right ? -comp : comp, comp, 1f);
            transform.localPosition = Vector3.zero;

            float fps = motion switch { Motion.Stand => 6f, Motion.Walk or Motion.Shoot => 10f, _ => 8f };
            int frame = (int)(elapsed * fps);
            float lift = data.IsFlying ? 0.22f + 0.045f * Mathf.Sin(Time.time * 4f) : 0f;

            for (int pos = 0; pos < layers.Length; pos++)
            {
                var sprite = pose.Sample(pos, motion, back, frame, out var offset);
                var sr = layers[pos];
                if (!sr && !sprite) continue;
                if (!sr) layers[pos] = sr = CreateLayer($"Part_{pos:D2}", LocalLayerOffset(pos));
                sr.sprite = sprite;
                if (!pose.IsShadow(pos)) offset.y += lift;
                sr.transform.localPosition = offset;
            }

            if (footRing)
                footRing.transform.localScale = new Vector3(right ? -1f : 1f, 1f, 1f);

            if (bubble == null) return;
            moodTime += dt;
            mood.transform.localPosition = Vector3.up * (1.32f + lift);
            mood.transform.localScale = new Vector3(right ? -0.5f : 0.5f, 0.5f, 1f);
            mood.color = new Color(1f, 1f, 1f, Mathf.Clamp01((2.8f - moodTime) / 0.4f));
            mood.sprite = bubble.At(moodTime);
            if (moodTime >= 2.8f)
            {
                mood.sprite = null;
                bubble = null;
            }
        }
    }
}
