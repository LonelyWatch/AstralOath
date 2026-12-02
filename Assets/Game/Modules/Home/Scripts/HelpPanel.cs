using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class HelpPanel : UIPanelBase
    {
        public const string Address = "home/help";
        public override string PrefabPath => Address;
        internal BindingMap Map => Bindings;

        public override void Validate()
        {
            foreach (var key in new[] { "close", "surface", "previous", "next" }) Bindings.Require<GameButton>(key);
            foreach (var key in new[] { "close", "surface" }) Bindings.Require<GameButton>(key).KeepBrightnessOnPress = true;
            foreach (var key in new[] { "title", "pageTitle", "description", "pageNumber" }) Bindings.Require<GameText>(key);
            foreach (var key in new[] { "bodyScroll", "groupScroll", "categoryScroll" }) Bindings.Require<ScrollRect>(key);
            foreach (var key in new[] { "groupTemplate", "categoryTemplate" }) Bindings.Require<BindingMap>(key);
            Bindings.Require<Image>("picture");
            Bindings.Require<RectTransform>("menuTemplate");
        }
    }
}
