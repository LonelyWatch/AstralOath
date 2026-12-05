namespace AstralOath.Editor
{
    public static class CommerceRootBuild
    {
        public static void Generate()
        {
            QuantityUiBuilder.Generate();
            ChatNoticeBuilder.Generate();
            HeaderBuyBuilder.Upgrade();
        }
        public static void GeneratePages()
        {
            Generate();
            CommerceUiBuilder.GenerateDialogs();
            ShopUiAuthor.Generate();
            EnhanceQuantity.Generate();
        }
        public static void GenerateVisual()
        {
            GeneratePages();
            ShopMotionAuthor.Generate();
        }
        public static void GenerateTask()
        {
            GeneratePages();
            ShopMotionAuthor.Generate();
            BattleFrenzyGen.Generate();
            LinkFrenzy();
            ArenaUiBuilder.ConfigureTaskAssets();
        }
        public static void LinkFrenzy()
        {
            var asset=NameAssetDb.LoadAssetAtPath<UnityEngine.ScriptableObject>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            var data=new UnityEditor.SerializedObject(asset);
            data.FindProperty("frenzyPrefab").objectReferenceValue=NameAssetDb.LoadAssetAtPath<UnityEngine.GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab");
            data.ApplyModifiedPropertiesWithoutUndo();
            UnityEditor.EditorUtility.SetDirty(asset);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(asset);
        }
    }
}
