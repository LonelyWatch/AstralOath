using System;

namespace AstralOath.Editor
{
    // Narrow refreshes preserve existing page identities and unrelated local edits.
    public static class UiRevisionAuthor
    {
        public static void RefreshDecemberFixes()
        {
            CommonAtlases.SynchronizeFolders();
            GmIconAuthor.RefreshRows();
            ArenaUiBuilder.RefreshTowerRankArtwork();
            Type.GetType("AstralOath.Client.BattleScene.Editor.SummonBattlePreviewBuilder, AstralOath.Client.BattleScene.Editor", true)
                .GetMethod("Generate").Invoke(null, null);
            ArenaUiBuilder.GenerateSummonSkillLoops();
        }
    }
}
