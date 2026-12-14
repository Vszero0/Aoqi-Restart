using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class SandboxWidgets
    {
        readonly Font font;
        internal Font Font => font;
        internal static readonly Color Ink = new Color(.025f, .07f, .16f, .91f);
        internal static readonly Color Gold = new Color(1, .83f, .35f);
        internal SandboxWidgets(Font font) => this.font = font;

        internal RectTransform Box(Transform parent, string name, float left, float up, float width, float height)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(left, up);
            return rect;
        }

        internal Image Panel(Transform parent, Color color, float left, float up, float width, float height, Sprite sprite = null)
        {
            var image = Box(parent, "Panel", left, up, width, height).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            image.sprite = sprite;
            return image;
        }

        internal Text Label(Transform parent, string value, float left, float up, float width, float height, int size)
        {
            var label = Box(parent, "Label", left, up, width, height).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            label.text = value;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            return label;
        }

        internal Text Button(Transform parent, string title, float left, float up, float width, Action click, bool accent = false)
        {
            var image = Panel(parent, accent ? new Color(.98f,.71f,.24f) : new Color(.12f,.26f,.43f,.9f), left, up, width, 27);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => click());
            var text = Label(image.transform, title, 0, 0, width, 27, 12);
            if (accent) text.color = Ink;
            return text;
        }
    }

    internal sealed class BattleStageView
    {
        readonly ExternalAssetProvider assets;
        readonly Font font;
        readonly Camera camera;
        readonly Transform field;
        readonly SpriteRenderer background;
        readonly Canvas cutin;
        readonly Image shade, banner, portrait, titleArt;
        readonly Text headline;
        readonly Dictionary<string, UnitActorView> actors = new();
        readonly List<Func<float, bool>> animations = new();
        readonly List<(Vector2 feet, Side side, int slot)> cells = new();
        Action<Side, int> change;
        Transform board;
        int screenWidth, screenHeight;
        float bannerTime, shakeTime, strength;
        internal UnitActorView this[string id] => actors[id];
        internal static Color TeamColor(Side side) => side == Side.A ? new Color(.31f,.89f,1) : new Color(1,.56f,.41f);

        internal BattleStageView(Transform root, SandboxWidgets ui, ExternalAssetProvider assets)
        {
            this.assets = assets;
            font = ui.Font;
            camera = Camera.main;
            if (!camera)
            {
                camera = new GameObject("Main Camera").AddComponent<Camera>();
                camera.tag = "MainCamera";
            }
            camera.orthographic = true;
            camera.transform.SetPositionAndRotation(new Vector3(0, 0, -10), Quaternion.identity);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.025f, .05f, .13f);
            field = Node(root.parent, "Battlefield", Vector2.zero);
            background = Draw(root.parent, "Background", null, 0, Vector2.zero, Vector2.one, Color.white);
            var overlay = ui.Box(root, "Cutin", 0, 0, 0, 0);
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            cutin = overlay.gameObject.AddComponent<Canvas>();
            shade = ui.Panel(overlay, new Color(0,0,0,.52f), 0, 0, 0, 0);
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;
            banner = ui.Panel(overlay, SandboxWidgets.Ink, 0, 0, 560, 96);
            ui.Panel(banner.transform, SandboxWidgets.Gold, 0, 48, 560, 2);
            ui.Panel(banner.transform, SandboxWidgets.Gold, 0, -48, 560, 2);
            portrait = ui.Panel(banner.transform, Color.white, -168, 14, 220, 220);
            titleArt = ui.Panel(banner.transform, Color.white, 90, 0, 292, 92);
            portrait.preserveAspect = titleArt.preserveAspect = true;
            headline = ui.Label(banner.transform, "", 0, 0, 340, 86, 28);
            headline.color = SandboxWidgets.Gold;
            cutin.gameObject.SetActive(false);
        }

        internal static Transform Node(Transform parent, string name, Vector2 position)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            node.localPosition = position;
            return node;
        }

        internal SpriteRenderer Draw(Transform parent, string name, Sprite sprite, int order, Vector2 position, Vector2 scale, Color color)
        {
            var node = Node(parent, name, position);
            node.localScale = new Vector3(scale.x, scale.y, 1);
            var renderer = node.gameObject.AddComponent<SpriteRenderer>();
            renderer.sharedMaterial = assets.SpriteMaterial;
            renderer.sortingOrder = order;
            renderer.sprite = sprite;
            renderer.color = color;
            return renderer;
        }

        internal TextMesh Label(Transform parent, string text, int order, Vector2 position, int size, Color color)
        {
            var mesh = Node(parent, "Text", position).gameObject.AddComponent<TextMesh>();
            mesh.font = font;
            mesh.fontSize = size * 3;
            mesh.characterSize = .1f / 3;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = color;
            mesh.text = text;
            var renderer = mesh.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = font.material;
            renderer.sortingOrder = order;
            return mesh;
        }

        internal void Layout()
        {
            int width = Screen.width, height = Screen.height;
            if (width <= 0 || height <= 0 || width == screenWidth && height == screenHeight) return;
            screenWidth = width;
            screenHeight = height;
            float aspect = (float)width / height;
            camera.orthographicSize = aspect >= 16f / 9 ? 2.7f : 4.8f / aspect;
            if (!background.sprite) return;
            Vector2 size = background.sprite.bounds.size;
            float scale = 2 * camera.orthographicSize * Mathf.Max(aspect / size.x, 1 / size.y);
            background.transform.localScale = new Vector3(scale, scale, 1);
        }

        internal void Clear()
        {
            if (board)
            {
                board.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(board.gameObject);
                board = null;
            }
            cutin.gameObject.SetActive(false);
            portrait.sprite = titleArt.sprite = null;
            bannerTime = shakeTime = 0;
            field.localPosition = Vector3.zero;
            actors.Clear();
            animations.Clear();
            cells.Clear();
            change = null;
        }

        internal void Show(Opening opening, RuleSet rules, UnitCatalog catalog, Action<Side,int> change)
        {
            Clear();
            this.change = change;
            if (background.sprite != assets.Background)
            {
                background.sprite = assets.Background;
                screenWidth = 0;
            }
            Layout();
            board = Node(field, "Grid", Vector2.zero);
            bool editing = change != null;
            long Speed(char team) => opening.Units.Where(unit => unit.Id[0] == team).Sum(unit => (long)unit.Panel[(int)Stat.Speed]);
            Label(board, $"A  {Speed('A')}    ·    {opening.FirstSide} 先手    ·    B  {Speed('B')}", 300, new Vector2(0, 2.18f), 11, Color.white);
            foreach (Side side in new[] { Side.A, Side.B })
            {
                var formation = rules.Formations[side == Side.A ? opening.FormationA : opening.FormationB].Cells.ToList();
                for (int cell = 1; cell <= 9; cell++)
                {
                    var (row, depth) = Aoqi.Core.Grid.Position(cell);
                    int slot = formation.IndexOf(cell) + 1;
                    float center = (side == Side.A ? -1 : 1) * (1.18f + depth * 1.30f + (row - 1) * .08f);
                    var feet = new Vector2(center, .65f - row * 1.15f);
                    Color tint = TeamColor(side);
                    tint.a = editing ? slot == 0 ? .25f : .95f : slot == 0 ? .06f : .28f;
                    Draw(board, "Cell", assets.Ring, 10, feet, new Vector2(.78f,.58f), tint);
                    if (editing) cells.Add((feet, side, slot));
                    if (slot == 0) continue;
                    string id = side.ToString() + slot;
                    var unit = opening.Units.FirstOrDefault(item => item.Id == id);
                    if (unit.Id != null)
                        actors[id] = new UnitActorView(board, this, assets, unit, side, catalog[unit.TemplateId], feet, row);
                    if (!editing) continue;
                    Vector2 tag = feet - Vector2.up * .34f;
                    Draw(board, "Tag", assets.Pixel, 300, tag, new Vector2(.88f,.17f), SandboxWidgets.Ink);
                    Label(board, $"格{cell} / 序{slot}" + (unit.Id == null ? "  +" : ""), 301, tag, 11, tint);
                }
            }
        }

        internal bool TryClickCell(Vector2 screenPos)
        {
            var eventSystem = UnityEngine.EventSystems.EventSystem.current;
            if (change == null || (eventSystem && eventSystem.IsPointerOverGameObject())) return false;
            Vector2 point = field.InverseTransformPoint(camera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, 10)));
            float nearest = .62f * .62f;
            int slot = 0;
            Side side = Side.A;
            foreach (var cell in cells)
            {
                float distance = (point - cell.feet).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                side = cell.side;
                slot = cell.slot;
            }
            if (slot == 0) return false;
            change(side, slot);
            return true;
        }

        internal void Announce(string text, UnitActorView caster = null)
        {
            cutin.gameObject.SetActive(true);
            shade.enabled = portrait.enabled = caster != null;
            portrait.sprite = caster?.Portrait;
            titleArt.sprite = caster?.SuperName;
            titleArt.enabled = titleArt.sprite != null;
            headline.rectTransform.anchoredPosition = new Vector2(caster != null ? 90 : 0, 0);
            headline.text = titleArt.enabled ? "" : text;
            bannerTime = caster != null ? .48f : float.PositiveInfinity;
            banner.rectTransform.anchoredPosition = new Vector2(caster != null ? -300 : 0, 0);
        }

        void Animate(Transform node, float duration, Action<float> draw)
        {
            float age = 0;
            draw(0);
            animations.Add(delta =>
            {
                age += delta;
                if (age < duration)
                {
                    draw(age / duration);
                    return true;
                }
                node.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(node.gameObject);
                return false;
            });
        }

        internal void Effect(ActionClip clip, Vector2 center, float size, float facing)
        {
            if (clip == null) return;
            float scale = size / (clip.SourceMaxSide / 100f);
            var effect = Draw(board, "Skill", null, 340, center, new Vector2(facing * scale, scale), Color.white);
            int last = -1;
            Animate(effect.transform, clip.Duration, progress =>
            {
                int index = clip.FrameIndex(progress * clip.Duration);
                if (index != last) effect.sprite = clip.FrameAt(last = index);
            });
        }

        internal void Bolt(Vector2 from, Vector2 to, float duration, bool healing)
        {
            Vector2 path = to - from;
            if (path.sqrMagnitude < .0001f || duration <= 0) return;
            var bolt = Node(board, "Bolt", from);
            bolt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(path.y, path.x) * Mathf.Rad2Deg);
            Color tint = healing ? new Color(.2f,1,.57f,.38f) : new Color(.2f,.8f,1,.42f);
            Draw(bolt, "Trail", assets.Pixel, 320, Vector2.left * .36f, new Vector2(.92f,.1f), tint);
            Draw(bolt, "Core", assets.Pixel, 321, Vector2.left * .26f, new Vector2(.64f,.03f), Color.white);
            Draw(bolt, "Head", assets.Ring, 322, Vector2.zero, new Vector2(.18f,.31f), Color.white);
            Animate(bolt, duration, progress => bolt.localPosition = from + path * progress);
        }

        internal void Word(UnitActorView target, string kind, string fallback, int lane = 0)
        {
            var sprite = assets.Word(kind);
            if (kind == "block") Effect(assets.Effect("block_shield"), target.Center + Vector2.right * (target.Facing * .35f), 1.7f, target.Facing);
            if (!sprite)
            {
                Float(target, fallback, SandboxWidgets.Gold, 1 + lane);
                return;
            }
            float scale = Mathf.Min(.94f / sprite.bounds.size.x, .38f / sprite.bounds.size.y);
            var word = Draw(board, kind, sprite, 380, Vector2.zero, Vector2.one, Color.white);
            Pop(word.transform, target, 1 + lane, scale, alpha => word.color = new Color(1,1,1,alpha));
        }

        internal void Float(UnitActorView target, string value, Color color, int lane = 0)
        {
            var node = Node(board, "Feedback", Vector2.zero);
            int size = lane == 0 ? 27 : 17;
            var shadow = Label(node, value, 389, new Vector2(.016f,-.016f), size, Color.black);
            var label = Label(node, value, 390, Vector2.zero, size, color);
            label.fontStyle = shadow.fontStyle = FontStyle.Bold;
            Pop(node, target, lane, 1, alpha =>
            {
                color.a = alpha;
                label.color = color;
                shadow.color = new Color(.08f,.025f,.05f,.95f * alpha);
            });
        }

        void Pop(Transform node, UnitActorView target, int lane, float size, Action<float> fade)
        {
            Vector2 origin = target.Center;
            origin.y = Mathf.Min(origin.y + .37f, 1.24f) + lane * .3f;
            Animate(node, .78f, progress =>
            {
                float scale = progress < .13f ? Mathf.Lerp(.54f, 1.32f, progress / .13f) : Mathf.Lerp(1.32f, 1, (progress - .13f) * 6);
                node.localScale = Vector3.one * (scale * size);
                node.localPosition = origin + Vector2.up * (.32f * progress + .12f * Mathf.Sin(Mathf.Min(1, progress * 2.7f) * Mathf.PI));
                fade(Mathf.Clamp01((1 - progress) * 4));
            });
        }

        internal void Shake(float amplitude)
        {
            strength = amplitude;
            shakeTime = .22f;
            field.localPosition = Vector3.right * amplitude;
        }

        internal void Tick(float delta)
        {
            foreach (var actor in actors.Values) actor.Tick(delta);
            for (int index = animations.Count - 1; index >= 0; index--)
                if (!animations[index](delta)) animations.RemoveAt(index);
            if (shakeTime > 0)
            {
                shakeTime = Mathf.Max(0, shakeTime - delta);
                float phase = (.22f - shakeTime) * 105;
                field.localPosition = new Vector2(Mathf.Cos(phase), .52f * Mathf.Sin(phase * 1.4f)) * (strength * shakeTime / .22f);
            }
            if (!cutin.isActiveAndEnabled || !shade.enabled) return;
            bannerTime -= delta;
            banner.rectTransform.anchoredPosition = Vector2.right * (300 * (1 - Mathf.Clamp01(bannerTime / .09f)) - 300 * Mathf.Pow(Mathf.Clamp01((bannerTime - .35f) / .13f), 3));
            if (bannerTime <= 0) cutin.gameObject.SetActive(false);
        }
    }
}
