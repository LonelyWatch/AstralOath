using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    internal static class ArenaArt
    {
        internal static Task BindPortrait(CharacterArtBinding<Sprite> binding, CharacterUiArt art, string id, bool card)
        {
            return binding.BindAsync(id, async request =>
            {
                void Unbind()
                {
                    if (binding.IsCurrent(request)) binding.Clear();
                }

                if (card)
                {
                    var lease = await art.AcquireSpriteAsync(id, CharacterSpriteUse.Card, request);
                    lease.BeforeRelease(Unbind);
                    return lease.Value;
                }
                var faces = await art.AcquireThumbnailsAsync(new[] { id }, request);
                faces.BeforeRelease(Unbind);
                return faces.Get(id);
            });
        }

        internal static void SetAvatar(BindingMap view, ArenaPlayer player, bool owner)
        {
            var portrait = view.Require<Image>("portrait");
            portrait.enabled = player != null && portrait.sprite;
            view.Require<Image>("owner").gameObject.SetActive(owner);
        }

        internal static void SetText(GameText text, string value)
        {
            text.richText = false;
            text.text = value ?? string.Empty;
        }
    }
}
