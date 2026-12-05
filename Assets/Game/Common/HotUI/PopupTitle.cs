namespace AstralOath.Client.Common
{
    public sealed class PopupTitle : UIBaseView
    {
        public override string PrefabPath => "common/popup-title";
        public PopupTitle() { }
        public PopupTitle(BindingMap map) => BindTo(map.gameObject);
        public override void Validate() => Bindings.Require<GameText>("title");
    }
}
