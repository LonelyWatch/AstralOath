using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class OwnedBadgeLayout : UIBehaviour,ILayoutSelfController
    {
        public enum Placement { None, Equipment, RosterEquipment, RosterArtifact, BagArtifact, Skill, ArtifactCard, ArtifactDetail, ArtifactArt }
        [SerializeField] private Placement placement;
        private bool applying;
        private DrivenRectTransformTracker tracker;
        public void Configure(Placement value){placement=value;Apply();}
        public void SetLayoutHorizontal()=>Apply();
        public void SetLayoutVertical()=>Apply();
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnDisable(){tracker.Clear();base.OnDisable();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        // 无参数，返回 void。根据挂载位置和父容器尺寸，计算通用强化角标的中心及大小。
        private void Apply()
        {
            if(applying||placement==Placement.None||!gameObject.scene.IsValid())return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            var target=(RectTransform)transform;var parent=target.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0)return;
            applying=true;try
            {
                Vector2 design,center,size;
                // Named source surfaces retain their distinct attachment points.
                // Badge ink still belongs to the existing AuthoredHeightLayout.
                switch(placement)
                {
                    case Placement.Equipment:design=new Vector2(98,99);center=new Vector2(90.96f,87.96f);size=new Vector2(31,30);break;
                    case Placement.RosterEquipment:design=new Vector2(98,99);center=new Vector2(90.5f,88);size=new Vector2(31,30);break;
                    // The hexagon's upper-right shoulder sits below the tip of the emblem.
                    case Placement.RosterArtifact:design=new Vector2(123,137);center=new Vector2(106.5f,103);size=new Vector2(31,30);break;
                    case Placement.BagArtifact:design=new Vector2(123,137);center=new Vector2(93.851f,121.589f);size=new Vector2(31,30);break;
                    case Placement.Skill:design=new Vector2(80,80);center=new Vector2(68.08f,71.44f);size=new Vector2(32.96f,26.08f);break;
                    case Placement.ArtifactCard:
                        // 双列背包让角标落在徽章右肩。材料、换装和缩略三列保持预制体原始尺寸。
                        if (parent.TryGetComponent<ArtifactCardLayout>(out var card) && card.FullBag)
                        {
                            design=new Vector2(384,145);center=new Vector2(107.5f,117);size=new Vector2(58,34);
                        }
                        else
                        {
                            design=new Vector2(537,202.5f);center=new Vector2(149.5545f,177.9975f);size=new Vector2(62.829f,35.64f);
                        }
                        break;
                    case Placement.ArtifactDetail:design=new Vector2(1000,1000);center=new Vector2(172,987);size=new Vector2(201,77);break;
                    default:design=new Vector2(1000,1000);center=new Vector2(227.5f,977);size=new Vector2(141,60);break;
                }
                Vector2 unit=new Vector2(parent.rect.width/design.x,parent.rect.height/design.y);size=Vector2.Scale(size,unit);center=parent.rect.min+Vector2.Scale(center,unit);
                tracker.Clear();tracker.Add(this,target,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
                target.anchorMin=target.anchorMax=Vector2.one*.5f;target.sizeDelta=size;target.anchoredPosition=center-parent.rect.center+Vector2.Scale(target.pivot-Vector2.one*.5f,size);
                GetComponent<AuthoredHeightLayout>()?.SetLayoutVertical();
            }finally{applying=false;}
        }
    }
}
