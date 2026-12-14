using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class UnitActorView
    {
        static readonly string[] Badges = { "生命", "物攻", "魔攻", "物防", "魔防", "超攻", "超防", "速度", "命中", "闪避", "暴击", "格挡", "减伤", "嘲讽" };
        readonly Dictionary<Stat, Status> statuses = new Dictionary<Stat, Status>();
        readonly List<Text> floats = new List<Text>();
        readonly ExternalAssetProvider assets;
        readonly SandboxWidgets ui;
        readonly Transform tile;
        readonly Image art, health, shield, energy;
        readonly Text status, numbers;
        readonly CanvasGroup body;
        readonly Side side;
        readonly int template, maxHp;
        readonly ActionClip idle;
        ActionClip motion;
        bool hurt;
        float elapsed;
        int hp, qi, armor;
        internal readonly string Name;
        internal Sprite Portrait => assets.Portrait(template, side);

        internal UnitActorView(Transform tile, SandboxWidgets ui, ExternalAssetProvider assets, InitialUnit unit, Side side, string name)
        {
            this.tile = tile;
            this.ui = ui;
            this.assets = assets;
            this.side = side;
            template = unit.TemplateId;
            Name = side + "·" + name;
            hp = maxHp = unit.Panel[(int)Stat.Hp];
            qi = unit.Qi;
            idle = assets.Action(template, side, "idle");
            body = ui.Box(tile, name, 0, 0, 282, 240).gameObject.AddComponent<CanvasGroup>();
            art = ui.Panel(body.transform, Color.white, 0, -45, 160, 160);
            art.rectTransform.pivot = new Vector2(.5f, 0);
            if (side == Side.B) art.transform.localScale = new Vector3(-1, 1, 1);
            var hud = ui.Panel(body.transform, SandboxWidgets.Ink, 0, -81, 270, 66).transform;
            ui.Panel(hud, Color.white, -104, 0, 53, 53, assets.Avatar(template, side));
            ui.Label(hud, name, -12, 17, 132, 28, 20);
            numbers = ui.Label(hud, "", 92, 17, 82, 28, 17);
            Image Bar(float up, float height, Color color)
            {
                var bar = ui.Panel(hud, color, -72, up, 198, height);
                bar.rectTransform.pivot = new Vector2(0, .5f);
                return bar;
            }
            Bar(-5, 12, Color.black);
            health = Bar(-5, 12, new Color(.24f,.91f,.54f));
            shield = Bar(-2, 6, Color.cyan);
            Bar(-21, 8, Color.black);
            energy = Bar(-21, 8, Color.blue);
            status = ui.Label(body.transform, "", 0, -31, 274, 30, 18);
            status.color = SandboxWidgets.Gold;
            status.gameObject.AddComponent<Outline>();
            Refresh();
            Tick(0);
        }

        void Refresh()
        {
            body.alpha = hp > 0 ? 1 : .22f;
            health.rectTransform.sizeDelta = new Vector2(198f * hp / maxHp, 12);
            shield.rectTransform.sizeDelta = new Vector2(198f * Mathf.Clamp01((float)armor / maxHp), 6);
            energy.rectTransform.sizeDelta = new Vector2(1.98f * qi, 8);
            energy.color = qi >= 100 ? SandboxWidgets.Gold : new Color(.29f,.6f,1);
            numbers.text = hp + " / " + qi;
            status.text = string.Join("  ", statuses.Values.Select(value => Badges[(int)value.Key] +
                (value.Key == Stat.Taunt || value.Key == Stat.DamageReduce ? "" : value.Value > 0 ? "↑" : "↓") + value.Turns));
        }

        internal ActionClip Play(string action)
        {
            elapsed = 0;
            hurt = action == "hurt";
            motion = assets.Action(template, side, action);
            Tick(0);
            return motion;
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

        internal void Float(string message, Color color)
        {
            foreach (var prior in floats) prior.rectTransform.anchoredPosition += Vector2.up * 32;
            var text = ui.Label(tile, message, 0, 5, 280, 44, 29);
            text.color = color;
            text.gameObject.AddComponent<Outline>().effectDistance = new Vector2(2, -2);
            floats.Add(text);
        }

        internal void Tick(float delta)
        {
            elapsed += delta;
            if (motion != null && elapsed >= motion.Duration)
            {
                elapsed -= motion.Duration;
                motion = null;
            }
            var clip = motion ?? idle;
            var frame = clip.Frames[(int)(elapsed * clip.Timing.Fps) % clip.Frames.Length];
            if (art.sprite != frame)
            {
                art.sprite = frame;
                var size = frame.rect.size;
                art.rectTransform.sizeDelta = size * Mathf.Min(260 / size.x, 153 / size.y);
            }
            float offset = 0;
            if (motion != null)
                offset = hurt ? Mathf.Sin(elapsed * 85) * 9 : Mathf.Sin(Mathf.PI * elapsed / clip.Duration) * (side == Side.A ? 88 : -88);
            art.rectTransform.anchoredPosition = new Vector2(offset, -45);
            art.color = motion != null && hurt && elapsed < .11f ? new Color(1f, .52f, .52f, 1f) : Color.white;
            for (int index = floats.Count - 1; index >= 0; index--)
            {
                var text = floats[index];
                text.rectTransform.anchoredPosition += Vector2.up * (delta * 100);
                var color = text.color;
                color.a -= delta * 1.25f;
                text.color = color;
                if (color.a > 0) continue;
                Object.Destroy(text.gameObject);
                floats.RemoveAt(index);
            }
        }
    }
}
