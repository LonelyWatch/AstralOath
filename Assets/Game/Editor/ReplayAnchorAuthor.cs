using UnityEditor;

namespace AstralOath.Editor
{
    internal static class ReplayAnchorAuthor
    {
        [MenuItem("Tools/游戏主页/更新回放控制栏锚点")]
        public static void Generate() => ArenaUiBuilder.GenerateReplayBar();
    }
}
