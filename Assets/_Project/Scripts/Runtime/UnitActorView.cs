using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using UnityEngine;

namespace Aoqi.Runtime
{
    // === SECTION MAP ===
    // Construction / Sort | Refresh / status visuals | Movement / overlays | Apply / Settle | Tick / UpdateMotion
    internal sealed class UnitActorView
    {
        readonly Dictionary<Stat, Status> statuses = new();
        readonly ExternalAssetProvider assets;
        readonly SpriteRenderer art, fullAngerBack, fullAngerGold, ring, hpBg, hpFill, shieldFill, qiBg, qiFill, elemIcon;
        readonly BattleStageView stage;
        readonly bool officialHud;
        readonly Transform root, panel;
        readonly int template, maxHp, baseOrder;
        readonly float bodyHeightUnits, sizeRatio, barOffsetY;
        readonly ActionClip idle, flameClip, goldClip;
        ActionClip motion, lastClip;
        float motionHeight;
        internal Vector2 BodyAnchor => Feet + (Vector2)art.transform.localPosition + Vector2.up * (bodyHeightUnits * .5f);
        SkillTimeline motionTimeline;
        int lastFrameIndex = -1, lastFlameIndex = -1;
        bool charged, dying;
        float elapsed, auraTime, deathFade, slideTime, blinkAlpha = 1f;
        float pauseAt, pauseRemaining;
        int previewLoss, previewAbsorbed;
        internal const float DeathDuration = .80f;
        int overlayHideCount;
        bool spendingQi;
        internal BattleVisualEntry VisualConfig => assets.VisualConfig(template);
        int hp, qi, shield;
        // The Flash control marker is overhead. A simultaneous body effect can stay visible.
        readonly StatusLayer control, body;
        static readonly Stat[] ControlPriority = { Stat.Stun, Stat.Sleep, Stat.Frozen };
        static readonly Stat[] BodyPriority = { Stat.Burn, Stat.Freeze, Stat.Poison, Stat.Immune };

        sealed class StatusLayer
        {
            internal readonly SpriteRenderer Art;
            readonly float size;
            ActionClip clip;
            float elapsed;
            int frame;

            internal StatusLayer(SpriteRenderer art, float size)
            {
                Art = art;
                this.size = size;
                Art.enabled = false;
            }

            internal void Set(ActionClip next)
            {
                if (next == clip) return;
                clip = next;
                elapsed = frame = 0;
                Art.sprite = clip?.FrameAt(0);
                if (clip != null) Art.transform.localScale = Vector3.one * (size / clip.SourceMaxSide);
            }

            internal void Tick(float delta)
            {
                if (clip == null) return;
                elapsed += delta;
                int next = clip.FrameIndex(elapsed);
                if (next != frame) Art.sprite = clip.FrameAt(frame = next);
            }
        }

        internal string Id => Opening.Id;
        internal UnitTemplate Template { get; }
        internal bool IsCultivation { get; }
        internal Skill NormalSkill { get; }
        internal Skill SuperSkill { get; }
        internal InitialUnit Opening { get; }
        internal Snapshot<int> LivePanel { get; private set; }
        internal int Hp => Mathf.Max(0, hp - previewLoss);
        internal int MaxHp => maxHp;
        internal int Shield => Mathf.Max(0, shield - previewAbsorbed);
        internal int Qi => qi;
        internal float BarOffsetY => barOffsetY;
        internal readonly bool LargeBoss;
        // Positions relative to the actor's idle feet. The skill layer faces away from the body.
        internal readonly struct AttackPose
        {
            internal readonly SkillGeometry Geometry;
            internal readonly Vector2 Origin, Center, Cast;
            internal readonly float FrontX, Scale;

            internal AttackPose(SkillGeometry geometry, float facing, float height, Rect idle)
            {
                Geometry = geometry;
                Scale = geometry == null ? 1 : height * 100 / geometry.IdleHeight;
                var axes = new Vector2(facing * Scale, Scale);
                Origin = geometry == null ? Vector2.zero : Vector2.Scale(geometry.Registration, axes);
                Cast = geometry == null ? Vector2.zero : Origin + Vector2.Scale(geometry.CastPivot, axes);
                if (geometry?.Bounds is Rect bounds)
                {
                    // getAvatarPos(BUTTOM_FRONT) selects an edge before reflection. CENTER
                    // mirrors once in getAvatarPos and once more in the target skill layer.
                    FrontX = Origin.x + (facing > 0 ? bounds.xMax : bounds.xMin) * Scale;
                    Center = Origin + Vector2.Scale(bounds.center, new Vector2(-Scale, Scale));
                }
                else
                {
                    FrontX = facing > 0 ? idle.xMax : idle.xMin;
                    var mid = new Vector2(facing * idle.center.x, idle.center.y) - Origin;
                    Center = Origin + new Vector2(-facing * mid.x, mid.y);
                }
            }
        }

        readonly AttackPose normalPose, superPose;
        AttackPose motionPose;
        internal AttackPose Pose(bool super) => super ? superPose : normalPose;
        internal float MeleeReach => LargeBoss ? bodyHeightUnits * .37f : .375f;
        internal float BodyHeightUnits => bodyHeightUnits;
        internal bool Alive => hp > 0;
        internal bool CanInspect => Alive && root.gameObject.activeInHierarchy && root.localScale.x > 0 && blinkAlpha >= .95f;
        internal bool SuppressControlVfx { get; set; }
        internal int StatusVersion { get; private set; }
        internal IReadOnlyDictionary<Stat, Status> ActiveStatuses => statuses;
        internal readonly string Name;
        internal readonly Side Team;
        internal readonly bool Melee;
        internal readonly bool IsMagicNormal;
        internal readonly Vector2 Home;
        internal float Facing => Team == Side.A ? 1 : -1;
        internal readonly Rect FeedbackBounds;
        internal readonly Transform FeedbackRoot;
        internal bool VisibleForFeedback => Alive && blinkAlpha > 0 && root.gameObject.activeInHierarchy && root.localScale.x > 0;
        internal Vector2 Feet => root.localPosition;
        internal Vector2 Center => Feet + Vector2.up * (bodyHeightUnits * .48f);
        internal Sprite Portrait => assets.Portrait(template, Team);
        internal Sprite SuperName => assets.SuperName(template);
        internal ActionClip Skill(string action) => assets.Skill(template, action);
        internal ActionClip Action(string action) => assets.Action(template, Team, action);

        internal UnitActorView(Transform board, BattleStageView stage, ExternalAssetProvider assets,
            InitialUnit unit, Side side, UnitTemplate model, Vector2 feet, int row, bool isCultivation, bool largeBoss, int visualUnitIdOverride = 0)
        {
            this.assets = assets;
            this.stage = stage;
            Template = model;
            Opening = unit;
            LivePanel = unit.Panel;
            baseOrder = BattleStageLayers.UnitRowBase + row * BattleStageLayers.UnitRowStride;
            Home = feet;
            Team = side;
            template = visualUnitIdOverride > 0 ? visualUnitIdOverride : unit.TemplateId;
            IsCultivation = isCultivation;
            NormalSkill = isCultivation ? Data.ClassicSkillBook.Describe(model, false) : model.NormalSkill;
            SuperSkill = isCultivation ? Data.ClassicSkillBook.Describe(model, true) : model.SuperSkill;
            IsMagicNormal = NormalSkill.Effects.Any(e => e.Type == Primitive.Damage && e.Channel == Channel.Magic);
            Melee = model.Role is Role.肉盾 or Role.利爪 or Role.平衡 || (model.Role is Role.英雄 or Role.召唤师 && !IsMagicNormal);
            Name = side + "·" + model.Name;
            hp = unit.Hp;
            maxHp = unit.Panel[(int)Stat.Hp];
            qi = unit.Qi;
            LargeBoss = largeBoss;
            var standardIdle = Action("idle");
            idle = largeBoss ? assets.BossIdle(template) ?? standardIdle : standardIdle;
            // 2x HD Flash sprites on 5.4-unit (540p, 100 PPU) camera: 0.50 is exact 1:1 native Flash pixel size.
            float visualScale = assets.VisualConfig(template).VisualScale;
            if (visualScale <= 0.01f) visualScale = 1f;
            float nativeScale = (row == 0 ? .48f : row == 1 ? .54f : .60f) * visualScale;
            bodyHeightUnits = standardIdle.RefHeight / 100f * nativeScale;
            if (largeBoss)
            {
                // Project framing for the existing clips, independent of row perspective or atlas resolution.
                float widthRatio = idle.Frames.Max(f => f.rect.width) / Mathf.Max(1, idle.RefHeight);
                bodyHeightUnits = Mathf.Min(3.05f, 3.65f / widthRatio);
            }
            // Stable, local facing-right bounds. Attack and hurt frames can extend far beyond the body.
            var reference = idle.Frames[0];
            float unitsPerPixel = bodyHeightUnits / Mathf.Max(1, idle.RefHeight);
            FeedbackBounds = new Rect(-reference.pivot * unitsPerPixel, reference.rect.size * unitsPerPixel);
            normalPose = new AttackPose(VisualConfig.NormalGeometry, Facing, bodyHeightUnits, FeedbackBounds);
            superPose = new AttackPose(VisualConfig.SuperGeometry, Facing, bodyHeightUnits, FeedbackBounds);
            sizeRatio = Mathf.Clamp(bodyHeightUnits / 1.55f, .52f, 1.85f);
            root = BattleStageView.Node(board, Name, feet);
            FeedbackRoot = stage.Feedback.CreateActorLayer(Id, feet);
            var targetRing = assets.Hud("target_ring");
            float ringMult = largeBoss ? sizeRatio : visualScale > 1.1f ? visualScale * 0.72f : 1f;
            var ringBaseScale = (targetRing ? new Vector3(.74f, .64f, 1) : new Vector3(.88f, .68f, 1)) * ringMult;
            ring = stage.Draw(root, "Highlight", targetRing ?? assets.Ring, 15, Vector2.zero, ringBaseScale, Color.white);
            ring.enabled = false;
            art = stage.Draw(root, "Art", null, 0, Vector2.zero, Vector2.one, Color.white);
            StatusLayer Layer(string name, float height, float size) => new(
                stage.Draw(root, name, null, 0, Vector2.up * (bodyHeightUnits * height), Vector2.one, Color.white),
                size * sizeRatio);
            control = Layer("Control", .80f, 85f);
            body = Layer("Status", .42f, 105f);
            // Classic 2012-2013 golden-yellow full-anger aura (buffer10000) behind the pet.
            flameClip = goldClip = assets.Effect("full_anger_gold") ?? assets.Effect("full_anger");
            SpriteRenderer Aura(string key, ActionClip clip, float up, float size, Color tint) =>
                stage.Draw(root, key, null, 0, Vector2.up * up, Vector2.one * (clip == null ? 1 : size * 100 / clip.SourceMaxSide), tint);
            fullAngerBack = Aura("FlameBack", flameClip, .70f * sizeRatio, 1.80f * sizeRatio, new Color(1f, .90f, .28f, .76f));
            fullAngerGold = Aura("FlameFront", goldClip, .64f * sizeRatio, 1.58f * sizeRatio, new Color(1f, .96f, .44f, .90f));

            // Overhead HP + Qi capsule bars positioned cleanly ABOVE pet's actual head!
            barOffsetY = Mathf.Min(bodyHeightUnits + .10f, 2.28f - feet.y);
            panel = BattleStageView.Node(root, "OverheadBar", Vector2.up * barOffsetY);
            if (largeBoss) panel.localScale = Vector3.one * 1.4f;

            var hpBgSpr = assets.Hud("flash_hp_bg");
            var hpFillSpr = assets.Hud("flash_hp_fill");
            var qiBgSpr = assets.Hud("flash_qi_bg");
            var qiFillSpr = assets.Hud("flash_qi_fill");
            var shieldSpr = assets.Hud("flash_shield");
            officialHud = hpBgSpr != null && hpFillSpr != null && qiBgSpr != null && qiFillSpr != null;

            if (officialHud)
            {
                const float s = .64f;
                float edgeX = -.61f * s;
                hpBg = stage.Draw(panel, "HPBg", hpBgSpr, 0, new Vector2(0, .062f), Vector2.one * s, Color.white);
                hpFill = stage.Draw(panel, "HP", hpFillSpr, 0, new Vector2(edgeX, .062f), Vector2.one * s, Color.white);
                shieldFill = stage.Draw(panel, "Shield", shieldSpr ?? hpFillSpr, 0, new Vector2(edgeX, .148f), new Vector2(s, s * .72f), Color.white);
                qiBg = stage.Draw(panel, "QiBg", qiBgSpr, 0, new Vector2(0, -.050f), Vector2.one * s, Color.white);
                qiFill = stage.Draw(panel, "Qi", qiFillSpr, 0, new Vector2(edgeX, -.050f), Vector2.one * s, Color.white);
                var elemSpr = assets.Hud("elem_" + (int)model.Element);
                elemIcon = stage.Draw(panel, "Element", elemSpr, 0, new Vector2(-.56f, .008f), Vector2.one * .42f, Color.white);
                elemIcon.enabled = elemSpr != null;
            }
            else
            {
                hpBg = stage.Draw(panel, "HPBg", assets.LeftPixel, 0, new Vector2(-.38f, .05f), new Vector2(.76f, .055f), Color.black);
                hpFill = stage.Draw(panel, "HP", assets.LeftPixel, 0, new Vector2(-.38f, .05f), new Vector2(.76f, .055f), new Color(.98f, .33f, .14f));
                shieldFill = stage.Draw(panel, "Shield", assets.LeftPixel, 0, new Vector2(-.38f, .11f), new Vector2(.76f, .035f), Color.cyan);
                qiBg = stage.Draw(panel, "QiBg", assets.LeftPixel, 0, new Vector2(-.38f, -.03f), new Vector2(.76f, .048f), Color.black);
                qiFill = stage.Draw(panel, "Qi", assets.LeftPixel, 0, new Vector2(-.38f, -.03f), new Vector2(.76f, .048f), SandboxWidgets.Gold);
                elemIcon = null;
            }
            if (unit.Id == stage.TrialFocus)
            {
                var plaque = assets.Hud("top_plaque");
                var pos = new Vector2(0, .265f);
                if (plaque) stage.Draw(panel, "Trial", plaque, baseOrder + 16, pos,
                    new Vector2(.50f / plaque.bounds.size.x, .19f / plaque.bounds.size.y), Color.white);
                stage.Label(panel, "试用", baseOrder + 17, pos, 12, SandboxWidgets.Gold);
            }
            Sort(baseOrder);
            Refresh();
            Tick(0);
        }

        void Sort(int order)
        {
            fullAngerBack.sortingOrder = order;
            body.Art.sortingOrder = order + 6;
            control.Art.sortingOrder = order + 7;
            art.sortingOrder = order + 2;
            fullAngerGold.sortingOrder = order + 4;
            hpBg.sortingOrder = qiBg.sortingOrder = order + 12;
            hpFill.sortingOrder = qiFill.sortingOrder = order + 13;
            shieldFill.sortingOrder = order + 14;
            if (elemIcon) elemIcon.sortingOrder = order + 15;
        }

        void Refresh(bool refreshStatuses = true)
        {
            if (!dying) art.color = new Color(1, 1, 1, blinkAlpha);
            float hpRatio = Mathf.Clamp01((float)Hp / maxHp);
            float shieldRatio = Mathf.Clamp01((float)Shield / maxHp);
            float qiRatio = Mathf.Clamp01(qi / 100f);
            bool hasShield = Shield > 0 && Hp > 0;
            if (officialHud)
            {
                const float s = .64f;
                hpFill.transform.localScale = new Vector3(s * hpRatio, s, 1);
                qiFill.transform.localScale = new Vector3(s * qiRatio, s, 1);
                shieldFill.enabled = hasShield;
                shieldFill.transform.localScale = new Vector3(s * shieldRatio, s * .72f, 1);
                if (elemIcon) elemIcon.enabled = elemIcon.sprite != null && hp > 0;
            }
            else
            {
                hpFill.transform.localScale = new Vector3(.76f * hpRatio, .055f, 1);
                shieldFill.enabled = hasShield;
                shieldFill.transform.localScale = new Vector3(.76f * shieldRatio, .035f, 1);
                qiFill.transform.localScale = new Vector3(.76f * qiRatio, .048f, 1);
            }
            if (refreshStatuses) RefreshStatusVfx();
            charged = Alive && qi >= 100 && !spendingQi;
            fullAngerBack.enabled = charged && flameClip != null;
            fullAngerGold.enabled = false;
            if (!charged) auraTime = 0;
            else UpdateAura();
        }

        internal static string SpecialKey(Stat stat) => stat switch
        {
            Stat.Stun => "stun", Stat.Sleep => "sleep", Stat.Burn => "burn",
            Stat.Freeze => "freeze", Stat.Poison => "poison", Stat.Immune => "immune",
            _ => null
        };

        void RefreshStatusVfx()
        {
            ActionClip First(Stat[] priority, ActionClip exclude = null)
            {
                if (!Alive) return null;
                foreach (var stat in priority)
                {
                    if (!statuses.ContainsKey(stat)) continue;
                    var key = stat == Stat.Frozen ? "freeze" : SpecialKey(stat);
                    var effect = assets.Effect("status_" + key);
                    if (effect != null && effect != exclude) return effect;
                }
                return null;
            }
            var head = SuppressControlVfx ? null : First(ControlPriority);
            control.Set(head);
            body.Set(First(BodyPriority, head));
            RefreshOverlays();
        }

        void UpdateAura()
        {
            if (flameClip == null) return;
            int index = flameClip.FrameIndex(auraTime);
            if (index != lastFlameIndex) fullAngerBack.sprite = flameClip.FrameAt(lastFlameIndex = index);
        }

        internal void ExtinguishFullAnger()
        {
            spendingQi = true;
            charged = fullAngerBack.enabled = false;
            auraTime = 0;
        }

        internal void Highlight(bool caster)
        {
            ring.enabled = false;
            if (caster) Sort(BattleStageLayers.ActingUnitOrder);
        }

        internal void Move(Vector2 offset)
        {
            Vector3 position = Home + offset;
            if (root.localPosition == position) return;
            root.localPosition = FeedbackRoot.localPosition = position;
            panel.localPosition = new Vector2(0, barOffsetY);
        }

        internal void Finish(bool caster)
        {
            ring.enabled = false;
            if (!caster) return;
            spendingQi = false;
            SetBlinkAlpha(1f);
            Move(Vector2.zero);
            Sort(baseOrder);
            Refresh(false);
        }

        void UpdatePanel() => panel.gameObject.SetActive(Alive && !stage.HideOverlays && overlayHideCount == 0 && blinkAlpha >= .95f);

        internal void RefreshOverlays()
        {
            UpdatePanel();
            control.Art.enabled = control.Art.sprite && !stage.HideOverlays;
            body.Art.enabled = body.Art.sprite && !stage.HideOverlays;
        }

        internal void PushOverlayHide()
        {
            overlayHideCount++;
            UpdatePanel();
        }

        internal void PopOverlayHide()
        {
            if (overlayHideCount == 0) return;
            overlayHideCount--;
            UpdatePanel();
        }

        internal void SetBlinkAlpha(float alpha)
        {
            blinkAlpha = alpha;
            if (!dying)
            {
                var color = art.color;
                color.a = alpha;
                art.color = color;
            }
            UpdatePanel();
        }

        internal void SlideBackward()
        {
            slideTime = .60f;
            art.transform.localPosition = Vector3.zero;
        }

        internal void Play(string action, float jumpAt = 0, float travelTime = 0)
        {
            pauseAt = jumpAt;
            pauseRemaining = travelTime;
            if (action == "hurt")
            {
                slideTime = 0;
                art.transform.localPosition = Vector3.zero;
            }
            elapsed = 0;
            motion = Action(action);
            motionPose = action == "normal" ? normalPose : action == "super" ? superPose : default;
            motionHeight = motion == Action("idle") ? motion.RefHeight : VisualConfig.MotionHeight(action, motion.RefHeight);
            motionTimeline = action == "super" ? VisualConfig.SuperTimeline :
                action == "normal" ? VisualConfig.NormalTimeline : null;
            UpdateMotion(0);
        }

        // Bubble frames preview a cumulative loss. Authoritative HP, shields and
        // death/revive state still come solely from the recorded event stream.
        internal void PreviewHit(int lost, int absorbed)
        {
            previewLoss = lost;
            previewAbsorbed = absorbed;
            Refresh(false);
        }

        internal void Apply(BattleEvent entry, bool animate = true, bool deferHurt = false)
        {
            switch (entry.Kind)
            {
                case EventKind.DotDamageResolved:
                    hp = ((DotDamage)entry.Payload).After;
                    if (animate) Play("hurt");
                    break;
                case EventKind.LethalPrevented:
                    // Core currently emits the surviving HP directly.
                    hp = entry.Payload is Change survival ? survival.After : (int)entry.Payload;
                    dying = false;
                    root.gameObject.SetActive(true);
                    UpdatePanel();
                    break;
                case EventKind.DamageResolved:
                    hp = ((Damage)entry.Payload).After;
                    if (animate && !deferHurt) Play("hurt");
                    break;
                case EventKind.HealResolved:
                    hp = ((Change)entry.Payload).After;
                    break;
                case EventKind.Revived:
                    hp = ((Change)entry.Payload).After;
                    dying = false;
                    deathFade = 0;
                    motion = null;
                    art.transform.localPosition = Vector3.zero;
                    root.gameObject.SetActive(true);
                    UpdatePanel();
                    break;
                case EventKind.QiChanged: qi = ((Change)entry.Payload).After; break;
                case EventKind.ShieldChanged: shield = ((Change)entry.Payload).After; break;
                case EventKind.Died:
                    hp = 0;
                    var death = (Death)entry.Payload;
                    qi = death.QiAfter;
                    shield = death.ShieldAfter;
                    statuses.Clear();
                    StatusVersion++;
                    ring.enabled = false;
                    panel.gameObject.SetActive(false);
                    dying = animate;
                    if (!animate) root.gameObject.SetActive(false);
                    slideTime = 0;
                    deathFade = DeathDuration;
                    if (animate)
                        stage.Effect(assets.Effect("death_wing"), Feet + Vector2.up * barOffsetY, 1.15f, 1f);
                    break;
                case EventKind.PanelChanged:
                    LivePanel = (Snapshot<int>)entry.Payload;
                    return;
                case EventKind.StatusDispelled:
                    statuses.Remove(((Status)entry.Payload).Key);
                    StatusVersion++;
                    break;
                case EventKind.StatusSet:
                case EventKind.StatusTicked:
                case EventKind.StatusExpired:
                    StatusVersion++;
                    var change = (StatusChange)entry.Payload;
                    if (change.After.HasValue) statuses[change.After.Value.Key] = change.After.Value;
                    else statuses.Remove(change.Before.Value.Key);
                    break;
                default: return;
            }
            if (animate) Refresh(entry.Kind is EventKind.StatusSet or EventKind.StatusExpired or EventKind.StatusDispelled
                or EventKind.ShieldChanged or EventKind.Died or EventKind.Revived);
        }

        // Keep the action clock running while the movie or a composite effect draws the caster.
        internal void SetCastHidden(bool hidden) => root.localScale = hidden ? Vector3.zero : Vector3.one;

        internal void SetSuperHidden(bool hidden)
        {
            if (!dying) root.gameObject.SetActive(!hidden && Alive);
        }

        internal void Settle()
        {
            motion = null;
            dying = false;
            previewLoss = previewAbsorbed = 0;
            pauseRemaining = 0;
            art.transform.localPosition = Vector3.zero;
            SetSuperHidden(false);
            overlayHideCount = 0;
            slideTime = 0;
            spendingQi = false;
            SetBlinkAlpha(1f);
            Refresh();
            Tick(0);
        }

        internal void ShowForCapture()
        {
            overlayHideCount = 0;
            slideTime = 0;
            motion = null;
            control.Set(null);
            body.Set(null);
            dying = charged = false;
            deathFade = 0f;
            art.transform.localPosition = Vector3.zero;
            art.color = Color.white;
            ring.enabled = control.Art.enabled = body.Art.enabled = false;
            fullAngerBack.enabled = fullAngerGold.enabled = false;
            panel.gameObject.SetActive(false);
            root.gameObject.SetActive(true);
            Tick(0);
        }

        internal void SetCaptureAlpha(float alpha)
        {
            float clamped = Mathf.Clamp01(alpha);
            art.color = new Color(1f, 1f, 1f, clamped);
            if (clamped <= .001f) root.gameObject.SetActive(false);
        }

        internal void Tick(float delta)
        {
            if (!root.gameObject.activeSelf) return;
            if (dying)
            {
                deathFade -= delta;
                if (deathFade <= 0)
                {
                    dying = false;
                    root.gameObject.SetActive(false);
                    return;
                }
                float alpha = Mathf.Clamp01(deathFade / DeathDuration);
                art.color = new Color(1, 1, 1, alpha);
                return;
            }
            control.Tick(delta);
            body.Tick(delta);
            if (charged)
            {
                auraTime += delta;
                UpdateAura();
            }
            UpdateMotion(delta);
        }

        void UpdateMotion(float delta)
        {
            if (pauseRemaining > 0 && elapsed + delta > pauseAt)
            {
                float paused = Mathf.Min(pauseRemaining, elapsed + delta - pauseAt);
                delta -= paused;
                pauseRemaining -= paused;
            }
            elapsed += delta;
            if (motion != null && elapsed >= motion.Duration)
            {
                elapsed = Mathf.Max(0, elapsed - motion.Duration);
                motion = null;
            }
            bool cast = motion != null && motionPose.Geometry != null;
            var pivot = cast ? motionPose.Cast : Vector2.zero;
            if (slideTime > 0)
            {
                slideTime = Mathf.Max(0, slideTime - delta);
                float ease = 1f - Mathf.Pow(slideTime / .60f, 3f);
                if (slideTime > 0) pivot.x -= Facing * .30f * ease;
            }
            art.transform.localPosition = pivot;
            var clip = motion ?? idle;
            int index = clip.FrameIndex(elapsed);
            if (clip == lastClip && index == lastFrameIndex) return;
            if (clip != lastClip)
            {
                float scale = bodyHeightUnits / Mathf.Max(.01f, (motion != null ? motionHeight : idle.RefHeight) / 100f);
                var size = cast ? SkillGeometry.Scale(clip, motionPose.Geometry.CastSize, Facing) * motionPose.Scale
                    : new Vector2(Facing * scale, scale);
                art.transform.localScale = new Vector3(size.x, size.y, 1);
                lastClip = clip;
            }
            // Only the baked light burst uses a black matte. Return to normal blending for hurt/idle.
            bool light = motion != null && motionTimeline != null && motionTimeline.AddFrom > 0
                && index >= motionTimeline.Frame(motionTimeline.AddFrom, clip.Timing.FrameCount)
                && index < motionTimeline.Frame(motionTimeline.AddUntil, clip.Timing.FrameCount);
            var material = light && assets.AdditiveMaterial ? assets.AdditiveMaterial : assets.SpriteMaterial;
            if (art.sharedMaterial != material) art.sharedMaterial = material;
            art.sprite = clip.FrameAt(lastFrameIndex = index);
        }
    }
}
