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
        public int RoundLimitOverride;
        public bool SurviveWinOnRoundLimit;
        public ChallengeUnitSlotDef[] Enemies;
    }

    public sealed class ChallengeUnitSlotDef
    {
        public int Slot, FlashPos, UnitId, OfficialPetId, Level;
        public string Name;
        public bool IsBoss;
        public int BossHpMultiplierBP = 10000;
        public int BossAttackMultiplierBP = 10000;
    }

    public sealed class LifeKingTruthBossDef
    {
        public int TruthId, PowerGain;
        public FormationTrialStageDef Stage;
    }

    public sealed class LifeKingChainConfig
    {
        public int SchemaVersion, SmallKingUnitId, ShieldUnitId, FistUnitId, TotalComprehendPower, DailyDuelPowerGain, Truth1PowerGain;
        public string TopicId, Title, EvolveClaimFlagId, SeenBeginMovieFlagId;
        public FormationTrialStageDef DailyDuel;
        public FormationTrialStageDef[] Truth1Stages;
        public LifeKingTruthBossDef[] TruthBosses;
    }
}
