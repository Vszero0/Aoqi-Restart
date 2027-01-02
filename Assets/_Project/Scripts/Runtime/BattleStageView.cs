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
        // ShockScreenHelper uses two 40 ms steps, then releases its lock on the third.
        const float ShakeTick = .04f;
        Vector2 shakeOffset;
        readonly SpriteRenderer edgeX, edgeY, corner;
        int screenWidth, screenHeight;
        float lastCamAspect;
        float shakeTime;

        internal string TrialFocus { get; set; }
        internal int[] TeamBVisualUnitIds { get; set; }
        internal Transform Board => board;
        internal float ViewHalfWidth => camera.orthographicSize * camera.aspect;
        internal UnitActorView this[string id] => actors[id];
        internal bool IsCutinActive => activeMovie && activeMovie.gameObject.activeInHierarchy;
        internal bool HideOverlays => IsCutinActive || blackScreen.enabled;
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
            background = Draw(field, "Background", null, BattleStageLayers.Background, Vector2.zero, Vector2.one, Color.white);
            edgeX = BackgroundEdge(true, false);
            edgeY = BackgroundEdge(false, true);
            corner = BackgroundEdge(true, true);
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
                bool solo = !editing && opening.Units.Count(u => u.Id[0] == (side == Side.A ? 'A' : 'B')) == 1;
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
                    var unit = opening.Units.FirstOrDefault(item => item.Cell == cell && item.Id[0] == (side == Side.A ? 'A' : 'B'));
                    if (unit.Id != null)
                    {
                        // A solo boss uses the whole side visually. Keep its real cell for targeting and turn order.
                        bool largeBoss = solo && unit.IsBossEncounter;
                        if (largeBoss) feet = new Vector2(side == Side.A ? -2.38f : 2.38f, -1.56f);
                        int visualId = side == Side.B && TeamBVisualUnitIds != null && slot - 1 < TeamBVisualUnitIds.Length && TeamBVisualUnitIds[slot - 1] > 0
                            ? TeamBVisualUnitIds[slot - 1] : 0;
                        actors[unit.Id] = new UnitActorView(board, this, assets, unit, side, catalog[unit.TemplateId],
                            feet, row, rules.Version == "CultivationV1", largeBoss, visualId);
                    }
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
            if (HideOverlays) return null;
            var system = UnityEngine.EventSystems.EventSystem.current;
            if (system && system.IsPointerOverGameObject()) return null;
            Vector2 point = field.InverseTransformPoint(camera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, 10)));
            float nearest = .68f * .68f;
            UnitActorView result = null;
            foreach (var unit in actors.Values)
            {
                if (!unit.CanInspect) continue;
                var offset = point - unit.Center;
                if (unit.LargeBoss)
                    offset /= unit.BodyHeightUnits / 1.55f;
                float distance = offset.sqrMagnitude;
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
            OffsetField(Vector2.zero);
        }

        internal void Settle()
        {
            ResetEffects();
            RestoreSuperHidden();
            foreach (var actor in actors.Values) actor.Settle();
        }

        internal void SetSuperBlackScreen(bool active)
        {
            if (blackScreen.enabled == active) return;
            blackScreen.enabled = active;
            Feedback.SetCutinMuted(HideOverlays);
            foreach (var unit in actors.Values) unit.RefreshOverlays();
        }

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
            if (clip == null || clip.LastFrameTime <= 0) return 0;
            float scale = (blackScreen ? 280f : 230f) / clip.SourceMaxSide;
            var burst = Draw(board, "Charge", null, BattleStageLayers.SuperChargeVfx,
                caster.Center, Vector2.one * scale, Color.white);
            Animate(burst.transform, clip.LastFrameTime, p => burst.sprite = clip.Frame(p * clip.LastFrameTime));
            return clip.LastFrameTime;
        }

        // Action_FullScreen_* are children of the action clock, not blocking cut-ins.
        // WarmUpCommand stops the background on jump. The foreground keeps playing.
        internal void PlayActionLayers(SkillTimeline timeline, ActionClip action, float jump, float pause)
        {
            if (timeline == null) return;
            void Layer(string key, bool front)
            {
                if (key == null) return;
                var clip = assets.BattleMovie(key);
                if (clip == null) return;
                float scale = Mathf.Min(960f / clip.SourceWidth, 540f / clip.SourceHeight);
                var art = Draw(board, front ? "ActionFront" : "ActionBack", null,
                    front ? BattleStageLayers.FullscreenMovie : BattleStageLayers.StageDim + 1,
                    Vector2.zero, Vector2.one * scale, Color.white);
                float duration = action.LastFrameTime + pause;
                Animate(art.transform, duration, p =>
                {
                    float time = p * duration;
                    if (!front && pause > 0) time -= Mathf.Clamp(time - jump, 0, pause);
                    art.sprite = clip.Frame(time);
                });
            }
            Layer(timeline.Back, false);
            Layer(timeline.Front, true);
        }

        internal float PlaySuperMovie(string movieName, Side team)
        {
            var clip = assets.BattleMovie(movieName);
            if (clip == null || clip.LastFrameTime <= 0) return 0;
            float direction = team == Side.B ? -1f : 1f;
            var movie = Draw(board, "SuperMovie", null, BattleStageLayers.FullscreenMovie, Vector2.zero, Vector2.one, Color.white);
            SetMovie(movie);
            bool fullWidth = clip.Frames[0].rect.width >= clip.SourceWidth;
            float stageWidth = clip.SourceWidth / clip.Frames[0].pixelsPerUnit;
            float stageHeight = clip.SourceHeight / clip.Frames[0].pixelsPerUnit;
            float scale = Mathf.Min(9.6f / stageWidth, 5.4f / stageHeight);
            float duration = clip.LastFrameTime;
            Animate(movie.transform, duration, p =>
            {
                movie.sprite = clip.Frame(p * duration);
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

        internal void Effect(ActionClip clip, Vector2 center, float size, float facing, int order = BattleStageLayers.SkillVfx)
        {
            if (clip == null) return;
            float scale = size / (clip.SourceMaxSide / 100f);
            PlayEffect(board, clip, center, new Vector2(facing * scale, scale), order);
        }

        internal void SkillEffect(ActionClip clip, UnitActorView target, SkillGeometry geometry, bool super, bool atRegistration)
        {
            // BattleAvatar.showSkillEffect: the target owns the skill layer, including
            // for allied spells. Its X direction is opposite to the target's body.
            float direction = -target.Facing;
            var pose = target.Pose(super);
            var origin = atRegistration ? pose.Origin : pose.Center;
            var pivot = geometry.EffectPivot;
            var point = origin + new Vector2(direction * pivot.x, pivot.y);
            PlayEffect(target.FeedbackRoot, clip, point, SkillGeometry.Scale(clip, geometry.EffectSize, direction),
                BattleStageLayers.SkillVfx);
        }

        void PlayEffect(Transform parent, ActionClip clip, Vector2 center, Vector2 scale, int order)
        {
            var effect = Draw(parent, "Skill", null, order, center, scale, Color.white);
            int last = -1;
            Animate(effect.transform, clip.Duration, progress =>
            {
                int index = Mathf.Clamp(Mathf.FloorToInt(progress * clip.Frames.Length),
                    0, clip.Frames.Length - 1);
                if (index != last) effect.sprite = clip.FrameAt(last = index);
            });
        }

        // Mirror only the exposed edges during a shake. The resting background keeps
        // its exact framing, and all three renderers share the existing background sprite.
        SpriteRenderer BackgroundEdge(bool x, bool y)
        {
            var edge = Draw(background.transform, "BackgroundEdge", null, BattleStageLayers.Background,
                Vector2.zero, Vector2.one, Color.white);
            edge.flipX = x;
            edge.flipY = y;
            edge.enabled = false;
            return edge;
        }

        void OffsetField(Vector2 offset)
        {
            field.localPosition = offset;
            edgeX.enabled = offset.x != 0 && background.sprite;
            edgeY.enabled = offset.y != 0 && background.sprite;
            corner.enabled = edgeX.enabled && edgeY.enabled;
            if (!edgeX.enabled && !edgeY.enabled) return;
            var size = background.sprite.bounds.size;
            edgeX.sprite = edgeY.sprite = corner.sprite = background.sprite;
            edgeX.transform.localPosition = Vector3.left * (Mathf.Sign(offset.x) * size.x);
            edgeY.transform.localPosition = Vector3.down * (Mathf.Sign(offset.y) * size.y);
            corner.transform.localPosition = edgeX.transform.localPosition + edgeY.transform.localPosition;
        }

        internal void Shake(bool critical)
        {
            if (shakeTime > 0) return;
            // The scene moves opposite Flash's scrollRect. Unity's Y axis points up.
            float degrees = critical ? (int)UnityEngine.Random.Range(-90f, 90f) : 0;
            float radians = degrees * Mathf.Deg2Rad;
            shakeOffset = new Vector2(-Mathf.Sin(radians), -Mathf.Cos(radians)) * .15f;
            shakeTime = 3 * ShakeTick;
        }

        internal void Tick(float delta)
        {
            foreach (var actor in actors.Values) actor.Tick(delta);
            if (shakeTime > 0)
            {
                // Sample the phase directly, even when an accelerated tick crosses two boundaries.
                shakeTime -= delta;
                const float epsilon = .00001f;
                if (shakeTime <= epsilon) shakeTime = 0;
                bool displaced = shakeTime <= 2 * ShakeTick + epsilon && shakeTime > ShakeTick + epsilon;
                Vector2 offset = displaced ? shakeOffset : Vector2.zero;
                if ((Vector2)field.localPosition != offset) OffsetField(offset);
            }
            for (int index = animations.Count - 1; index >= 0; index--)
                if (!animations[index](delta)) animations.RemoveAt(index);
            Feedback.Tick(delta);
        }

        // Feedback channel delegates
        internal void ShowSkillName(UnitActorView caster, string fallbackText) => Feedback.ShowSkillName(caster, fallbackText);
        internal void Word(UnitActorView target, string kind) => Feedback.Word(target, kind);
        internal void Number(UnitActorView target, string palette, string text, Color fallbackColor, bool shieldHead = false, int harmSource = -1) =>
            Feedback.Number(target, palette, text, fallbackColor, shieldHead, harmSource);
    }
}
