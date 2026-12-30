using Aoqi.Core;

namespace Aoqi.Runtime
{
    internal enum BattleMode { Standard, CustomSandbox, Replay, Campaign, PetTrial }
    internal enum BattleFlowState { FormationSetup, Loading, InBattle, Settlement }

    internal sealed class BattleLaunchConfig
    {
        internal BattleMode Mode;
        internal int PresetIndex, FormationA, FormationB;
        internal readonly int[] TeamA = new int[5], TeamB = new int[5];
        internal uint Seed = 2013;
        internal bool EnableDebugTools = true;
    }

    internal sealed class BattleResultSummary
    {
        internal Winner Winner;
        internal EndReason EndReason;
        internal int Rounds, TeamAAlive, TeamATotal, TeamBAlive, TeamBTotal;
        internal long TeamATotalDamage, TeamBTotalDamage;
        internal string MvpUnitName, PresetName;
        internal int MvpTemplateId;
        internal Side MvpSide;
        internal long MvpDamage;
        internal uint Seed;
    }
}
