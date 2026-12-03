using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // One independently addressed immutable authored closure; live form state is cloned by the host.
    public sealed class BattleHeroAssets : ScriptableObject
    {
        public string heroId, label, skin;
        public BattleSkillPresentationAsset model;
        [SerializeField] internal BattleHudPreview.ModelForm[] forms;
        public TextAsset[] graphs;
        public BattleSkillPresentationAsset[] skillAssets;
        public Sprite[] sprites;
    }
}
