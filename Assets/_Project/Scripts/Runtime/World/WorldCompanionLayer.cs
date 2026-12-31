using Aoqi.Data;
using UnityEngine;

namespace Aoqi.Runtime.World
{
    public sealed class WorldCompanionLayer : MonoBehaviour
    {
        const float FollowDist = 1.15f;
        const float FollowStopThreshold = 1.18f;

        PaperdollAssetStore store;
        WorldPaperdollView view;
        Transform player;
        SpriteRenderer qiqi, pet, shadow;
        PaperdollSkinMeta qiqiSkin, petSkin;
        Vector3 shoulder, trail;
        bool petBack, petRight;

        public void Initialize(PaperdollAssetStore assets, WorldPaperdollView avatar)
        {
            store = assets;
            view = avatar;
            player = assets.transform;

            qiqi = Create(transform, "Qiqi");
            shadow = Create(transform, "FollowShadow");
            pet = Create(transform, "FollowPet");

            Snap();
        }

        static SpriteRenderer Create(Transform parent, string label)
        {
            var sr = new GameObject(label).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent, false);
            return sr;
        }

        public void Refresh(PlayerSaveProfile save)
        {
            var data = save.Paperdoll;
            qiqiSkin = data.QiqiFollowing ? store.Skin(data.ActiveQiqiId) : null;
            var owned = save.FindPet(data.FollowPetInstanceId);
            var def = owned == null ? null : store.Catalog.FollowPets.Find(p => p.UnitId == owned.UnitId)
                ?? store.Catalog.FollowPets.Find(p => p.OfficialPetId == owned.UnitId);
            petSkin = def == null ? null : store.Skin(def.SkinId);
            qiqi.enabled = qiqiSkin != null;
            pet.enabled = shadow.enabled = petSkin != null;
        }

        // Player transform.position IS exact ground foot center (0, 0).
        Vector3 Feet => player.position;
        Vector3 Side => Vector3.right * (view.Right ? -1f : 1f);

        public void Snap()
        {
            shoulder = Feet + Side * 0.88f + Vector3.up * 0.04f;
            trail = Feet + Side * FollowDist + Vector3.up * 0.12f;
            petBack = view.Back;
            petRight = view.Right;
            UpdateSorting();
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            int frame = (int)(Time.time * 8f);

            Vector3 targetShoulder = Feet + Side * 0.88f + Vector3.up * 0.04f;
            shoulder = Vector3.Lerp(shoulder, targetShoulder, 1f - Mathf.Exp(-7f * dt));
            if (qiqiSkin != null)
            {
                Draw(qiqi, qiqiSkin, shoulder + Vector3.up * (0.09f * Mathf.Sin(Time.time * 3f)),
                    view.Back, view.Right, frame % 4);
            }

            Vector3 delta = Feet - trail;
            float distance = delta.magnitude;
            bool moving = distance > FollowStopThreshold;
            if (moving)
            {
                float step = Mathf.Min(distance - FollowDist, dt * (2.6f + distance * 2.0f));
                trail += delta.normalized * step;
                WorldGridPathfinder.ResolveFacing(delta.x, delta.y, ref petRight, ref petBack);
            }

            if (petSkin != null)
            {
                Draw(pet, petSkin, trail, petBack, petRight, moving ? frame % 4 : 4 + frame % 2);
                Draw(shadow, store.Skin(2), trail, false, false, 0);
            }

            UpdateSorting();
        }

        void UpdateSorting()
        {
            // Pure Renderer.sortingOrder (stride-80 bands, zero SortingGroup):
            // FollowPet above player (trail.y > player.y) sorts strictly BEHIND player;
            // FollowPet below player (trail.y < player.y) sorts strictly IN FRONT of player's shoes & name!
            if (pet) pet.sortingOrder = WorldDepthSort.EntityOrder(trail.y);
            if (shadow) shadow.sortingOrder = WorldDepthSort.EntityShadowOrder(trail.y);
            if (qiqi) qiqi.sortingOrder = WorldDepthSort.EntityBaseOrder(shoulder.y) + WorldDepthSort.QiqiVisualOffset;
        }

        void Draw(SpriteRenderer sr, PaperdollSkinMeta skin, Vector3 origin, bool back, bool right, int col)
        {
            if (skin == null) return;
            sr.sprite = store.Cell(skin, skin.Parts[0], back ? 1 : 0, col, out var offset);
            var scale = new Vector3(right ? -2f : 2f, 2f, 1f);
            sr.transform.localScale = scale;
            sr.transform.position = origin + Vector3.Scale(offset, scale);
        }
    }
}
