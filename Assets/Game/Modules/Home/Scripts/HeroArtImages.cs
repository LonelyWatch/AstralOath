using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    // Each display owns the request for its current use. Inactive and clipped rows retain
    // only the lightweight description so they can resume after a scroll or page switch.
    public sealed class HeroArtImages
    {
        sealed class Slot
        {
            internal Image image;
            internal Sprite value;
            internal RectTransform viewport;
            internal CharacterArtBinding<Sprite> binding;
            internal string key;
            internal Func<CharacterArtBinding<Sprite>, BindingScope, Task<Sprite>> acquire;
            internal Action<Image> layout;
            internal bool active, dirty, pooledCard;
        }
        readonly CharacterUiArt art;
        readonly BindingScope owner;
        readonly Dictionary<Image, Slot> slots = new Dictionary<Image, Slot>();
        readonly List<Image> removed = new List<Image>();
        readonly Vector3[] corners = new Vector3[4];

        public HeroArtImages(CharacterUiArt art, BindingScope owner)
        {
            this.art = art ?? throw new ArgumentNullException(nameof(art));
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            Canvas.willRenderCanvases += Refresh;
            owner.Add(() => { Canvas.willRenderCanvases -= Refresh; slots.Clear(); });
        }

        public void Thumb(Image image, string id) => Set(image,id == null ? null : "thumb/" + id,
            async (binding,scope) =>
            {
                var lease = await art.AcquireThumbnailsAsync(new[]{ id },scope);
                lease.BeforeRelease(() => { if (binding.IsCurrent(scope)) binding.Clear(); });
                return lease.Get(id);
            },null);

        public void Sprite(Image image, string id, CharacterSpriteUse use, Action<Image> layout = null) =>
            SetSprite(image, id, use, layout, false);

        internal void RosterPortrait(Image image, string id, Action<Image> layout) =>
            SetSprite(image, id, CharacterSpriteUse.Card, layout, true);

        private void SetSprite(Image image, string id, CharacterSpriteUse use, Action<Image> layout, bool pooledCard) =>
            Set(image,id == null ? null : use + "/" + id,
                (binding,scope) => BindSprite(binding,scope,art.AcquireSpriteAsync(id,use,scope)),layout,
                pooledCard);

        public void Skill(Image image,string hero,string skill) => Set(image,skill == null ? null : hero + "/" + skill,
            (binding,scope) => BindSprite(binding,scope,art.AcquireSkillIconAsync(hero,skill,scope)),null);

        static async Task<Sprite> BindSprite(CharacterArtBinding<Sprite> binding, BindingScope request, Task<CharacterArtLease<Sprite>> pending)
        {
            var lease = await pending;
            lease.BeforeRelease(() => { if (binding.IsCurrent(request)) binding.Clear(); });
            return lease.Value;
        }

        public void Clear(Image image)
        {
            if (!slots.TryGetValue(image,out var slot)) return;
            slots.Remove(image);
            slot.binding.Dispose();
        }

        void Set(Image image,string key,Func<CharacterArtBinding<Sprite>,BindingScope,Task<Sprite>> acquire,
            Action<Image> layout, bool pooledCard = false)
        {
            if (key == null) { Clear(image); image.sprite=null; image.enabled=false; return; }
            if (!slots.TryGetValue(image,out var slot))
            {
                var scroll = image.GetComponentInParent<ScrollRect>(true);
                slot = new Slot { image=image, viewport=scroll ? scroll.viewport : null };
                slot.binding = new CharacterArtBinding<Sprite>(owner,value =>
                {
                    slot.value=value;
                    if (!image) return;
                    image.sprite=value;
                    image.enabled=value;
                    if (value) slot.layout?.Invoke(image);
                },Debug.LogException);
                slots.Add(image,slot);
            }
            if (slot.key != key)
            {
                slot.binding.Clear();
                image.sprite=null;
                image.enabled=false;
                slot.dirty=true;
            }
            else if (slot.active && slot.value && image.sprite != slot.value)
            {
                image.sprite=slot.value;
                image.enabled=true;
                layout?.Invoke(image);
            }
            slot.layout=layout;
            slot.key=key;
            slot.acquire=acquire;
            slot.pooledCard=pooledCard;
            // GridLayoutGroup positions all freshly instantiated tiles during the canvas pass.
            if (!slot.viewport) Paint(slot);
        }

        void Refresh()
        {
            foreach (var pair in slots)
            {
                if (!pair.Key) removed.Add(pair.Key);
                else if (pair.Value.dirty || pair.Value.active != Visible(pair.Value)) Paint(pair.Value);
            }
            foreach (var image in removed) Clear(image);
            removed.Clear();
        }

        bool Visible(Slot slot)
        {
            // The roster binder already limits card slots to the viewport plus a few rows.
            // Keep their leases until recycling, including the inactive row just above the mask.
            if (slot.pooledCard && slot.viewport) return slot.viewport.gameObject.activeInHierarchy;
            if (!slot.image.gameObject.activeInHierarchy) return false;
            if (!slot.viewport) return true;
            slot.image.rectTransform.GetWorldCorners(corners);
            var low=slot.viewport.InverseTransformPoint(corners[0]);
            var high=slot.viewport.InverseTransformPoint(corners[2]);
            return slot.viewport.rect.Overlaps(Rect.MinMaxRect(low.x,low.y,high.x,high.y),true);
        }

        void Paint(Slot slot)
        {
            slot.dirty=false;
            slot.active=Visible(slot);
            if (slot.active) _=slot.binding.BindAsync(slot.key,scope => slot.acquire(slot.binding,scope));
            else slot.binding.Clear();
        }
    }
}
