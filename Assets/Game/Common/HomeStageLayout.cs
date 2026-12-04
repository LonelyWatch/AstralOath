using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class HomeStageLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] RectTransform portrait,comic,cloud,heart;
        bool applying;
        public void Configure(RectTransform root)
        {
            if(root!=transform)throw new InvalidOperationException("Home artwork must retain its original root.");
            portrait=DirectoryLayout.Role(root,"Charlotte portrait");comic=DirectoryLayout.Role(root,"Lobby comic accents");cloud=DirectoryLayout.Role(root,"Lobby cloud sticker");heart=DirectoryLayout.Role(root,"Lobby heart sticker");
            var fit=portrait.GetComponent<AspectRatioFitter>();if(!fit||fit.aspectMode!=AspectRatioFitter.AspectMode.HeightControlsWidth||fit.aspectRatio!=1)throw new InvalidOperationException("Home portrait native aspect ownership changed.");Apply();
        }
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();public void SetLayoutVertical()=>Apply();
        void Apply()
        {
            if(applying||!portrait||!comic||!cloud||!heart||!DirectoryLayout.CanWrite(this))return;
            var root=(RectTransform)transform;var size=root.rect.size;if(size.x<=0||size.y<=0)return;
            applying=true;try
            {
                // Native HeightControlsWidth remains the sole writer of portrait width.
                // Root owns only its responsive height and center in the original stage.
                portrait.anchorMin=portrait.anchorMax=Vector2.one*.5f;
                portrait.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,size.y*1.10f);
                portrait.anchoredPosition=new Vector2(size.x*.008f,size.y*-.015f);
                DirectoryLayout.Place(comic,root,.126f,.599f,.047f,.128f);
                DirectoryLayout.Place(cloud,root,.222f,.552f,.113f,.232f);
                DirectoryLayout.Place(heart,root,.761f,.472f,.176f,.411f);
            }
            finally{applying=false;}
        }
    }
}
