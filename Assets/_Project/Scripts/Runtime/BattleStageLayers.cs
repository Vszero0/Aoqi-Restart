namespace Aoqi.Runtime
{
    /// <summary>
    /// Flash avatar order: verdicts, skill, bubbles, then attribute effects.
    /// L0 Background (0) -> L1 StageDim (50) -> L2 Units &amp; Grid (60..299) -> L3 Verdicts &amp; SkillVfx (300..399)
    /// -> L4 Floating Feedback (400..499) -> L5 Fullscreen Cutin/Movie (500..599) -> L6 HUD Canvas.
    /// </summary>
    internal static class BattleStageLayers
    {
        internal const int Background = 0;
        internal const int StageDim = 50;
        internal const int GridCell = 60;
        internal const int UnitRowBase = 100;
        internal const int UnitRowStride = 20;
        internal const int ActingUnitOrder = 260;
        internal const int FormationTag = 280;
        internal const int FormationTagText = 281;
        internal const int SkillNameTitle = 300;
        internal const int ElementWord = 302;
        internal const int BlockShield = 304;
        internal const int FeedbackWord = 306;
        internal const int CriticalWord = 308;
        internal const int BoltTrail = 320;
        internal const int BoltCore = 321;
        internal const int BoltHead = 322;
        internal const int SkillVfx = 340;
        internal const int SuperChargeVfx = 345;
        internal const int FeedbackNumber = 421;
        internal const int FeedbackBuff = 430;
        internal const int MultiHitCombo = 450;
        internal const int FullscreenMovie = 520;
    }
}
