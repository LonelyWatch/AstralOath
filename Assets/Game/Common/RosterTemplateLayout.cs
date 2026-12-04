using UnityEngine;
using UnityEngine.EventSystems;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class RosterTemplateLayout : UIBehaviour
    {
        [SerializeField] private RectTransform template;
        private bool applying;
        public void Configure(RectTransform value)
        {
            if(!value||value.parent!=transform||value.gameObject.activeSelf)
                throw new System.InvalidOperationException("Roster staging must reference its own inactive template.");
            template=value;EnsureLayout();
        }
        protected override void OnEnable(){base.OnEnable();EnsureLayout();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();EnsureLayout();}
        public void EnsureLayout()
        {
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            if(applying||!template||!gameObject.scene.IsValid()||template.gameObject.activeSelf)return;
            var owner=(RectTransform)transform;if(owner.rect.width<=0||owner.rect.height<=0)return;
            if(template.parent!=owner)throw new System.InvalidOperationException("Roster template left its staging owner.");
            // Preserve the inactive staging cache formerly expressed as fullfill+CardSize.
            // This owner remains on the parent; live clones retain the focused-list layout.
            applying=true;try
            {
                template.anchorMin=template.anchorMax=Vector2.one*.5f;
                template.sizeDelta=owner.rect.size+FocusedRosterScroll.CardSize;
                template.anchoredPosition=Vector2.zero;
            }
            finally{applying=false;}
        }
    }
}
