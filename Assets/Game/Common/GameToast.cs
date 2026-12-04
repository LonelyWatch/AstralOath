using UnityEngine;

namespace AstralOath.Client.Common
{
    public sealed class GameToast : UIBaseView
    {
        public override string PrefabPath => "common/game-toast";
        public GameText Message => Bindings.Require<GameText>("message");
        public RectTransform Content => Bindings.Require<RectTransform>("content");
        public CanvasGroup Opacity => Bindings.Require<CanvasGroup>("opacity");
        public AudioSource Sound => Bindings.Require<AudioSource>("sound");
        internal ToastLayout Layout => Message.transform.parent.GetComponent<ToastLayout>();

        public static GameToast ForInstance(GameObject root)
        {
            var view = new GameToast();
            view.Attach(root);
            return view;
        }

        public override void Validate()
        {
            _ = Message;
            _ = Content;
            _ = Opacity;
            _ = Sound;
        }
    }
}
