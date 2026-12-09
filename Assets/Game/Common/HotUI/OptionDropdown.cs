namespace AstralOath.Client.Common
{
    public sealed class OptionDropdown : UIBaseView
    {
        public override string PrefabPath => "";
        public OptionDropdown(BindingMap map) => BindTo(map.gameObject);
        internal BindingMap Template => Bindings.Require<BindingMap>("popup");
        public override void Validate()
        {
            var popup = Template;
            _ = popup.Require<GameButton>("dismiss");
            _ = popup.Require<UnityEngine.UI.ScrollRect>("list");
            _ = popup.Require<GameButton>("option");
        }
    }
}
