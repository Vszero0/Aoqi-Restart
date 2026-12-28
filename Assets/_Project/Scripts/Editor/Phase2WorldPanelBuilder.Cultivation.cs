using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Aoqi.Runtime.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Bag = Aoqi.Runtime.UI.PetBagPanelController;

namespace Aoqi.Editor
{
    public static partial class Phase2WorldPanelBuilder
    {
        static Bag.IdSprite[] LoadCultivationIcons(string folder, string prefix)
        {
            var icons = new List<Bag.IdSprite>();
            foreach (string path in Directory.GetFiles(ArtUiRoot + "/Icons/" + folder, prefix + "*.png", SearchOption.AllDirectories))
            {
                if (int.TryParse(Path.GetFileNameWithoutExtension(path).Substring(prefix.Length), out int id))
                    icons.Add(new Bag.IdSprite { Id = id, Sprite = LoadSprite(path.Replace('\\', '/')) });
            }
            icons.Sort((a, b) => a.Id.CompareTo(b.Id));
            return icons.ToArray();
        }

        static Bag.CultivationView BuildCultivation(RectTransform root, RectTransform level, RectTransform gift,
            RectTransform stars, RectTransform items, TMP_FontAsset font, Dictionary<string, Sprite> sprites, JObject cfg)
        {
            Color ink = new Color32(16, 52, 87, 255);
            var view = new Bag.CultivationView
            {
                ItemIcons = LoadCultivationIcons("Items", "item_"),
                StarGodIcons = LoadCultivationIcons("StarGods", "sg_")
            };
            var areas = cfg["areas"];
            TMP_Text Label(RectTransform parent, string name, string content, int size, float x, float y,
                float width, float height, bool light = false)
            {
                var t = CreateText(name, parent, content, size, light ? Color.white : ink, TextAlignmentOptions.Center, font);
                PlaceTopLeft(t.rectTransform, x, y, width, height);
                t.enableAutoSizing = t.enableWordWrapping = t.raycastTarget = false;
                t.fontStyle = FontStyles.Normal;
                if (light)
                {
                    t.outlineColor = new Color32(8, 31, 66, 255);
                    t.outlineWidth = .34f;
                }
                return t;
            }

            Button Hit(RectTransform parent, string name, float x, float y, float width, float height, Sprite art = null)
            {
                var image = CreateImage(name, parent, art, Image.Type.Simple);
                PlaceTopLeft(image.rectTransform, x, y, width, height);
                if (art == null) image.color = Color.clear;
                var button = image.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                return button;
            }

            Button Action(RectTransform parent, string name, string title, float x, float y, float width)
            {
                var b = Hit(parent, name, x, y, width, 60, sprites["cult_action"]);
                Label((RectTransform)b.transform, "Label", title, 24, 0, 0, width, 55);
                return b;
            }

            Image Icon(RectTransform parent, int x, int y, int w, int h, bool hover = false)
            {
                var icon = CreateImage("Icon", parent, null, Image.Type.Simple);
                PlaceTopLeft(icon.rectTransform, x, y, w, h);
                icon.preserveAspect = true;
                icon.raycastTarget = hover;
                icon.enabled = false;
                return icon;
            }

            Button Official(RectTransform parent, string key, string name = null, JToken rect = null)
            {
                var r = rect ?? areas[key];
                return Hit(parent, name ?? key, (int)r["x"], (int)r["y"], (int)r["w"], (int)r["h"], sprites[key]);
            }

            TMP_Text Counter(RectTransform parent, string name, string key, int size)
            {
                var r = areas[key];
                var text = Label(parent, name, "", size, key == "my_exp_text" ? 1442 : (int)r["x"],
                    (int)r["y"], (int)r["w"], (int)r["h"], true);
                text.alignment = TextAlignmentOptions.MidlineLeft;
                text.enableAutoSizing = true;
                text.fontSizeMin = 18;
                text.fontSizeMax = size;
                text.outlineWidth = .20f;
                return text;
            }

            view.Pool = Counter(level, "SharedExpPool", "my_exp_text", 26);
            // The crystal in Sprite 2675 extends to stage x=1458 inside the text rect.
            view.Pool.margin = new Vector4(20, 0, 0, 0);
            view.Convert = Official(level, "btn_switch_exp");
            view.Fruits = Official(level, "btn_gain_exp");
            view.One = Official(level, "btn_up_one");
            view.Ten = Official(level, "btn_up_ten");
            view.Max = Official(level, "btn_up_max");
            view.Reform = Hit(gift, "btnUpgradeOuter", 1213, 599, 209, 56);
            view.Potion = Hit(gift, "btnUseItem", 1452, 599, 209, 56);
            view.Hunt = Hit(stars, "btnGainStarGod", 1694, 568, 96, 96);
            view.Wheel = new Button[5];
            view.WheelIcons = new Image[5];
            view.StarNames = new TMP_Text[5];
            var socket = LoadSprite(PanelsArtRoot + "/StarHunt/star_slot_circle.png");
            var ring = areas["dev_stargod"];
            int cx = (int)ring["x"] + 369, cy = (int)ring["y"] + 271;
            for (int i = 0; i < view.Wheel.Length; i++)
            {
                float angle = i * 72f * Mathf.Deg2Rad;
                int x = cx + Mathf.RoundToInt(146f * Mathf.Sin(angle)) - 59;
                int y = cy - Mathf.RoundToInt(146f * Mathf.Cos(angle)) - 59;
                var slot = view.Wheel[i] = Hit(stars, $"mcStarGod{i}", x, y, 118, 118, socket);
                view.WheelIcons[i] = Icon((RectTransform)slot.transform, 15, 11, 88, 88);
                view.StarNames[i] = Label((RectTransform)slot.transform, "Name", "", 20, -20, 92, 158, 28, true);
            }

            view.Back = Hit(items, "pageup", 1346, 632, 46, 52);
            view.Forward = Hit(items, "pagedown", 1495, 632, 46, 52);
            view.Grid = new Button[12];
            view.GridIcons = new Image[12];
            view.Counts = new TMP_Text[12];
            for (int i = 0; i < 12; i++)
            {
                var cell = view.Grid[i] = Hit(items, $"ivres{i}", 1120 + i % 4 * 163, 174 + i / 4 * 155, 138, 138);
                var rt = (RectTransform)cell.transform;
                view.GridIcons[i] = Icon(rt, 15, 6, 108, 96);
                view.Counts[i] = Label(rt, "Quantity", "", 22, 0, 104, 138, 34, true);
                view.Counts[i].outlineWidth = .22f;
            }

            var layer = CreateLayerGroup("SwitchExpModal", root);
            layer.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .48f);
            CreateRectImage("Frame", layer, sprites["switch_exp_bg"], areas["switch_exp_bg"]).raycastTarget = false;
            var exp = view.SwitchExpModal = new Bag.SwitchExpView
            {
                Root = layer.gameObject,
                Close = Official(layer, "switch_exp_close"),
                MyExpText = Counter(layer, "MyExpText", "switch_my_exp_text", 28),
                GainExpText = Counter(layer, "GainExpText", "switch_gain_exp_text", 28),
                Previous = Official(layer, "switch_exp_l"),
                Next = Official(layer, "switch_exp_r"),
                SelectAllBtn = Official(layer, "switch_exp_all", "SelectAllBtn"),
                ConfirmBtn = Official(layer, "switch_exp_confirm", "ConfirmBtn"),
                Empty = Label(layer, "Empty", "暂无可转化的经验果（直通升级果请前往「道具」页直接使用）",
                    28, 460, 540, 960, 70, true),
                Feedback = Label(layer, "Feedback", "", 28, 283, 966, 1314, 46, true),
                Slots = new Bag.SwitchExpSlot[8]
            };
            exp.Feedback.color = new Color32(255, 227, 104, 255);
            var colors = exp.ConfirmBtn.colors;
            colors.disabledColor = new Color(.68f, .68f, .68f, .78f);
            exp.ConfirmBtn.colors = colors;
            exp.SelectAllBtn.colors = colors;
            for (int i = 0; i < exp.Slots.Length; i++)
            {
                var r = cfg["switchExpSlots"][i];
                var group = CreateLayerGroup($"Fruit{i}", layer);
                var circle = CreateRectImage("Slot", group, sprites["switch_exp_slot"], r["slot"]);
                circle.raycastTarget = false;
                var rt = circle.rectTransform;
                var slot = exp.Slots[i] = new Bag.SwitchExpSlot
                {
                    Root = group.gameObject,
                    Icon = Icon(rt, 22, 12, 116, 108, true),
                    OwnedText = Label(rt, "OwnedText", "", 21, 52, 96, 92, 30, true),
                    SelectedText = Label(rt, "SelectedText", "0", 22, 26, 139, 109, 34, true),
                    Minus = Official(group, "switch_exp_ls", "BtnMinus", r["ls"]),
                    Plus = Official(group, "switch_exp_rs", "BtnPlus", r["rs"]),
                    Max = Official(group, "switch_exp_max", "BtnMax", r["max"])
                };
                slot.OwnedText.alignment = TextAlignmentOptions.MidlineRight;
                slot.OwnedText.outlineWidth = .25f;
                slot.SelectedText.outlineWidth = .20f;
            }
            exp.Root.SetActive(false);

            Bag.CultivationModal Panel(string name, string title, string empty, string footer, string action,
                bool potion = false)
            {
                var parent = CreateLayerGroup(name, root);
                var panel = new Bag.CultivationModal { Root = parent.gameObject };
                var blocker = parent.gameObject.AddComponent<Image>();
                blocker.color = Color.clear;
                int left = potion ? 401 : 283, top = potion ? 166 : 145, width = potion ? 1138 : 1314;
                var bg = CreateImage("Frame", parent, sprites[potion ? "cult_gift_panel" : "cult_exp_panel"], Image.Type.Simple);
                PlaceTopLeft(bg.rectTransform, left, top, width, 813);
                bg.raycastTarget = false;
                panel.Close = Hit(parent, "btnClose", left + width - 92, top, 68, 64);
                Label(parent, "Title", title, 32, left, top, width, 64, true);
                panel.Header = Label(parent, "Header", "", 28, left + 65, top + 95, width - 130, 90);
                panel.Footer = Label(parent, "Instructions", footer, 24, left + 42, top + 698, width - 84, 76);
                panel.Feedback = Label(parent, "Feedback", "", 28, 160, 982, 1600, 58, true);
                panel.Empty = Label(parent, "Empty", empty, 28, left, top + 385, width, 96);

                var viewport = CreateLayerGroup("Viewport", parent);
                int listWidth = width - 160;
                PlaceTopLeft(viewport, left + 80, top + 218, listWidth, 460);
                viewport.gameObject.AddComponent<Image>().color = Color.clear;
                viewport.gameObject.AddComponent<RectMask2D>();
                var list = panel.List = viewport.gameObject.AddComponent<ScrollRect>();
                list.viewport = viewport;
                list.horizontal = false;
                list.movementType = ScrollRect.MovementType.Clamped;
                list.scrollSensitivity = 55;
                list.content = CreateLayerGroup("Content", viewport);
                PlaceTopLeft(list.content, 0, 0, listWidth, 0);
                var row = panel.RowTemplate = Hit(list.content, "Row", 0, 0, listWidth, 76);
                var rt = (RectTransform)row.transform;
                Icon(rt, 8, 8, 60, 60);
                Label(rt, "Description", "", 27, 78, 0, listWidth - 328, 76, !potion);
                var face = CreateImage("Use", rt, sprites["cult_action"], Image.Type.Simple);
                face.raycastTarget = false;
                PlaceTopLeft(face.rectTransform, listWidth - 232, 8, 214, 60);
                Label(face.rectTransform, "Label", action, 25, 0, 0, 214, 55);
                row.gameObject.SetActive(false);
                panel.Root.SetActive(false);
                return panel;
            }

            view.GiftPotionModal = Panel("GiftPotionModal", "天赋药水", "暂无天赋药水",
                "每次使用一瓶。天赋没有提升时不消耗药水。", "使用", potion: true);
            view.StarGodDrawer = Panel("StarGodDrawer", "星神装卸与升级", "暂无闲置星神", "", "装备");
            var drawer = (RectTransform)view.StarGodDrawer.Root.transform;
            PlaceTopLeft(view.StarGodDrawer.Header.rectTransform, 341, 240, 741, 90);
            view.Unequip = Action(drawer, "Unequip", "卸下", 1084, 257, 154);
            view.Feed = Action(drawer, "Devour", "喂星元升级", 1254, 257, 244);
            return view;
        }
    }
}
