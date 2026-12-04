using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    // Responsive page roles. Fractions below describe semantic regions of their actual parent;
    // the saved Rects and all native writers use standard anchors and concrete pixel insets.
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class HeroOwnLayout : UIBehaviour,ILayoutGroup
    {
        public enum Role { Resources,Browser,PickerTitle,Status,List,Close,Retry,RetryCaption,
            PaintTitle,GestureIcon,Gestures,PaintHeader,Painting,RotateGlyph,GestureHelp,
            DescriptionViewport,Description,Dialog,DismissHint,Portrait,LeftShade,HeaderGlow,
            FootShade,PotionHint,LightOffering,BloomOffering,GrowthCard }
        [SerializeField] private RectTransform[] roles=Array.Empty<RectTransform>();
        [SerializeField] private HeroChoiceLayout equipmentChoice,potionChoice;
        private bool applying;
        private int portraitMode;
        private int browserMode;
        private bool paintingPlaced;
        private Vector2 paintingOrigin;
        public IReadOnlyList<RectTransform> Roles=>roles;
        public HeroChoiceLayout EquipmentChoice=>equipmentChoice;
        public HeroChoiceLayout PotionChoice=>potionChoice;
        public void Configure(RectTransform[] values,HeroChoiceLayout equipment,HeroChoiceLayout potion)
        {if(values==null||values.Length!=27)throw new ArgumentException("Exactly27 page roles are required.");roles=values;equipmentChoice=equipment;potionChoice=potion;Arrange();}
        public void SetLayoutHorizontal()=>Arrange();
        public void SetLayoutVertical()=>Arrange();
        protected override void OnEnable(){base.OnEnable();Arrange();MarkDirty();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Arrange();MarkDirty();}
        void MarkDirty()
        {
            if(!gameObject.scene.IsValid())return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            if(IsActive())LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
        }
        public void SetPortrait(bool skill){portraitMode=skill?2:1;PortraitFrame(At(Role.Portrait),skill);}
        RectTransform At(Role role)=>roles[(int)role];
        public void Arrange()
        {
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            var root=(RectTransform)transform;if(applying||roles==null||roles.Length!=27||root.rect.width<=0||root.rect.height<=0)return;foreach(var rect in roles)if(!rect)return;applying=true;
            try
            {
                Region(At(Role.Resources),0,0,.01f,.01f);
                // Before a business Binder opens the browser, its original authored surface
                // still follows the actual window. Refresh hands ownership to Bag/Picker;
                // their existing native List writer then retains its precise pixel insets.
                if(browserMode==0)
                {
                    Region(At(Role.Browser),.102f,.197f,.878f,.79f);
                    Region(At(Role.List),.018f,.005f,.646f,.986f);
                }
                else BrowserBounds(At(Role.Browser),browserMode==2);
                Region(At(Role.PickerTitle),.033f,.015f,.85f,.100f);
                Region(At(Role.Status),.02f,.40f,.63f,.095f);
                Region(At(Role.Close),.946f,.022f,.036f,.08f);
                Region(At(Role.Retry),.24f,.51f,.19f,.084f);
                Region(At(Role.RetryCaption),.03f,.04f,.94f,.92f);
                Region(At(Role.PaintTitle),.047f,0,.42f,.091f);
                Region(At(Role.GestureIcon),.495f,.815f,.022f,.042f);
                Region(At(Role.Gestures),.35f,.858f,.30f,.099f);
                Region(At(Role.PaintHeader),0,0,1,.092f);
                PaintingFrame(At(Role.Painting));
                Region(At(Role.RotateGlyph),.06f,.20f,.22f,.60f);
                Region(At(Role.GestureHelp),.316f,.795f,.38f,.176f);
                Region(At(Role.DescriptionViewport),.009f,.716f,.982f,.166f);
                // Native ScrollRect/ContentSizeFitter continue to own content Y and its top pivot.
                Horizontal(At(Role.Description),.029f,.942f);
                // The inactive original ARF has a legitimate zero-width cache. Only its Y is ours.
                Vertical(At(Role.Dialog),.015f,.902f);
                Region(At(Role.DismissHint),.30f,.936f,.40f,.055f);
                if(portraitMode==0)Region(At(Role.Portrait),.245f,.087f,.51f,.91f);
                else PortraitFrame(At(Role.Portrait),portraitMode==2);
                Region(At(Role.LeftShade),(135.997f-745f*.5f)/1280f,(360f-398.89f*.5f)/720f,745f/1280f,398.89f/720f);
                Region(At(Role.HeaderGlow),192f/1280f,-.63f/720f,1368f/1280f,120f/720f);
                Region(At(Role.FootShade),-260f/1280f,1f-188.71f/720f,1800f/1280f,188.71f/720f);
                Region(At(Role.PotionHint),.408f,.947f,.19f,.045f);
                Offering(At(Role.LightOffering),0,1);
                Offering(At(Role.BloomOffering),.09f+.91f*.365f,.91f*.409f);
                Region(At(Role.GrowthCard),0,0,.08f,.16f);
                InitializeGrowthCard(At(Role.GrowthCard));
                if(equipmentChoice)equipmentChoice.Arrange();if(potionChoice)potionChoice.Arrange();
            }
            finally{applying=false;}
        }
        public static float PortraitCentre(bool skill)=>skill?(-.045f+.752f)*.5f:(.012f+.988f)*.5f;
        public static Vector2 PaintingOrigin(RectTransform rect){Projection(rect,.25f,.018f,.50f,.963f,out _,out var position);return position;}
        void PaintingFrame(RectTransform rect)
        {
            Projection(rect,.25f,.018f,.50f,.963f,out var size,out var origin);bool centered=rect.anchorMin.Equals(Vector2.one*.5f)&&rect.anchorMax.Equals(Vector2.one*.5f);
            // Reset/drag own the offset from this responsive frame; repeated native layout
            // passes must not cancel a drag, zoom or90-degree orientation.
            Vector2 offset=centered?rect.anchoredPosition-(paintingPlaced?paintingOrigin:origin):rect.anchoredPosition;
            Point(rect,size,origin+offset);paintingOrigin=origin;paintingPlaced=true;
        }
        public static void PortraitFrame(RectTransform rect,bool skill)
        {
            if(!rect)return;var parent=rect.parent as RectTransform;if(!parent)return;
            // This is the actual RT output region used by the camera framing calculation.
            // Keep its overhang and authored centre; it is not a clipping-exception anchor.
            float left=skill?-.045f:.012f,right=skill?.752f:.988f;
            Stretch(rect,new Vector2(parent.rect.width*left,parent.rect.height*-.03f),new Vector2(parent.rect.width*(right-1),parent.rect.height*.02f));
        }
        public static void BrowserFrame(RectTransform rect,bool picker)
        {
            if(!rect)return;var owner=rect.GetComponentInParent<HeroOwnLayout>();if(owner&&owner.roles.Length==27&&owner.At(Role.Browser)==rect)owner.browserMode=picker?2:1;BrowserBounds(rect,picker);
        }
        static void BrowserBounds(RectTransform rect,bool picker)
        {
            var parent=rect.parent as RectTransform;if(!parent)return;var size=parent.rect.size;
            Stretch(rect,picker?Vector2.Scale(size,new Vector2(.075f,.055f)):Vector2.zero,picker?Vector2.Scale(size,new Vector2(.925f-1,.945f-1)):Vector2.zero);
        }
        static void InitializeGrowthCard(RectTransform card)
        {
            // This is the original inactive template, not the Grid's live clones. A saved
            // point frame can already have its final dimensions at deserialization, so
            // first-frame callbacks are not a reliable handoff to its existing owners.
            var owner=card.GetComponent<EquipmentCardLayout>();var map=card.GetComponent<BindingMap>();if(!owner||!map)return;owner.SetLayoutHorizontal();
            var wearer=(RectTransform)map.Require<BindingMap>("wearer").transform;wearer.GetComponent<PlayerAvatarLayout>()?.SetLayoutHorizontal();wearer.GetComponent<AuthoredHeightLayout>()?.SetLayoutVertical();
            map.Require<BindingMap>("badge").GetComponent<AuthoredHeightLayout>()?.SetLayoutVertical();
            // The separate inactive Penguin is intentionally not prewarmed. Its real
            // factory's SetActive/Display lifecycle owns the first native scale update.
        }
        static void Offering(RectTransform rect,float top,float height)
        {Vertical(rect,(1-440.5f/720f-top)/height,275f/720f/height);}
        // Edge projection preserves the original native RectTransform float operation order,
        // including the explicit zero-width nativeStage and native VLayout zero-width row.
        public static void Region(RectTransform rect,float left,float top,float width,float height,Vector2 extra=default)
        {
            if(!rect||!(rect.parent is RectTransform))return;Projection(rect,left,top,width,height,out var size,out var position);Point(rect,size+extra,position);
        }
        static void Projection(RectTransform rect,float left,float top,float width,float height,out Vector2 size,out Vector2 position)
        {
            var parent=(RectTransform)rect.parent;var bounds=parent.rect;float right=left+width,upper=1-top,bottom=upper-height;
            // Derive the local anchor frame from the actual pivot and two axes. Native
            // parent bounds can expose a rounded xMin independent of size by one ULP;
            // that difference must not spuriously resize an inactive nested avatar.
            var origin=-Vector2.Scale(bounds.size,parent.pivot);var centre=origin+bounds.size*.5f;
            var lower=origin+Vector2.Scale(bounds.size,new Vector2(left,bottom));var upperPoint=origin+Vector2.Scale(bounds.size,new Vector2(right,upper));var span=upperPoint-lower;
            size=span;position=lower+Vector2.Scale(span,rect.pivot)-centre;
        }
        static void Horizontal(RectTransform rect,float left,float width)
        {
            var parent=rect.parent as RectTransform;if(!parent)return;float lo=parent.rect.xMin+parent.rect.width*left,hi=parent.rect.xMin+parent.rect.width*(left+width);var min=rect.anchorMin;var max=rect.anchorMax;var size=rect.sizeDelta;var position=rect.anchoredPosition;
            min.x=max.x=.5f;size.x=hi-lo;position.x=lo+(hi-lo)*rect.pivot.x-parent.rect.center.x;Set(rect,min,max,size,position);
        }
        static void Vertical(RectTransform rect,float top,float height)
        {
            var parent=rect.parent as RectTransform;if(!parent)return;float hi=parent.rect.yMin+parent.rect.height*(1-top),lo=parent.rect.yMin+parent.rect.height*(1-top-height);var min=rect.anchorMin;var max=rect.anchorMax;var size=rect.sizeDelta;var position=rect.anchoredPosition;
            min.y=max.y=.5f;size.y=hi-lo;position.y=lo+(hi-lo)*rect.pivot.y-parent.rect.center.y;Set(rect,min,max,size,position);
        }
        static void Point(RectTransform rect,Vector2 size,Vector2 position)=>Set(rect,Vector2.one*.5f,Vector2.one*.5f,size,position);
        static void Stretch(RectTransform rect,Vector2 lower,Vector2 upper)=>Set(rect,Vector2.zero,Vector2.one,upper-lower,lower+Vector2.Scale(upper-lower,rect.pivot));
        static void Set(RectTransform rect,Vector2 min,Vector2 max,Vector2 size,Vector2 position)
        {
            if(rect.anchorMin.Equals(min)&&rect.anchorMax.Equals(max)&&rect.sizeDelta.Equals(size)&&rect.anchoredPosition.Equals(position))return;
            rect.anchorMin=min;rect.anchorMax=max;rect.sizeDelta=size;rect.anchoredPosition=position;
        }
    }
}
