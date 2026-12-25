using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class BattleStageView
    {
        internal const float SuperDuration = 1.18f;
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
        float lastCamAspect;
        float bannerTime, bannerFacing, shakeTime, strength;
        internal UnitActorView this[string id] => actors[id];
        internal bool IsCutinActive => cutin && cutin.isActiveAndEnabled;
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
            shade = ui.Panel(overlay, new Color(0,0,0,.64f), 0, 0, 0, 0);
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;
            banner = ui.Panel(overlay, new Color(1, 1, 1, .86f), 0, 12, 960, 174);
            portrait = ui.Panel(banner.transform, Color.white, -195, 8, 214, 214);
            titleArt = ui.Panel(banner.transform, Color.white, 125, 0, 380, 114);
            portrait.preserveAspect = titleArt.preserveAspect = true;
            headline = ui.Label(banner.transform, "", 0, 0, 380, 96, 30, true);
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
            if (width <= 0 || height <= 0 || (width == screenWidth && height == screenHeight
                && Mathf.Abs(camera.aspect - lastCamAspect) <= 0.001f)) return;
            screenWidth = width;
            screenHeight = height;
            lastCamAspect = camera.aspect;
            float aspect = camera.aspect > 0.1f ? camera.aspect : (float)width / height;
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

        // SingalLocator_default, indexed by side, row and depth.
        static readonly Vector2[,,] FlashFeet =
        {
            {
                { new(302.4f, 299.5f), new(202.4f, 299.5f), new(102.4f, 299.5f) },
                { new(341.2f, 377f), new(239.7f, 377f), new(135f, 377f) },
                { new(372.1f, 460.7f), new(270.5f, 460.7f), new(165.7f, 460.7f) }
            },
            {
                { new(592f, 300.2f), new(696f, 299.4f), new(797.6f, 299.4f) },
                { new(625.3f, 376.9f), new(730f, 376.9f), new(831.5f, 376.9f) },
                { new(656.7f, 460.4f), new(759.8f, 460.4f), new(862.2f, 460.4f) }
            }
        };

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
            foreach (Side side in new[] { Side.A, Side.B })
            {
                var formation = rules.Formations[side == Side.A ? opening.FormationA : opening.FormationB].Cells.ToList();
                for (int cell = 1; cell <= 9; cell++)
                {
                    var (row, depth) = Aoqi.Core.Grid.Position(cell);
                    int slot = formation.IndexOf(cell) + 1;
                    var flash = FlashFeet[side == Side.A ? 0 : 1, row, depth];
                    var feet = new Vector2((flash.x - 480f) * .01f, (280f - flash.y) / 560f * 5.4f);
                    Color tint = TeamColor(side);
                    if (editing)
                    {
                        tint.a = slot == 0 ? .14f : .42f;
                        var cellRing = assets.Hud("target_ring");
                        Draw(board, "Cell", cellRing ?? assets.Ring, 10, feet, new Vector2(.56f, .34f), tint);
                        cells.Add((feet, side, slot));
                    }
                    if (slot == 0) continue;
                    string id = side.ToString() + slot;
                    var unit = opening.Units.FirstOrDefault(item => item.Id == id);
                    if (unit.Id != null)
                        actors[id] = new UnitActorView(board, this, assets, unit, side, catalog[unit.TemplateId], feet, row);
                    if (!editing) continue;
                    Vector2 tag = feet - Vector2.up * .30f;
                    if (row == 2 && depth == 0) tag.x += Mathf.Sign(feet.x) * .13f;
                    Draw(board, "Tag", assets.Pixel, 300, tag, new Vector2(.88f,.17f), SandboxWidgets.Ink);
                    Label(board, $"格{cell} / 序{slot}" + (unit.Id == null ? "  +" : ""), 301, tag + Vector2.up * .02f, 11, tint);
                }
            }
        }

        internal UnitActorView HitTestUnit(Vector2 screenPos)
        {
            var system = UnityEngine.EventSystems.EventSystem.current;
            if (system && system.IsPointerOverGameObject()) return null;
            Vector2 point = field.InverseTransformPoint(camera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, 10)));
            float nearest = .68f * .68f;
            UnitActorView result = null;
            foreach (var unit in actors.Values)
            {
                if (!unit.Alive) continue;
                float distance = (point - unit.Center).sqrMagnitude;
                if (distance > nearest) continue;
                nearest = distance;
                result = unit;
            }
            return result;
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

        internal void Settle()
        {
            cutin.gameObject.SetActive(false);
            bannerTime = shakeTime = 0;
            field.localPosition = Vector3.zero;
            foreach (var actor in actors.Values) actor.Settle();
            foreach (var animation in animations) animation(float.PositiveInfinity);
            animations.Clear();
        }

        internal void Announce(string text, UnitActorView caster)
        {
            cutin.gameObject.SetActive(true);
            shade.color = new Color(0, 0, 0, .64f);
            banner.sprite = assets.Hud(caster.Team == Side.A ? "win_ribbon" : "lose_ribbon");
            banner.color = banner.sprite ? new Color(1, 1, 1, .86f) : new Color(.03f, .08f, .20f, .72f);
            bannerFacing = caster.Facing;
            portrait.sprite = caster.Portrait;
            portrait.rectTransform.anchoredPosition = new Vector2(-195 * bannerFacing, 8);
            portrait.rectTransform.localScale = new Vector3(bannerFacing, 1, 1);
            titleArt.sprite = caster.SuperName;
            titleArt.enabled = titleArt.sprite != null;
            titleArt.rectTransform.anchoredPosition = new Vector2(125 * bannerFacing, 0);
            titleArt.rectTransform.localScale = Vector3.one;
            headline.rectTransform.anchoredPosition = new Vector2(125 * bannerFacing, 0);
            headline.text = titleArt.enabled ? "" : text;
            bannerTime = SuperDuration;
            banner.rectTransform.anchoredPosition = new Vector2(-460 * bannerFacing, 12);
        }

        void Animate(Transform node, float duration, Action<float> draw, UnitActorView overlay = null)
        {
            overlay?.PushOverlayHide();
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
                overlay?.PopOverlayHide();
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
            Vector2? anchor = kind switch
            {
                "strong" or "weak" => target.Home + Vector2.up * .22f,
                "crit" => target.Center + new Vector2(target.Facing * .26f, .34f),
                "dodge" or "block" => target.Center + Vector2.right * (target.Facing * .34f),
                "counter" => target.Center - Vector2.right * (target.Facing * .30f),
                _ => null
            };
            var sprite = assets.Word(kind);
            if (kind == "block") Effect(assets.Effect("block_shield"), target.Center + Vector2.right * (target.Facing * .35f), 1.7f, target.Facing);
            if (!sprite)
            {
                Float(target, fallback, SandboxWidgets.Gold, 1 + lane, anchor);
                return;
            }
            float scale = Mathf.Min(1.58f / sprite.bounds.size.x, .72f / sprite.bounds.size.y);
            var word = Draw(board, kind, sprite, 385, Vector2.zero, Vector2.one, Color.white);
            Pop(word.transform, target, 1 + lane, scale, alpha => word.color = new Color(1,1,1,alpha), anchor);
        }

        internal void Number(UnitActorView target, string palette, string text, Color fallbackColor, float scale = .62f, int lane = 0, bool shieldHead = false)
        {
            var glyphs = new List<Sprite>();
            if (shieldHead)
            {
                var head = assets.Hud($"num_{palette}_head");
                if (head) glyphs.Add(head);
            }
            foreach (char ch in text)
            {
                string key = ch == '-' ? "minus" : ch == '+' ? "plus" : ch >= '0' && ch <= '9' ? ch.ToString() : null;
                var spr = key != null ? assets.Hud($"num_{palette}_{key}") : null;
                if (!spr) { Float(target, (shieldHead ? "护盾 " : "") + text, fallbackColor, lane); return; }
                glyphs.Add(spr);
            }
            var node = Node(board, "Digits", Vector2.zero);
            var renderers = new List<SpriteRenderer>(glyphs.Count);
            float totalWidth = 0;
            const float overlap = .06f;
            for (int i = 0; i < glyphs.Count; i++)
                totalWidth += glyphs[i].bounds.size.x - (i > 0 ? overlap : 0);
            float cursorX = -totalWidth * .5f;
            for (int i = 0; i < glyphs.Count; i++)
            {
                float w = glyphs[i].bounds.size.x;
                var sr = Draw(node, "G", glyphs[i], 390 + i, new Vector2(cursorX + w * .5f, 0), Vector2.one, Color.white);
                renderers.Add(sr);
                cursorX += w - overlap;
            }
            Pop(node, target, lane, scale, alpha =>
            {
                var c = new Color(1, 1, 1, alpha);
                foreach (var sr in renderers) sr.color = c;
            });
        }

        internal void Buff(UnitActorView target, Stat stat, bool up, int slotIndex = 0)
        {
            if (stat < Stat.PAtk || stat > Stat.Taunt || stat == Stat.Speed) return; // No speed artwork in the Flash atlas.
            string dir = up ? "up" : "dn";
            var spr = assets.Hud($"buff_pop_{(int)stat}_{dir}");
            if (!spr) return;
            var node = Draw(board, "BuffPop", spr, 388 + slotIndex, Vector2.zero, Vector2.one, Color.white);
            Vector2 origin = target.Center + new Vector2((slotIndex == 0 ? 0 : (slotIndex % 2 == 1 ? .46f : -.46f)), .18f + (slotIndex / 2) * .30f);
            float travelY = up ? .38f : -.28f;
            Animate(node.transform, 1.35f, progress =>
            {
                float scale = progress < .12f ? Mathf.Lerp(.55f, 1.15f, progress / .12f)
                    : progress < .22f ? Mathf.Lerp(1.15f, 1.0f, (progress - .12f) / .10f) : 1.0f;
                node.transform.localScale = Vector3.one * (.68f * scale);
                node.transform.localPosition = origin + Vector2.up * (travelY * Mathf.SmoothStep(0, 1, progress));
                float alpha = progress < .70f ? 1f : Mathf.Clamp01((1f - progress) / .30f);
                node.color = new Color(1, 1, 1, alpha);
            }, target);
        }

        internal void Float(UnitActorView target, string value, Color color, int lane = 0) =>
            Float(target, value, color, lane, null);

        void Float(UnitActorView target, string value, Color color, int lane, Vector2? anchor)
        {
            var node = Node(board, "Feedback", Vector2.zero);
            int size = lane == 0 ? 34 : 25;
            var shadow = Label(node, value, 389, new Vector2(.022f,-.022f), size, Color.black);
            var label = Label(node, value, 390, Vector2.zero, size, color);
            label.fontStyle = shadow.fontStyle = FontStyle.Bold;
            Pop(node, target, lane, 1, alpha =>
            {
                color.a = alpha;
                label.color = color;
                shadow.color = new Color(.08f,.025f,.05f,.95f * alpha);
            }, anchor);
        }

        void Pop(Transform node, UnitActorView target, int lane, float size, Action<float> fade, Vector2? anchor = null)
        {
            Vector2 origin = target.Center;
            // Reserve room for all three word lanes and the upward drift on the back row.
            if (anchor.HasValue) origin = anchor.Value;
            else origin.y = Mathf.Min(origin.y + .42f, .93f) + lane * .36f;
            Animate(node, 1.38f, progress =>
            {
                float scale = progress < .11f ? Mathf.Lerp(.48f, 1.28f, progress / .11f)
                    : progress < .20f ? Mathf.Lerp(1.28f, 1.0f, (progress - .11f) / .09f) : 1.0f;
                node.localScale = Vector3.one * (scale * size);
                float lift = .24f * Mathf.SmoothStep(0, 1, Mathf.Min(1, progress * 1.4f)) + .10f * Mathf.Sin(Mathf.Min(1, progress * 2.2f) * Mathf.PI);
                node.localPosition = origin + Vector2.up * lift;
                float alpha = progress < .72f ? 1f : Mathf.Clamp01((1f - progress) / .28f);
                fade(alpha);
            }, target);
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
            if (!cutin.isActiveAndEnabled) return;
            bannerTime -= delta;
            if (bannerTime <= 0)
            {
                cutin.gameObject.SetActive(false);
                return;
            }
            float age = SuperDuration - bannerTime;
            float x;
            float alpha = 1f;
            if (age < .20f)
            {
                float t = 1 - Mathf.Pow(1 - age / .20f, 3);
                x = Mathf.Lerp(-460 * bannerFacing, 0, t);
                titleArt.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.38f, 1f, t);
                alpha = t;
            }
            else if (bannerTime > .24f)
            {
                float holdT = (age - .20f) / (SuperDuration - .44f);
                x = 0;
                portrait.rectTransform.anchoredPosition = new Vector2((-195 + holdT * 18) * bannerFacing, 8);
                float zoom = 1f + holdT * .05f;
                portrait.rectTransform.localScale = new Vector3(bannerFacing * zoom, zoom, 1);
                titleArt.rectTransform.localScale = Vector3.one;
            }
            else
            {
                float outT = 1 - bannerTime / .24f;
                x = Mathf.Lerp(0, 460 * bannerFacing, outT * outT);
                alpha = 1 - outT;
            }
            shade.color = new Color(0, 0, 0, .64f * alpha);
            var bc = banner.color;
            banner.color = new Color(bc.r, bc.g, bc.b, (banner.sprite ? .86f : .72f) * alpha);
            banner.rectTransform.anchoredPosition = new Vector2(x, 12);
        }
    }
}
