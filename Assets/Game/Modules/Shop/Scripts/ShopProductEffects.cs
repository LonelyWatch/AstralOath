using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Shop
{
    // The fixed gold highlights belong to the illustration. Tiny glints and drifting
    // specks move independently of the navigation animation and never intercept input.
    internal static class ShopProductEffects
    {
        internal static void Bind(BindingScope owner,BindingMap map)
        {
            var root=map.Require<RectTransform>("productLight");
            var sparks=root.GetComponentsInChildren<Image>(true);
            float offset=Mathf.Repeat(root.GetInstanceID()*.037f,1f);
            int frame=-1;
            void Draw()
            {
                if(!root||!root.gameObject.activeInHierarchy||frame==Time.frameCount)return;
                frame=Time.frameCount;
                float time=Time.unscaledTime;
                float radius=.5f*Mathf.Min(root.rect.width,root.rect.height);
                for(int i=0;i<sparks.Length;i++)
                {
                    var image=sparks[i];
                    bool star=i<2;
                    float turn=time/(star?2.08f:1.64f+i*.107f)+offset+i*.381966f;
                    float phase=Mathf.Repeat(turn,1f);
                    float glow=Mathf.Sin(Mathf.PI*phase);
                    float angle=(Mathf.Floor(turn)*.41f+i*.618034f+offset)*2f*Mathf.PI;
                    float distance=star?.74f:1.04f+.26f*phase;
                    var point=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*distance;
                    if(!star)point.y+=(phase-.5f)*.25f;
                    float size=star?.38f:.20f;
                    image.rectTransform.anchoredPosition=point*radius;
                    image.rectTransform.sizeDelta=Vector2.one*(radius*size*(.5f+.5f*glow));
                    image.canvasRenderer.SetAlpha(star?.92f*Mathf.Pow(glow,5f):.54f*glow*glow);
                }
            }
            root.gameObject.SetActive(true);
            Canvas.willRenderCanvases+=Draw;
            owner.Add(()=>
            {
                Canvas.willRenderCanvases-=Draw;
                if(root)root.gameObject.SetActive(false);
            });
            Draw();
        }
    }
}
