using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using UnityEngine;

namespace Aoqi.Runtime
{
    internal sealed class UnitActorView
    {
        static readonly string[] Badges = { "生命", "物攻", "魔攻", "物防", "魔防", "超攻", "超防", "速度", "命中", "闪避", "暴击", "格挡", "减伤", "嘲讽" };
        readonly Dictionary<Stat, Status> statuses = new();
        readonly ExternalAssetProvider assets;
        readonly SpriteRenderer art, fullAngerBack, fullAngerGold, ring, hpBg, hpFill, shieldFill, qiBg, qiFill, panelBg;
        readonly TextMesh name, status;
        readonly MeshRenderer nameRenderer, statusRenderer;
        readonly Transform root, panel;
        readonly int template, maxHp, baseOrder;
        readonly float targetHeightUnits;
        readonly ActionClip idle, flameClip, goldClip;
        ActionClip motion, lastClip;
        int lastFrameIndex = -1, lastFlameIndex = -1, lastGoldIndex = -1;
        bool hurt, flashing, charged;
        float elapsed, auraTime;
        int hp, qi, armor;
        internal readonly string Name;
        internal readonly Side Team;
        internal readonly bool Melee;
        internal readonly Vector2 Home;
        internal float Facing => Team == Side.A ? 1 : -1;
        internal Vector2 Center => (Vector2)root.localPosition + Vector2.up * .72f;
        internal Sprite Portrait => assets.Portrait(template, Team);
        internal Sprite SuperName => assets.SuperName(template);
        internal ActionClip Skill(string action) => assets.Skill(template, action);
        internal ActionClip Action(string action) => assets.Action(template, Team, action);

        internal UnitActorView(Transform board, BattleStageView stage, ExternalAssetProvider assets,
            InitialUnit unit, Side side, UnitTemplate model, Vector2 feet, int row)
        {
            this.assets = assets;
            targetHeightUnits = 1.57f + row * .14f;
            baseOrder = 100 + row * 20;
            Home = feet;
            Team = side;
            Melee = model.Role == Role.肉盾 || model.Role == Role.利爪 || model.Role == Role.平衡;
            template = unit.TemplateId;
            Name = side + "·" + model.Name;
            hp = maxHp = unit.Panel[(int)Stat.Hp];
            qi = unit.Qi;
            idle = Action("idle");
            root = BattleStageView.Node(board, Name, feet);
            ring = stage.Draw(root, "Highlight", assets.Ring, 15, Vector2.zero, new Vector2(.86f,.68f), Color.white);
            ring.enabled = false;
            art = stage.Draw(root, "Art", null, 0, Vector2.zero, Vector2.one, Color.white);
            flameClip = assets.Effect("full_anger");
            goldClip = assets.Effect("full_anger_gold");
            SpriteRenderer Aura(string key, ActionClip clip, float up, float size, float alpha) =>
                stage.Draw(root, key, null, 0, Vector2.up * up, Vector2.one * (clip == null ? 1 : size * 100 / clip.SourceMaxSide), new Color(1,1,1,alpha));
            fullAngerBack = Aura("Flame", flameClip, .83f, 1.9f, 1);
            fullAngerGold = Aura("Gold", goldClip, .54f, 1.35f, .6f);
            panel = BattleStageView.Node(root, "Status", Vector2.down * .12f);
            panelBg = stage.Draw(panel, "Panel", assets.Pixel, 0, Vector2.zero, new Vector2(.92f,.23f), SandboxWidgets.Ink);
            name = stage.Label(panel, model.Name, 0, new Vector2(-.12f,.05f), 10, BattleStageView.TeamColor(side));
            if (model.Name.Length > 6) name.transform.localScale = Vector3.one * (6f / model.Name.Length);
            status = stage.Label(panel, "", 0, new Vector2(.31f,.05f), 9, SandboxWidgets.Gold);
            nameRenderer = name.GetComponent<MeshRenderer>();
            statusRenderer = status.GetComponent<MeshRenderer>();
            SpriteRenderer Bar(string key, float up, float thickness) => stage.Draw(panel, key, assets.LeftPixel, 0,
                new Vector2(-.42f, up), new Vector2(.84f, thickness), Color.black);
            hpBg = Bar("HP background", -.03f, .04f);
            hpFill = Bar("HP", -.03f, .04f);
            shieldFill = Bar("Shield", -.02f, .02f);
            qiBg = Bar("Qi background", -.08f, .03f);
            qiFill = Bar("Qi", -.08f, .03f);
            Sort(baseOrder);
            Refresh();
            Tick(0);
        }

        void Sort(int order)
        {
            fullAngerBack.sortingOrder = order;
            art.sortingOrder = order + 2;
            fullAngerGold.sortingOrder = order + 4;
            panelBg.sortingOrder = order + 6;
            hpBg.sortingOrder = qiBg.sortingOrder = order + 7;
            hpFill.sortingOrder = qiFill.sortingOrder = order + 8;
            shieldFill.sortingOrder = nameRenderer.sortingOrder = statusRenderer.sortingOrder = order + 9;
        }

        Color Dim(Color color)
        {
            if (hp <= 0) color.a *= .28f;
            return color;
        }

        void Refresh()
        {
            art.color = Dim(flashing ? new Color(1,.52f,.52f) : Color.white);
            panelBg.color = Dim(SandboxWidgets.Ink);
            hpBg.color = qiBg.color = Dim(Color.black);
            hpFill.color = Dim(new Color(.24f,.91f,.54f));
            shieldFill.color = Dim(Color.cyan);
            qiFill.color = Dim(qi >= 100 ? SandboxWidgets.Gold : new Color(.29f,.6f,1));
            hpFill.transform.localScale = new Vector3(.84f * hp / maxHp, .04f, 1);
            shieldFill.transform.localScale = new Vector3(.84f * Mathf.Clamp01((float)armor / maxHp), .02f, 1);
            qiFill.transform.localScale = new Vector3(.84f * Mathf.Clamp01(qi / 100f), .03f, 1);
            name.color = Dim(BattleStageView.TeamColor(Team));
            status.color = Dim(SandboxWidgets.Gold);
            status.text = statuses.Count == 0 ? qi.ToString() : Badges[(int)statuses.Values.First().Key] + (statuses.Count > 1 ? "+" : "");
            charged = hp > 0 && qi >= 100;
            fullAngerBack.enabled = charged && flameClip != null;
            fullAngerGold.enabled = charged && goldClip != null;
            if (!charged) auraTime = 0;
            else UpdateAura();
        }

        void UpdateAura()
        {
            void SetFrame(SpriteRenderer renderer, ActionClip clip, ref int last)
            {
                if (clip == null) return;
                int index = clip.FrameIndex(auraTime);
                if (index != last) renderer.sprite = clip.FrameAt(last = index);
            }
            SetFrame(fullAngerBack, flameClip, ref lastFlameIndex);
            SetFrame(fullAngerGold, goldClip, ref lastGoldIndex);
        }

        internal void Highlight(bool caster)
        {
            ring.color = caster ? SandboxWidgets.Gold : new Color(1,.12f,.08f);
            ring.enabled = true;
            if (caster) Sort(260);
        }

        internal void Move(Vector2 offset)
        {
            Vector3 position = Home + offset;
            if (root.localPosition == position) return;
            root.localPosition = position;
            panel.localPosition = new Vector2(offset.sqrMagnitude > .04f ? -Facing * .16f : 0, -.12f);
        }

        internal void Finish(bool caster)
        {
            ring.enabled = false;
            if (!caster) return;
            Move(Vector2.zero);
            Sort(baseOrder);
        }

        internal void Play(string action)
        {
            if (hurt) art.transform.localPosition = Vector3.zero;
            elapsed = 0;
            hurt = action == "hurt";
            motion = Action(action);
            Tick(0);
        }

        internal void Apply(BattleEvent entry)
        {
            switch (entry.Kind)
            {
                case EventKind.DamageResolved:
                    hp = ((Damage)entry.Payload).After;
                    Play("hurt");
                    break;
                case EventKind.HealResolved:
                case EventKind.Revived:
                    hp = ((Change)entry.Payload).After;
                    break;
                case EventKind.QiChanged: qi = ((Change)entry.Payload).After; break;
                case EventKind.ShieldChanged: armor = ((Change)entry.Payload).After; break;
                case EventKind.Died:
                    hp = 0;
                    var death = (Death)entry.Payload;
                    qi = death.QiAfter;
                    armor = death.ShieldAfter;
                    statuses.Clear();
                    break;
                case EventKind.StatusSet:
                case EventKind.StatusTicked:
                case EventKind.StatusExpired:
                    var change = (StatusChange)entry.Payload;
                    if (change.After.HasValue) statuses[change.After.Value.Key] = change.After.Value;
                    else statuses.Remove(change.Before.Value.Key);
                    break;
                default: return;
            }
            Refresh();
        }

        internal void Tick(float delta)
        {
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
            if (hurt) art.transform.localPosition = Vector3.right * (Mathf.Sin(elapsed * 85) * .06f);
            bool flash = hurt && elapsed < .11f;
            if (flash != flashing)
            {
                flashing = flash;
                art.color = Dim(flash ? new Color(1,.52f,.52f) : Color.white);
            }
            var clip = motion ?? idle;
            int index = clip.FrameIndex(elapsed);
            if (clip == lastClip && index == lastFrameIndex) return;
            if (clip != lastClip)
            {
                float scale = targetHeightUnits / Mathf.Max(.01f, clip.RefHeight / 100f);
                art.transform.localScale = new Vector3(Facing * scale, scale, 1);
                lastClip = clip;
            }
            art.sprite = clip.FrameAt(lastFrameIndex = index);
        }
    }
}
