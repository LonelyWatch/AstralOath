using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class HeroChoiceLayout : UIBehaviour,ILayoutSelfController
    {
        public enum Kind { None,Equipment,Potion }
        [SerializeField] private Kind kind;
        [SerializeField] private RectTransform member;
        private bool applying;
        public Kind Style=>kind;
        public RectTransform Member=>member;
        public void Configure(Kind value,RectTransform child){kind=value;member=child;Arrange();}
        public void SetLayoutHorizontal()=>Arrange();
        public void SetLayoutVertical()=>Arrange();
        protected override void OnEnable(){base.OnEnable();Arrange();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Arrange();}
        public void Arrange()
        {
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            if(applying||kind==Kind.None||!member||member.parent!=transform||!transform.parent)return;applying=true;
            try
            {
                var root=(RectTransform)transform;
                // Saved templates live beside the page. Actual clones belong to the existing
                // Vertical/GridLayoutGroup; that group exclusively owns their root dimensions.
                var parentLayout=root.parent.GetComponent<LayoutGroup>();
                if(!parentLayout)
                {
                    if(kind==Kind.Equipment)HeroOwnLayout.Region(root,0,0,.90f,.08f,new Vector2(0,54));
                    else HeroOwnLayout.Region(root,0,0,.12f,.20f);
                }
                else if(kind==Kind.Equipment)
                {
                    // The real target-list VLG deliberately uses the template's0x54
                    // sizeDelta as its input, rather than the separate page prototype's
                    // proportional110-high authoring rectangle. Preserve that contract.
                    root.sizeDelta=new Vector2(0,54);
                }
                if(kind==Kind.Equipment)HeroOwnLayout.Region(member,.03f,.04f,.94f,.92f);
                else
                {
                    HeroOwnLayout.Region(member,.065f,.06f,.87f,.87f);
                    // A fixed saved frame need not emit a dimensions callback when first
                    // cloned inactive. Hand its actual height to the existing native scaler.
                    member.GetComponent<AuthoredHeightLayout>()?.SetLayoutVertical();
                }
            }
            finally{applying=false;}
        }
    }
}
