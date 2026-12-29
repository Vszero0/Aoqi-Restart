using System;
using Aoqi.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed partial class PetBagPanelController
    {
        public event Action<string> OnOpenStarPackageRequested;
        ItemHoverTooltip starTooltip;
        readonly Image[] recommendations = new Image[3];
        readonly GameObject[] starLocks = new GameObject[3];

        static void PlaceStarPart(Component part, float x, float y, float w, float h)
        {
            var rt = (RectTransform)part.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.up;
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        void BindStarPage()
        {
            var page = Dev.Hunt.transform.parent;
            starTooltip = new ItemHoverTooltip((RectTransform)transform, cache);
            Dev.Hunt.onClick.AddListener(() => OnOpenStarHuntRequested?.Invoke());

            TMP_Text Caption(Transform parent, string text, float size)
            {
                var label = Instantiate(Dev.StarNames[0], parent, false);
                label.enableAutoSizing = false;
                label.fontSize = size;
                label.alignment = TextAlignmentOptions.Center;
                label.text = text;
                label.raycastTarget = false;
                return label;
            }

            Image Art(Transform parent, string name, Sprite sprite, Color tint)
            {
                var image = new GameObject(name, typeof(Image)).GetComponent<Image>();
                image.transform.SetParent(parent, false);
                image.raycastTarget = false;
                image.sprite = sprite;
                image.color = tint;
                return image;
            }

            var strengthen = Art(page, "StrengthenStars", CultIcon("yellow"), Color.white);
            if (!strengthen.sprite) strengthen.color = new Color32(255, 197, 24, 255);
            PlaceStarPart(strengthen, 1342, 615, 188, 58);
            strengthen.raycastTarget = true;
            var action = strengthen.gameObject.AddComponent<Button>();
            action.targetGraphic = strengthen;
            action.onClick.AddListener(OpenStarPackage);
            var title = Caption(strengthen.transform, "强化星神", 32);
            title.color = new Color32(112, 54, 8, 255);
            PlaceStarPart(title, 0, 0, 188, 58);

            var recommended = Caption(page, "推荐星神", 26);
            PlaceStarPart(recommended, 1076, 569, 148, 36);
            // WorldScene and the prefab both serialize the frame on the slot itself.
            // Use Unity's object check so missing Sprite references also fall back.
            var socket = Dev.Wheel[0].image.sprite;
            if (!socket) socket = CultIcon("star_slot");
            for (int i = 0; i < Dev.Wheel.Length; i++)
            {
                var slot = Dev.Wheel[i];
                slot.gameObject.SetActive(i < 3);
                if (i >= 3) continue;
                int index = i;
                if (socket) slot.image.sprite = socket;
                slot.image.color = slot.image.sprite ? Color.white : Color.clear;
                PlaceStarPart(slot, i == 0 ? 1364 : i == 1 ? 1216 : 1512, i == 0 ? 222 : 412, 144, 144);
                PlaceStarPart(Dev.WheelIcons[i], 20, 20, 104, 104);
                PlaceStarPart(Dev.StarNames[i], -8, 94, 160, 32);
                BindDetail(slot, anchor => InspectStar(index, anchor));
                slot.onClick.AddListener(() =>
                {
                    if (Equipped(index) == null) OpenStarPackage();
                    else InspectStar(index, (RectTransform)slot.transform);
                });

                var gold = new Color32(255, 211, 85, 255);
                var padlock = Art(slot.transform, "Locked", null, gold);
                PlaceStarPart(padlock, 51, 54, 42, 30);
                starLocks[i] = padlock.gameObject;
                PlaceStarPart(Art(padlock.transform, "Left", null, gold), 7, -16, 5, 17);
                PlaceStarPart(Art(padlock.transform, "Right", null, gold), 30, -16, 5, 17);
                PlaceStarPart(Art(padlock.transform, "Top", null, gold), 7, -19, 28, 5);
                PlaceStarPart(Art(padlock.transform, "Key", null, Color.black), 18, 9, 6, 12);

                var frame = Art(page, $"RecommendedStar{i}", socket, socket ? Color.white : Color.clear);
                PlaceStarPart(frame, 1080 + 56 * i, 607, 54, 54);
                frame.raycastTarget = true;
                recommendations[i] = Art(frame.transform, "Icon", null, Color.white);
                PlaceStarPart(recommendations[i], 7, 7, 40, 40);
                BindDetail(frame, anchor =>
                {
                    var def = StarHuntPanelController.Present(Catalog.Stars[Recommendation(index)], Config);
                    starTooltip.ShowStar(anchor, Save, def);
                });
            }
        }

        void OpenStarPackage() => OnOpenStarPackageRequested?.Invoke(selected.InstanceId);

        int Recommendation(int index) => index switch
        {
            0 => Catalog.Pets[selected.UnitId].AttackChannel == "physical" ? 30 : 31,
            1 => 32, // 无双
            _ => 51  // 气吞山河
        };

        void InspectStar(int index, RectTransform anchor)
        {
            var star = Equipped(index);
            if (star == null) return;
            var def = StarHuntPanelController.Present(Catalog.Stars[star.ConfigId], Config);
            starTooltip.ShowStar(anchor, Save, def, star);
        }

        void RenderStarPage()
        {
            var template = Catalog.Pets[selected.UnitId];
            int open = template.OpenSlots(selected.Level);
            for (int i = 0; i < 3; i++)
            {
                var star = Equipped(i);
                int id = Recommendation(i);
                StarGodIcon.Bind(recommendations[i], cache, id, GetStarIcon(id));
                StarGodIcon.Bind(Dev.WheelIcons[i], cache, star?.ConfigId ?? 0, star == null ? null : GetStarIcon(star.ConfigId));
                Dev.Wheel[i].interactable = i < open;
                starLocks[i].SetActive(i >= open);
                Dev.StarNames[i].text = i >= open ? $"{template.StarGodSlotLevels[i]}级解锁" :
                    star == null ? "" : $"{Config.Stars[star.ConfigId].Name} Lv.{star.Level}";
            }
        }
    }
}
