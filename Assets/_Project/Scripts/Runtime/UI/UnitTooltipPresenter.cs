using System.Text;
using Aoqi.Core;
using UnityEngine;

namespace Aoqi.Runtime
{
    internal sealed class UnitTooltipPresenter
    {
        readonly UnitTooltipView view;
        readonly BattleStageView stage;
        readonly ExternalAssetProvider assets;
        UnitActorView current;
        int hp, qi, shield, version;

        internal UnitTooltipPresenter(UnitTooltipView view, BattleStageView stage, ExternalAssetProvider assets)
        {
            this.view = view;
            this.stage = stage;
            this.assets = assets;
        }

        internal void Hide()
        {
            if (current == null) return;
            current = null;
            view.SetVisible(false);
        }

        internal void Tick(Vector2 pointer)
        {
            var unit = stage.HitTestUnit(pointer);
            if (unit == null) { Hide(); return; }
            bool changed = current != unit;
            if (changed)
            {
                current = unit;
                Describe(unit);
            }
            if (changed || hp != unit.Hp || qi != unit.Qi || shield != unit.Shield || version != unit.StatusVersion)
            {
                hp = unit.Hp;
                qi = unit.Qi;
                shield = unit.Shield;
                version = unit.StatusVersion;
                view.UpdateVitals($"生命 <color=#82F69A>{hp}/{unit.MaxHp}</color>  护盾 <color=#70DEFF>{shield}</color>  气势 <color=#FFDB68>{qi}/100</color>",
                    Effects(unit));
            }
            view.Position(pointer, unit.Team == Side.A);
        }

        void Describe(UnitActorView unit)
        {
            var model = unit.Template;
            var panel = unit.Opening.Panel;
            string side = unit.Team == Side.A ? "<color=#70DEFF>我方</color>" : "<color=#FF9874>敌方</color>";
            string tags = $"{model.Role}   {model.Faction}   {side}";
            string stats = $"物攻 {panel[(int)Stat.PAtk]}   魔攻 {panel[(int)Stat.MAtk]}   超攻 {panel[(int)Stat.SAtk]}\n" +
                           $"物防 {panel[(int)Stat.PDef]}   魔防 {panel[(int)Stat.MDef]}   速度 {panel[(int)Stat.Speed]}";
            string SkillLine(string kind, Skill skill) =>
                $"<color=#FFD781>{kind}·{skill.Name}</color>  {skill.LoreDescription}";
            var lines = new StringBuilder(SkillLine("普攻", model.NormalSkill));
            lines.Append('\n').Append(SkillLine("超杀", model.SuperSkill));
            foreach (var passive in model.Passives)
                lines.Append('\n').Append(SkillLine("被动", passive.Skill));
            view.Describe(unit.Portrait, assets.Hud("elem_" + (int)model.Element), assets.Hud("role_" + (int)model.Role),
                model.Name, tags, stats, lines.ToString(), model.HeroSkill == null ? "" : SkillLine("英雄技", model.HeroSkill.Skill));
        }

        static string Effects(UnitActorView unit)
        {
            if (unit.ActiveStatuses.Count == 0) return "";
            var text = new StringBuilder("状态  ");
            foreach (var st in unit.ActiveStatuses.Values)
            {
                text.Append(StatusMeta.IsNegative(st.Key, st.Value) ? "<color=#FFAC90>" : "<color=#87EFC2>");
                text.Append(BattlePlaybackController.StatName(st.Key));
                if (st.Key >= Stat.PAtk && st.Key <= Stat.DamageReduce)
                    text.Append((st.Value / 100m).ToString("+0.##;-0.##;0")).Append('%');
                text.Append('(').Append(st.Turns).Append("t)</color>  ");
            }
            return text.ToString();
        }
    }
}
