using System;
using UnityEngine;

namespace AstralOath.Client.Common
{
    // Consumer frames only. PlayerAvatarLayout and AuthoredHeightLayout retain
    // ownership of the original artwork, aspect and uniform126-height scale.
    public static class AvatarFrames
    {
        public static void Directory(RectTransform avatar)
        {
            var parent=avatar.parent as RectTransform;
            // The real Directory template is H0; its native LayoutElement supplies181
            // only on live rows. Keep that zero axis, never infer a design height.
            if(!parent||parent.rect.width<=0||parent.rect.height<0)return;
            Frame(avatar,.012f,.30f,.075f,.54f);
            // An inactive H0 template can already have its saved final frame.
            // Reprojection then changes no dimensions, so Unity emits no native
            // callbacks. Explicitly hand off to the same original controllers;
            // do not leave their unrelated126x126 source artwork cache visible.
            avatar.GetComponent<PlayerAvatarLayout>().SetLayoutHorizontal();
            avatar.GetComponent<AuthoredHeightLayout>().SetLayoutHorizontal();
        }
        public static void ArtifactWearer(RectTransform avatar)
        {
            var parent=avatar.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0)return;
            Frame(avatar,-.016f,.534f,.130f,.348f);
        }
        public static void Penguin(RectTransform avatar)
        {
            var parent=avatar.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0)return;
            // Keep the original tiny bottom inset's float boundary from the
            // authored .009/.982 interval, before native local-edge subtraction.
            Frame(avatar,.009f,.009f,.982f,.982f,(float)(1d-.009f-.982f));
        }
        static void Frame(RectTransform rect,float left,float top,float width,float height,float? bottom=null)
        {
            var parent=(RectTransform)rect.parent;var bounds=parent.rect;
            var lower=new Vector2(left,1f-top-height);var upper=new Vector2(left+width,1f-top);
            if(bottom.HasValue)lower.y=bottom.Value;
            // RectTransform's original frame is formed in the actual parent's
            // local rectangle. Retain its min-origin edge operations; multiplying
            // the normalized span first changes native126 ratios by one float bit.
            Vector2 lowerEdge=bounds.min+Vector2.Scale(bounds.size,lower),upperEdge=bounds.min+Vector2.Scale(bounds.size,upper);
            Vector2 anchor=Vector2.one*.5f,size=upperEdge-lowerEdge;
            Vector2 position=lowerEdge+Vector2.Scale(size,rect.pivot)-(bounds.min+Vector2.Scale(bounds.size,anchor));
            // In particular, do not initialize an unchanged hidden wearer's AHL cache.
            if(rect.anchorMin.Equals(anchor)&&rect.anchorMax.Equals(anchor)&&rect.sizeDelta.Equals(size)&&rect.anchoredPosition.Equals(position))return;
            rect.anchorMin=rect.anchorMax=anchor;rect.sizeDelta=size;rect.anchoredPosition=position;
        }
    }
}
