namespace Aoqi.Data
{
    public enum ChallengeNodeKind { TrialDuel, FormationBreak, GiantBoss, ClaimPet, EvolvePet }

    public sealed class FiveKingChainConfig
    {
        public int SchemaVersion, SmallKingUnitId, EvolvedUnitId, RequiredTrialClears;
        public string TopicId, Title, Category, EvolveRewardName;
        public TrialDuelNodeDef AxiuGet;
        public XiuErTestConfigDef XiuErTest;
    }

    public sealed class TrialDuelNodeDef
    {
        public ChallengeNodeKind Kind;
        public string NodeId, Title, FormationA, FormationB, ClaimFlagId;
        public ChallengeUnitSlotDef[] TrialTeamA, EnemyTeamB;
        public int RewardUnitId, RewardLevel;
    }

    public sealed class XiuErTestConfigDef
    {
        public string EvolveClaimFlagId;
        public FormationTrialStageDef[] Stages;
    }

    public sealed class FormationTrialStageDef
    {
        public ChallengeNodeKind Kind;
        public int TabIndex, OfficialPower, FirstClearGold;
        public string NodeId, Title, FormationKey, FormationName, TeamLabel;
        public bool RequireMatchingPlayerFormation;
        public ChallengeUnitSlotDef[] Enemies;
    }

    public sealed class ChallengeUnitSlotDef
    {
        public int Slot, FlashPos, UnitId, OfficialPetId, Level;
        public string Name;
        public bool IsBoss;
        public int BossHpMultiplierBP = 10000;
    }
}
