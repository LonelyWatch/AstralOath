using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class DirectoryLineLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] private RectTransform line;
        public RectTransform Line=>line;
        public void Configure(RectTransform value){if(!value||value.parent!=transform)throw new InvalidOperationException("Directory rule must belong to its existing native aspect surface.");line=value;Apply();}
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();public void SetLayoutVertical()=>Apply();
        private void Apply(){if(line&&DirectoryLayout.CanWrite(this))DirectoryLayout.Place(line,(RectTransform)transform,0,.487f,1,.026f);}
    }
}
