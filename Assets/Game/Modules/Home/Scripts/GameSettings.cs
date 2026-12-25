using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class GameSettings : UIPanelBase
    {
        public const string Address = "home/settings";
        public override string PrefabPath => Address;
        internal T At<T>(string key) where T : Object => Bindings.Require<T>(key);
        internal static readonly string[] Sections = { "volume", "display", "language", "account" };
        internal static readonly string[] Channels = { "master", "music", "battle", "ui", "voice" };

        public override void Validate()
        {
            _ = At<GameButton>("back");
            foreach (var id in Sections)
            {
                _ = At<GameButton>(id + ".tab");
                _ = At<RectTransform>(id + ".page");
                _ = At<Image>(id + ".selected");
                _ = At<Image>(id + ".icon");
            }
            foreach (var id in Channels)
            {
                _ = At<Slider>(id);
                _ = At<GameText>(id + ".percent");
                _ = At<GameButton>(id + ".mute");
                _ = At<Image>(id + ".silent");
                _ = At<Image>(id + ".sound");
            }
            foreach (var key in new[] { "click.on", "click.off", "fullscreen.on", "fullscreen.off", "fps.60", "fps.120" })
            {
                _ = At<GameButton>(key);
                _ = At<Image>(key + ".selected");
                _ = At<GameText>(key + ".text");
            }
            foreach (var key in new[] { "interface", "dubbing", "name", "version" })
                _ = At<GameText>(key + ".value");
        }
    }
}
