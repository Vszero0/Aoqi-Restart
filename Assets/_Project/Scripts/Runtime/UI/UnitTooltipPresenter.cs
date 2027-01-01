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
        Snapshot<int> shownPanel;
        int hp, maxHp, qi, shield, version;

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
            if (changed || shownPanel != unit.LivePanel)
            {
                current = unit;
                shownPanel = unit.LivePanel;
                Describe(unit);
            }
            if (changed || hp != unit.Hp || maxHp != unit.MaxHp || qi != unit.Qi || shield != unit.Shield || version != unit.StatusVersion)
            {
                hp = unit.Hp;
                maxHp = unit.MaxHp;
                qi = unit.Qi;
                shield = unit.Shield;
                version = unit.StatusVersion;
                view.UpdateVitals(hp, maxHp, qi, shield,
                    $"生命 <color=#82F69A>{hp}/{maxHp}</color>  护盾 <color=#70DEFF>{shield}</color>  气势 <color=#FFDB68>{qi}/100</color>",
                    Effects(unit));
            }
            view.Position(pointer, unit.Team == Side.A);
        }

        void Describe(UnitActorView unit)
        {
            var model = unit.Template;
            var panel = unit.LivePanel;
            string side = unit.Team == Side.A ? "<color=#70DEFF>我方</color>" : "<color=#FF9874>敌方</color>";
            string tags = $"{model.Role}   {model.Faction}   {side}";
            string stats = $"物攻 {panel[(int)Stat.PAtk]}   魔攻 {panel[(int)Stat.MAtk]}   超攻 {panel[(int)Stat.SAtk]}\n" +
                           $"物防 {panel[(int)Stat.PDef]}   魔防 {panel[(int)Stat.MDef]}   超防 {panel[(int)Stat.SDef]}\n" +
                           $"速度 {panel[(int)Stat.Speed]}   命中 {panel[(int)Stat.Hit]/100m:0.#}%   闪避 {panel[(int)Stat.Dodge]/100m:0.#}%";
            string SkillLine(string kind, Skill skill) =>
                $"<color=#FFD781>{kind}·{skill.Name}</color>  {skill.LoreDescription}";
            var lines = new StringBuilder();
            if (unit.IsCultivation && Data.ClassicSkillBook.Resolve(model, false).Technique == Technique.UndyingStar)
                lines.Append($"<color=#FFD781>普攻·{unit.NormalSkill.Name}</color>\n<color=#FFD781>被动</color>  {unit.NormalSkill.LoreDescription}");
            else lines.Append(SkillLine("普攻", unit.NormalSkill));
            lines.Append('\n').Append(SkillLine("超杀", unit.SuperSkill));
            if (!unit.IsCultivation)
                foreach (var passive in model.Passives)
                    lines.Append('\n').Append(SkillLine("被动", passive.Skill));
            view.Describe(unit.Portrait, assets.Hud("elem_" + (int)model.Element), assets.Hud("role_" + (int)model.Role),
                model.Name, tags, stats, lines.ToString(), unit.IsCultivation || model.HeroSkill == null ? "" : SkillLine("英雄技", model.HeroSkill.Skill));
        }

        static string Effects(UnitActorView unit)
        {
            if (unit.ActiveStatuses.Count == 0) return "";
            var text = new StringBuilder("状态  ");
            foreach (var st in unit.ActiveStatuses.Values)
            {
                text.Append(StatusMeta.IsNegative(st.Key, st.Value) ? "<color=#FFAC90>" : "<color=#87EFC2>");
                text.Append(BattlePlaybackController.StatusText(st, unit.IsCultivation)).Append("</color>  ");
            }
            return text.ToString();
        }
    }
}
