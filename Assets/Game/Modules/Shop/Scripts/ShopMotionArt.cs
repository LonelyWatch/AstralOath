using UnityEngine;

namespace AstralOath.Client.Shop
{
    // Borrowed immutable source references. The page's asset scope owns their handles.
    public sealed class ShopMotionArt : ScriptableObject
    {
        public const string Address = "shop/motion";
        public TextAsset skeleton, atlas;
        public Texture2D page;
        public Material composite;
        public string pageName, animationName = "animation";
        public Rect bounds;
    }
}
