using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using UnityEngine;

namespace Aoqi.Runtime
{
    // === SECTION MAP ===
    // Layout / Show / hit testing | ResetEffects / supers | VFX / Animate / Tick | Feedback delegation
    internal sealed class BattleStageView
    {
        readonly ExternalAssetProvider assets;
        readonly Font font;
        readonly Camera camera;
        readonly Transform field;
        readonly SpriteRenderer background;
        readonly SpriteRenderer blackScreen;
        readonly Dictionary<string, UnitActorView> actors = new();
        readonly List<Func<float, bool>> animations = new();
        readonly List<(Vector2 feet, Side side, int slot)> cells = new();
        internal readonly BattleFeedbackPresenter Feedback;
        Action<Side, int> change;
        Transform board;
        SpriteRenderer activeMovie;
        Vector2 shakeDirection;
        int screenWidth, screenHeight;
        float lastCamAspect;
        float shakeTime, strength;

        internal Transform Board => board;
        internal float ViewHalfWidth => camera.orthographicSize * camera.aspect;
        internal UnitActorView this[string id] => actors[id];
        internal bool IsCutinActive => activeMovie && activeMovie.gameObject.activeInHierarchy;
        internal static Color TeamColor(Side side) => side == Side.A ? new Color(.31f, .89f, 1) : new Color(1, .56f, .41f);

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
            background = Draw(root.parent, "Background", null, BattleStageLayers.Background, Vector2.zero, Vector2.one, Color.white);
            blackScreen = Draw(field, "BlackScreen", assets.Pixel, BattleStageLayers.StageDim,
                Vector2.zero, new Vector2(16, 10), new Color(0, 0, 0, .8f));
            blackScreen.enabled = false;
            Feedback = new BattleFeedbackPresenter(this, root, ui, assets);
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
            ResetEffects();
            actors.Clear();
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

        internal void Show(Opening opening, RuleSet rules, UnitCatalog catalog, Action<Side, int> change)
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
            Feedback.BindBoard(board);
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
                        Draw(board, "Cell", cellRing ?? assets.Ring, BattleStageLayers.GridCell, feet, new Vector2(.56f, .34f), tint);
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
                    Draw(board, "Tag", assets.Pixel, BattleStageLayers.FormationTag, tag, new Vector2(.88f, .17f), SandboxWidgets.Ink);
                    Label(board, $"格{cell} / 序{slot}" + (unit.Id == null ? "  +" : ""),
                        BattleStageLayers.FormationTagText, tag + Vector2.up * .02f, 11, tint);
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

        void ResetEffects()
        {
            foreach (var animation in animations) animation(float.PositiveInfinity);
            animations.Clear();
            Feedback.Reset();
            activeMovie = null;
            blackScreen.enabled = false;
            shakeTime = 0;
            field.localPosition = Vector3.zero;
        }

        internal void Settle()
        {
            ResetEffects();
            RestoreSuperHidden();
            foreach (var actor in actors.Values) actor.Settle();
        }

        internal void SetSuperBlackScreen(bool active) => blackScreen.enabled = active;

        internal void HideOthersForSuper(UnitActorView caster, IReadOnlyList<UnitActorView> targets)
        {
            foreach (var unit in actors.Values)
                if (unit != caster && !targets.Contains(unit)) unit.SetSuperHidden(true);
        }

        internal void RestoreSuperHidden()
        {
            foreach (var unit in actors.Values) unit.SetSuperHidden(false);
        }

        internal float PlaySuperCharge(UnitActorView caster, bool blackScreen)
        {
            var clip = assets.Effect(blackScreen ? "unique_charge_black" : "unique_charge_normal");
            Effect(clip, caster.Center, blackScreen ? 2.8f : 2.3f, 1, BattleStageLayers.SuperChargeVfx);
            return clip?.Duration ?? .35f;
        }

        internal float PlaySuperMovie(string movieName, Side team, float window = 0)
        {
            var clip = assets.BattleMovie(movieName);
            if (clip == null) return 0;
            bool hasLettering = movieName is "vision1308_cut" or "vision1448_cut";
            float direction = team == Side.B && !hasLettering ? -1f : 1f;
            var movie = Draw(board, "SuperMovie", null, BattleStageLayers.FullscreenMovie, Vector2.zero, Vector2.one, Color.white);
            SetMovie(movie);
            // Fixed bounds of the settled art on a 320 x 180 reference canvas (top-left origin).
            // Include the authored letterbox, exclude transparent travel margins. Never re-fit per pose.
            bool centerLayout = clip.MovieLayout == "center";
            Rect content = movieName switch
            {
                "vision1308_cut" => Rect.MinMaxRect(22, 14, 298, 171),
                "vision1339_cut" => Rect.MinMaxRect(83, 44, 245, 154),
                "vision1369_fx" => Rect.MinMaxRect(53, 7, 267, 173),
                "vision1448_cut" => Rect.MinMaxRect(21, 5, 296, 163),
                _ => new Rect(0, 0, 320, 180)
            };
            bool fullWidth = !centerLayout && clip.Frames[0].rect.width >= clip.SourceWidth;
            float stageWidth = clip.SourceWidth / clip.Frames[0].pixelsPerUnit;
            float stageHeight = clip.SourceHeight / clip.Frames[0].pixelsPerUnit;
            float scale = Mathf.Min(9.6f / stageWidth, 5.4f / stageHeight);
            float duration = window > 0 ? window : clip.Duration;
            Animate(movie.transform, duration, p =>
            {
                movie.sprite = clip.Frame(p * clip.Duration);
                if (centerLayout)
                {
                    float cover = Mathf.Max(2f * ViewHalfWidth / content.width,
                        2f * camera.orthographicSize / content.height);
                    var focus = content.center;
                    // Keep the upper lettering in view on ultrawide displays.
                    if (hasLettering)
                        focus.y = Mathf.Min(focus.y, content.yMin + camera.orthographicSize / cover + 3f);
                    // Narrow windows must retain both columns of baked-in text.
                    float horizontal = hasLettering ? 2f * ViewHalfWidth / content.width : cover;
                    movie.transform.localScale = new Vector3(direction * horizontal * 320f / stageWidth,
                        cover * 180f / stageHeight, 1);
                    movie.transform.position = new Vector3(direction * (160f - focus.x) * horizontal, (focus.y - 90f) * cover, 0);
                    return;
                }
                float pixel = 2f * camera.orthographicSize / Mathf.Max(1, camera.pixelHeight);
                float halfWidth = camera.orthographicSize * camera.aspect + pixel;
                float scaleX = fullWidth ? 2f * halfWidth / stageWidth : scale;
                float offset = fullWidth ? 0f : .5f * stageWidth * scale - halfWidth;
                movie.transform.localScale = new Vector3(direction * scaleX, scale, 1);
                movie.transform.position = new Vector3(direction * offset, 0, 0);
            }, onComplete: () => SetMovie(null));
            return duration;
        }

        void SetMovie(SpriteRenderer movie)
        {
            activeMovie = movie;
            Feedback.SetCutinMuted(movie != null);
            foreach (var unit in actors.Values) unit.RefreshOverlays();
        }

        internal void AddAnimation(Func<float, bool> anim) => animations.Add(anim);

        internal void Animate(Transform node, float duration, Action<float> draw, UnitActorView overlay = null, Action onComplete = null)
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
                onComplete?.Invoke();
                UnityEngine.Object.Destroy(node.gameObject);
                return false;
            });
        }

        internal void Effect(ActionClip clip, Vector2 center, float size, float facing, int order = BattleStageLayers.SkillVfx, int firstFrame = 0)
        {
            if (clip == null) return;
            float scale = size / (clip.SourceMaxSide / 100f);
            var effect = Draw(board, "Skill", null, order, center, new Vector2(facing * scale, scale), Color.white);
            int last = -1;
            Animate(effect.transform, clip.Duration, progress =>
            {
                int index = Mathf.Clamp(Mathf.FloorToInt(progress * clip.Frames.Length),
                    Mathf.Min(firstFrame, clip.Frames.Length - 1), clip.Frames.Length - 1);
                if (index != last) effect.sprite = clip.FrameAt(last = index);
            });
        }

        internal void Bolt(Vector2 from, Vector2 to, float duration, bool healing)
        {
            Vector2 path = to - from;
            if (path.sqrMagnitude < .0001f || duration <= 0) return;
            var bolt = Node(board, "Bolt", from);
            bolt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(path.y, path.x) * Mathf.Rad2Deg);
            Color tint = healing ? new Color(.2f, 1, .57f, .38f) : new Color(.2f, .8f, 1, .42f);
            Draw(bolt, "Trail", assets.Pixel, BattleStageLayers.BoltTrail, Vector2.left * .36f, new Vector2(.92f, .1f), tint);
            Draw(bolt, "Core", assets.Pixel, BattleStageLayers.BoltCore, Vector2.left * .26f, new Vector2(.64f, .03f), Color.white);
            Draw(bolt, "Head", assets.Ring, BattleStageLayers.BoltHead, Vector2.zero, new Vector2(.18f, .31f), Color.white);
            Animate(bolt, duration, progress => bolt.localPosition = from + path * progress);
        }

        internal void Shake(float amplitude)
        {
            strength = amplitude;
            shakeTime = .22f;
            float angle = UnityEngine.Random.Range(-90f, 90f) * Mathf.Deg2Rad;
            shakeDirection = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            field.localPosition = shakeDirection * amplitude;
        }

        internal void Tick(float delta)
        {
            foreach (var actor in actors.Values) actor.Tick(delta);
            if (shakeTime > 0)
            {
                shakeTime = Mathf.Max(0, shakeTime - delta);
                float phase = (.22f - shakeTime) * 105;
                field.localPosition = shakeDirection * (Mathf.Cos(phase) * strength * shakeTime / .22f);
            }
            for (int index = animations.Count - 1; index >= 0; index--)
                if (!animations[index](delta)) animations.RemoveAt(index);
            Feedback.Tick(delta);
        }

        // Feedback channel delegates
        internal void ShowSkillName(UnitActorView caster, string fallbackText) => Feedback.ShowSkillName(caster, fallbackText);
        internal void Word(UnitActorView target, string kind, string fallback, int lane = 0) => Feedback.Word(target, kind, fallback, lane);
        internal void Number(UnitActorView target, string palette, string text, Color fallbackColor,
            float scale = .62f, int lane = 0, bool shieldHead = false) =>
            Feedback.Number(target, palette, text, fallbackColor, scale, lane, shieldHead);
        internal void StatusWord(UnitActorView target, Stat stat) => Feedback.StatusWord(target, stat);
        internal bool Buff(UnitActorView target, Stat stat, bool up, int slotIndex = 0) => Feedback.Buff(target, stat, up, slotIndex);
        internal void Float(UnitActorView target, string value, Color color, int lane = 0) => Feedback.Float(target, value, color, lane);
        internal void ShowMultiHit(UnitActorView target, int hitCount, int totalHp, int totalShield) =>
            Feedback.ShowMultiHit(target, hitCount, totalHp, totalShield);
        internal void Schedule(float delay, Action pulse) => Feedback.Schedule(delay, pulse);
        internal void FlashRedScreen() => Feedback.FlashRedScreen();
    }
}
