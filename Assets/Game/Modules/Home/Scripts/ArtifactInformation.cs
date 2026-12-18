using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class ArtifactInformation : UIPanelBase
    {
        public const string Address = "home/artifact-information";
        public override string PrefabPath => Address;
        internal BindingMap Map => Bindings;
        // Keep the two cards centred as one group. Gallery and other catalog
        // entries retain their original fullscreen / single-card placement.
        internal void ShowMaximum(bool visible)
        {
            var main = (RectTransform)Bindings.Require<GameText>("name").transform.parent;
            var side = Bindings.Require<RectTransform>("maxPanel");
            side.gameObject.SetActive(visible);
            const float gap = 9f;
            main.anchoredPosition = new Vector2(visible ? -(side.rect.width + gap) * .5f : 0f, 65f);
            side.anchoredPosition = new Vector2((main.rect.width + gap) * .5f,
                main.anchoredPosition.y + (main.rect.height - side.rect.height) * .5f - 5f);
        }

        public void OrientPainting(bool rotated) => LayoutPainting(Bindings,rotated);

        // The gallery is a responsive page; only the source pixel margin uses screen height.
        // The View owns presentation geometry, while the Binder keeps rotation and gesture state.
        public static void LayoutPainting(BindingMap map,bool rotated)
        {
            var painting=(RectTransform)map.Require<GameObject>("painting").transform;
            var size=painting.rect.size;
            if (size.x<=0 || size.y<=0) return;
            var page=map.Require<RectTransform>("paintingPage");
            page.anchorMin=page.anchorMax=page.pivot=Vector2.one*.5f;
            page.sizeDelta=rotated ? new Vector2(size.y,size.x) : size;
            page.anchoredPosition=Vector2.zero;
            page.localEulerAngles=new Vector3(0,0,rotated ? 90 : 0);
            float width=rotated ? .82f : .96f;
            Bounds(map.Require<Image>("paintingArt").rectTransform,new Vector2((1-width)*.5f,.022f),new Vector2((1+width)*.5f,.978f),Vector2.zero,Vector2.one);
            float span=size.y/Mathf.Max(1f,size.x)/1200f;
            var rotate=(RectTransform)map.Require<GameButton>("rotate").transform;
            var hint=map.Require<RectTransform>("gesturePanel");
            Area(rotate,rotated ? new Rect(.702f,1-371*span,.203f,87*span) : new Rect(.5f+236*span,.705f,244*span,.067f));
            Area(hint,rotated ? new Rect(.0875f,1-270*span,.8175f,216*span) : new Rect(.5f-456*span,.7925f,938*span,.179f));
            Area(map.Require<RectTransform>("galleryShadow"),rotated ? new Rect(-.16f,.75f,1.32f,.38f) : new Rect(.24f,.53f,.52f,.59f));
            Authored(Find(page,"Gallery header"),0,0,1,.09f,new Vector2(0,1),Vector2.one);
            Authored(Find(painting,"Original gallery backdrop"),-.114f,-.072f,1.15f,1.32f,Vector2.zero,Vector2.one);
            Authored(Find(rotate,"Rotate icon"),.08f,.18f,.22f,.64f,new Vector2(0,.5f),new Vector2(0,.5f));
            Authored(map.Require<GameText>("rotateLabel").rectTransform,.30f,0,.67f,1,new Vector2(1,0),Vector2.one);
            Authored(Find(hint,"Information"),.474f,.129f,.052f,.171f,Vector2.one*.5f,Vector2.one*.5f);
            Authored(map.Require<GameText>("gestureHelp").rectTransform,.04f,.286f,.92f,.62f,Vector2.one*.5f,Vector2.one*.5f);
        }
        static RectTransform Find(Transform parent,string source) => (RectTransform)parent.Find(NodeLabel.Format(source));
        static void Area(RectTransform target,Rect area) => Bounds(target,new Vector2(area.xMin,1-area.yMax),new Vector2(area.xMax,1-area.yMin),Vector2.one*.5f,Vector2.one*.5f);
        static void Authored(RectTransform target,float x,float y,float width,float height,Vector2 min,Vector2 max) => Bounds(target,new Vector2(x,1-y-height),new Vector2(x+width,1-y),min,max);
        static void Bounds(RectTransform target,Vector2 sourceMin,Vector2 sourceMax,Vector2 min,Vector2 max)
        {
            var parent=(RectTransform)target.parent;var size=parent.rect.size;
            var originalReference=sourceMin+Vector2.Scale(sourceMax-sourceMin,target.pivot);
            var anchorReference=min+Vector2.Scale(max-min,target.pivot);
            target.anchorMin=min;target.anchorMax=max;
            target.anchoredPosition=Vector2.Scale(originalReference-anchorReference,size);
            target.sizeDelta=Vector2.Scale(sourceMax-sourceMin-(max-min),size);
        }

        public override void Validate()
        {
            Bindings.Require<GameButton>("close");
            Bindings.Require<GameObject>("painting");
            Bindings.Require<Image>("card");
            Bindings.Require<RectTransform>("maxPanel");
        }
    }
}
