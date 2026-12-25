using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using UnityEngine;

namespace Aoqi.Runtime
{
    internal sealed class UnitActorView
    {
        readonly Dictionary<Stat, Status> statuses = new();
        readonly ExternalAssetProvider assets;
        readonly SpriteRenderer statusFx, art, fullAngerBack, fullAngerGold, ring, hpBg, hpFill, shieldFill, qiBg, qiFill, elemIcon;
        readonly SpriteRenderer[] buffSlots = new SpriteRenderer[6];
        readonly BattleStageView stage;
        readonly bool officialHud;
        readonly Transform root, panel;
        readonly int template, maxHp, baseOrder;
        readonly float bodyHeightUnits, sizeRatio, barOffsetY;
        readonly ActionClip idle, flameClip, goldClip;
        ActionClip motion, lastClip;
        int lastFrameIndex = -1, lastFlameIndex = -1;
        bool hurt, flashing, charged, dying;
        float elapsed, auraTime, deathFade, slideTime, blinkAlpha = 1f;
        int overlayHideCount;
        bool spendingQi;
        internal BattleVisualEntry VisualConfig => assets.VisualConfig(template);
        int hp, qi, shield;
        ActionClip statusClip;
        float statusTime;
        Stat activeEffect;
        int statusFrame;
        static readonly Stat[] Priority = { Stat.Stun, Stat.Sleep, Stat.Burn, Stat.Freeze, Stat.Poison, Stat.Immune };
        internal string Id => Opening.Id;
        internal UnitTemplate Template { get; }
        internal InitialUnit Opening { get; }
        internal int Hp => hp;
        internal int MaxHp => maxHp;
        internal int Shield => shield;
        internal int Qi => qi;
        internal bool Alive => hp > 0;
        internal int StatusVersion { get; private set; }
        internal IReadOnlyDictionary<Stat, Status> ActiveStatuses => statuses;
        internal readonly string Name;
        internal readonly Side Team;
        internal readonly bool Melee;
        internal readonly bool IsMagicNormal;
        internal readonly Vector2 Home;
        internal float Facing => Team == Side.A ? 1 : -1;
        internal Vector2 Center => (Vector2)root.localPosition + Vector2.up * (bodyHeightUnits * .48f);
        internal Sprite Portrait => assets.Portrait(template, Team);
        internal Sprite SuperName => assets.SuperName(template);
        internal ActionClip Skill(string action) => assets.Skill(template, action);
        internal ActionClip Action(string action) => assets.Action(template, Team, action);

        internal UnitActorView(Transform board, BattleStageView stage, ExternalAssetProvider assets,
            InitialUnit unit, Side side, UnitTemplate model, Vector2 feet, int row)
        {
            this.assets = assets;
            this.stage = stage;
            Template = model;
            Opening = unit;
            baseOrder = 100 + row * 20;
            Home = feet;
            Team = side;
            Melee = model.Role == Role.肉盾 || model.Role == Role.利爪 || model.Role == Role.平衡;
            template = unit.TemplateId;
            IsMagicNormal = model.NormalSkill.Effects.Any(e => e.Type == Primitive.Damage && e.Channel == Channel.Magic);
            Name = side + "·" + model.Name;
            hp = unit.Hp;
            maxHp = unit.Panel[(int)Stat.Hp];
            qi = unit.Qi;
            idle = Action("idle");
            // 2x HD Flash sprites on 5.4-unit (540p, 100 PPU) camera: 0.50 is exact 1:1 native Flash pixel size.
            float nativeScale = row == 0 ? .48f : row == 1 ? .54f : .60f;
            bodyHeightUnits = idle.RefHeight / 100f * nativeScale;
            sizeRatio = Mathf.Clamp(bodyHeightUnits / 1.55f, .52f, 1.15f);
            root = BattleStageView.Node(board, Name, feet);
            var targetRing = assets.Hud("target_ring");
            var ringBaseScale = targetRing ? new Vector3(.74f, .64f, 1) : new Vector3(.88f, .68f, 1);
            ring = stage.Draw(root, "Highlight", targetRing ?? assets.Ring, 15, Vector2.zero, ringBaseScale, Color.white);
            ring.enabled = false;
            art = stage.Draw(root, "Art", null, 0, Vector2.zero, Vector2.one, Color.white);
            statusFx = stage.Draw(root, "Status", null, 0, Vector2.zero, Vector2.one, Color.white);
            statusFx.enabled = false;
            // Classic 2012-2013 golden-yellow full-anger aura (buffer10000) behind the pet.
            flameClip = goldClip = assets.Effect("full_anger_gold") ?? assets.Effect("full_anger");
            SpriteRenderer Aura(string key, ActionClip clip, float up, float size, Color tint) =>
                stage.Draw(root, key, null, 0, Vector2.up * up, Vector2.one * (clip == null ? 1 : size * 100 / clip.SourceMaxSide), tint);
            fullAngerBack = Aura("FlameBack", flameClip, .70f * sizeRatio, 1.80f * sizeRatio, new Color(1f, .90f, .28f, .76f));
            fullAngerGold = Aura("FlameFront", goldClip, .64f * sizeRatio, 1.58f * sizeRatio, new Color(1f, .96f, .44f, .90f));

            // Overhead HP + Qi capsule bars positioned cleanly ABOVE pet's actual head!
            barOffsetY = Mathf.Min(bodyHeightUnits + .10f, 2.28f - feet.y);
            panel = BattleStageView.Node(root, "OverheadBar", Vector2.up * barOffsetY);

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
            // Crisp official Flash BuffEffec art badge slots above the overhead HP bar (replaces tiny fuzzy TextMesh!)
            for (int i = 0; i < buffSlots.Length; i++)
            {
                buffSlots[i] = stage.Draw(panel, "Buff" + i, null, 0, Vector2.zero, Vector2.one * .44f, Color.white);
                buffSlots[i].enabled = false;
            }
            Sort(baseOrder);
            Refresh();
            Tick(0);
        }

        void Sort(int order)
        {
            fullAngerBack.sortingOrder = order;
            statusFx.sortingOrder = order + 6;
            art.sortingOrder = order + 2;
            fullAngerGold.sortingOrder = order + 4;
            hpBg.sortingOrder = qiBg.sortingOrder = order + 12;
            hpFill.sortingOrder = qiFill.sortingOrder = order + 13;
            shieldFill.sortingOrder = order + 14;
            if (elemIcon) elemIcon.sortingOrder = order + 15;
            for (int i = 0; i < buffSlots.Length; i++) buffSlots[i].sortingOrder = order + 16;
        }

        Color ArtTint => flashing ? new Color(1, .52f, .52f, blinkAlpha) : new Color(1, 1, 1, blinkAlpha);

        void Refresh()
        {
            if (!dying) art.color = ArtTint;
            float hpRatio = Mathf.Clamp01((float)hp / maxHp);
            float shieldRatio = Mathf.Clamp01((float)shield / maxHp);
            float qiRatio = Mathf.Clamp01(qi / 100f);
            bool hasShield = shield > 0 && hp > 0;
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
            RefreshChips(hasShield ? .265f : .205f);
            RefreshStatusVfx();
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
            Stat selected = default;
            if (Alive)
                foreach (var stat in Priority)
                    if (statuses.ContainsKey(stat)) { selected = stat; break; }
            if (selected == activeEffect) return;
            activeEffect = selected;
            var next = selected == default ? null : assets.Effect("status_" + SpecialKey(selected));
            statusFx.enabled = next != null;
            statusClip = next;
            if (next == null) return;
            statusTime = 0;
            statusFrame = 0;
            bool head = StatusMeta.IsControl(selected);
            statusFx.transform.localPosition = Vector2.up * (head ? bodyHeightUnits * .80f : bodyHeightUnits * .42f);
            statusFx.transform.localScale = Vector3.one * (((head ? 85f : 105f) * sizeRatio) / next.SourceMaxSide);
            statusFx.sprite = next.FrameAt(0);
        }

        void RefreshChips(float y)
        {
            int count = 0;
            void Add(Sprite sprite)
            {
                if (!sprite || count == buffSlots.Length) return;
                var slot = buffSlots[count++];
                slot.sprite = sprite;
                slot.enabled = true;
                slot.transform.localScale = Vector3.one * Mathf.Min(.22f / sprite.bounds.size.y, .45f / sprite.bounds.size.x);
            }
            if (Alive)
            {
                foreach (var stat in Priority)
                    if (statuses.ContainsKey(stat)) Add(assets.Word(SpecialKey(stat)));
                foreach (var st in statuses.Values)
                {
                    // Speed has no packed badge. Taunt has only the larger pop art.
                    if (st.Key < Stat.PAtk || st.Key > Stat.Taunt || st.Key == Stat.Speed) continue;
                    string dir = st.Value >= 0 ? "up" : "dn";
                    Add(assets.Hud(st.Key == Stat.Taunt ? $"buff_pop_13_{dir}" : $"buff_chip_{(int)st.Key}_{dir}"));
                }
            }
            for (int i = 0; i < buffSlots.Length; i++)
            {
                if (i >= count) { buffSlots[i].enabled = false; continue; }
                int columns = Mathf.Min(3, count - i / 3 * 3);
                buffSlots[i].transform.localPosition = new Vector2((i % 3 - (columns - 1) * .5f) * .46f, y + i / 3 * .23f);
            }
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
            if (caster) Sort(260);
        }

        internal void Move(Vector2 offset)
        {
            Vector3 position = Home + offset;
            if (root.localPosition == position) return;
            root.localPosition = position;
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
        }

        void UpdatePanel() => panel.gameObject.SetActive(Alive && overlayHideCount == 0 && blinkAlpha >= .95f);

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

        internal void Play(string action)
        {
            if (action == "hurt") slideTime = 0;
            if (hurt || action == "hurt") art.transform.localPosition = Vector3.zero;
            elapsed = 0;
            hurt = action == "hurt";
            motion = Action(action);
            Tick(0);
        }

        internal void Apply(BattleEvent entry, bool animate = true)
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
                    if (animate) Play("hurt");
                    break;
                case EventKind.HealResolved:
                    hp = ((Change)entry.Payload).After;
                    break;
                case EventKind.Revived:
                    hp = ((Change)entry.Payload).After;
                    dying = false;
                    deathFade = 0;
                    motion = null;
                    hurt = flashing = false;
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
                    RefreshStatusVfx();
                    ring.enabled = false;
                    panel.gameObject.SetActive(false);
                    dying = animate;
                    if (!animate) root.gameObject.SetActive(false);
                    overlayHideCount = 0;
                    slideTime = 0;
                    deathFade = .80f;
                    if (animate)
                        stage.Effect(assets.Effect("death_wing"), Home + Vector2.up * barOffsetY, 1.15f, 1f);
                    break;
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
            if (animate) Refresh();
        }

        internal void Settle()
        {
            motion = null;
            hurt = flashing = dying = false;
            art.transform.localPosition = Vector3.zero;
            root.gameObject.SetActive(hp > 0);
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
            motion = statusClip = null;
            hurt = flashing = dying = charged = false;
            deathFade = 0f;
            art.transform.localPosition = Vector3.zero;
            art.color = Color.white;
            ring.enabled = statusFx.enabled = false;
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
                float alpha = Mathf.Clamp01(deathFade / .80f);
                art.color = new Color(1, 1, 1, alpha);
                return;
            }
            if (statusClip != null)
            {
                statusTime += delta;
                int frame = statusClip.FrameIndex(statusTime);
                if (frame != statusFrame) statusFx.sprite = statusClip.FrameAt(statusFrame = frame);
            }
            if (charged)
            {
                auraTime += delta;
                UpdateAura();
            }
            elapsed += delta;
            if (motion != null && elapsed >= motion.Duration)
            {
                elapsed = Mathf.Max(0, elapsed - motion.Duration);
                motion = null;
                if (hurt) art.transform.localPosition = Vector3.zero;
                hurt = false;
            }
            if (slideTime > 0)
            {
                slideTime = Mathf.Max(0, slideTime - delta);
                float ease = 1f - Mathf.Pow(slideTime / .60f, 3f);
                art.transform.localPosition = slideTime > 0 ? Vector3.left * (Facing * .30f * ease) : Vector3.zero;
            }
            else if (hurt) art.transform.localPosition = Vector3.right * (Mathf.Sin(elapsed * 85) * .06f);
            bool flash = hurt && elapsed < .11f;
            if (flash != flashing)
            {
                flashing = flash;
                art.color = ArtTint;
            }
            var clip = motion ?? idle;
            int index = clip.FrameIndex(elapsed);
            if (clip == lastClip && index == lastFrameIndex) return;
            if (clip != lastClip)
            {
                float scale = bodyHeightUnits / Mathf.Max(.01f, clip.RefHeight / 100f);
                art.transform.localScale = new Vector3(Facing * scale, scale, 1);
                lastClip = clip;
            }
            art.sprite = clip.FrameAt(lastFrameIndex = index);
        }
    }
}
