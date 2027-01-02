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
        float petShrinkTimer, petSquashTimer, petCheerTimer;

        public Vector3 FollowPetPosition => trail;
        public bool HasFollowPet => petSkin != null && pet != null && pet.enabled;

        public bool TryApplyMagicHit(Vector2 worldPos, string effectKind, out Vector2 hitPos, out Transform followTarget)
        {
            hitPos = default;
            followTarget = null;
            if (!HasFollowPet) return false;
            if (Vector2.Distance(worldPos, (Vector2)trail + new Vector2(0f, 0.35f)) > 1.05f) return false;

            switch (effectKind)
            {
                case "shrink":
                    petShrinkTimer = 5.0f;
                    break;
                case "slap":
                    petSquashTimer = 1.6f;
                    break;
                default:
                    petCheerTimer = 2.0f;
                    break;
            }
            hitPos = trail;
            followTarget = pet.transform;
            return true;
        }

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

            if (petShrinkTimer > 0f) petShrinkTimer = Mathf.Max(0f, petShrinkTimer - dt);
            if (petSquashTimer > 0f) petSquashTimer = Mathf.Max(0f, petSquashTimer - dt);
            if (petCheerTimer > 0f) petCheerTimer = Mathf.Max(0f, petCheerTimer - dt);

            if (petSkin != null)
            {
                float sMul = petShrinkTimer > 0f ? 0.68f : 1f;
                float sxMul = sMul;
                float syMul = sMul;
                float hopY = 0f;
                if (petSquashTimer > 0f)
                {
                    float w = Mathf.Sin(petSquashTimer * 18f) * 0.22f * Mathf.Clamp01(petSquashTimer);
                    sxMul *= 1f + w;
                    syMul *= 1f - w * 0.85f;
                }
                else if (petCheerTimer > 0f)
                {
                    hopY = Mathf.Abs(Mathf.Sin(petCheerTimer * 10f)) * 0.26f;
                }
                Draw(pet, petSkin, trail + Vector3.up * hopY, petBack, petRight, moving ? frame % 4 : 4 + frame % 2, sxMul, syMul);
                Draw(shadow, store.Skin(2), trail, false, false, 0, sMul, sMul);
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

        void Draw(SpriteRenderer sr, PaperdollSkinMeta skin, Vector3 origin, bool back, bool right, int col,
            float scaleXMul = 1f, float scaleYMul = 1f)
        {
            if (skin == null) return;
            sr.sprite = store.Cell(skin, skin.Parts[0], back ? 1 : 0, col, out var offset);
            var scale = new Vector3((right ? -2f : 2f) * scaleXMul, 2f * scaleYMul, 1f);
            sr.transform.localScale = scale;
            sr.transform.position = origin + Vector3.Scale(offset, scale);
        }
    }
}
