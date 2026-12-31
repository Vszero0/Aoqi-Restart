using Aoqi.Data;
using UnityEngine;

namespace Aoqi.Runtime.World
{
    public sealed class WorldCompanionLayer : MonoBehaviour
    {
        PaperdollAssetStore store;
        WorldPaperdollView view;
        Transform player;
        SpriteRenderer qiqi, pet, shadow;
        PaperdollSkinMeta qiqiSkin, petSkin;
        Vector3 shoulder, trail;
        bool petBack, petRight;

        public void Initialize(PaperdollAssetStore assets, WorldPaperdollView avatar, int order)
        {
            store = assets;
            view = avatar;
            player = assets.transform;
            qiqi = Create("Qiqi", order + 1);
            pet = Create("FollowPet", order - 1);
            shadow = Create("FollowShadow", order - 2);
            Snap();
        }

        SpriteRenderer Create(string label, int order)
        {
            var sr = new GameObject(label).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sortingOrder = order;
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

        Vector3 Feet => player.position + Vector3.up * .6f;
        Vector3 Side => Vector3.right * (view.Right ? -1 : 1);

        public void Snap()
        {
            shoulder = Feet + Side * .92f;
            trail = Feet + Side * 1.45f;
            petBack = view.Back;
            petRight = view.Right;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            int frame = (int)(Time.time * 8f);
            shoulder = Vector3.Lerp(shoulder, Feet + Side * .92f, 1 - Mathf.Exp(-7 * dt));
            if (qiqiSkin != null)
                Draw(qiqi, qiqiSkin, shoulder + Vector3.up * (.09f * Mathf.Sin(Time.time * 3)),
                    view.Back, view.Right, frame % 4);

            var delta = Feet - trail;
            float distance = delta.magnitude;
            bool moving = distance > 1.46f;
            if (moving)
            {
                trail += delta.normalized * Mathf.Min(distance - 1.45f, dt * (3f + distance * 2));
                if (Mathf.Abs(delta.x) > .01f) petRight = delta.x > 0;
                petBack = delta.y > 0;
            }
            if (petSkin == null) return;
            Draw(pet, petSkin, trail, petBack, petRight, moving ? frame % 4 : 4 + frame % 2);
            Draw(shadow, store.Skin(2), trail, false, false, 0);
        }

        void Draw(SpriteRenderer sr, PaperdollSkinMeta skin, Vector3 origin, bool back, bool right, int col)
        {
            if (skin == null) return;
            sr.sprite = store.Cell(skin, skin.Parts[0], back ? 1 : 0, col, out var offset);
            var scale = new Vector3(right ? -2 : 2, 2, 1);
            sr.transform.localScale = scale;
            sr.transform.position = origin + Vector3.Scale(offset, scale);
        }
    }
}
