using UnityEngine;

namespace AstralOath.Client.Common
{
    // Only the two responsive main-stat consumer profiles. Their original row
    // HLayout and columns retain ownership of text, icons and preferred heights.
    public static class StatRowFrames
    {
        public static void Comparison(RectTransform row)=>Place(row,.099f,.315f,.966f,.069f);
        public static void Inventory(RectTransform row)=>Place(row,.119f,.32f,.119f+.757f,.075f);

        static void Place(RectTransform row,float left,float top,float right,float height)
        {
            if(!row)throw new System.ArgumentNullException(nameof(row));
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(row))return;
#endif
            var parent=row.parent as RectTransform;
            if(!parent||parent.rect.width<=0||parent.rect.height<=0)return;
            var bounds=parent.rect;var lower=new Vector2(left,1f-top-height);var upper=new Vector2(right,1f-top);
            Vector2 lowerEdge=bounds.min+Vector2.Scale(bounds.size,lower),upperEdge=bounds.min+Vector2.Scale(bounds.size,upper);
            Vector2 size=upperEdge-lowerEdge,anchor=Vector2.one*.5f;
            Vector2 position=lowerEdge+Vector2.Scale(size,row.pivot)-(bounds.min+Vector2.Scale(bounds.size,anchor));
            if(row.anchorMin.Equals(anchor)&&row.anchorMax.Equals(anchor)&&row.sizeDelta.Equals(size)&&row.anchoredPosition.Equals(position))return;
            row.anchorMin=row.anchorMax=anchor;row.sizeDelta=size;row.anchoredPosition=position;
        }
    }
}
