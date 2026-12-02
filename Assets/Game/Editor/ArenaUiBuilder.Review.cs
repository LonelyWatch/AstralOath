namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        public static void GenerateResultReview()
        {
            GenerateHeroInteractions();
            GenerateRewardNotice();
            GenerateMail();
            ConfigureCollectors();
        }

        // Rebuild only this review's views; leave scenes and equipment pages intact.
        public static void GenerateReviewViews()
        {
            GenerateMerurinAttendancePresentation();
            GenerateRosterFilterViews();
            GenerateHeroInteractions();
            GenerateHelp();
            GenerateBattleRecords();
            GenerateRewardNotice();
            GenerateMail();
            ConfigureCollectors();
        }
    }
}
