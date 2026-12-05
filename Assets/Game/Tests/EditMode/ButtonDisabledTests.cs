using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ButtonDisabledTests
    {
        [TestCase(Selectable.Transition.None)]
        [TestCase(Selectable.Transition.ColorTint)]
        [TestCase(Selectable.Transition.SpriteSwap)]
        public void BusinessDisableDimsEveryOwnedGraphicAndRestoresAuthoring(Selectable.Transition transition)
        {
            var root=new GameObject("DisableFixture",typeof(RectTransform),typeof(Image),typeof(GameButton));
            try
            {
                var button=root.GetComponent<GameButton>();
                button.targetGraphic=root.GetComponent<Image>(); button.transition=transition;
                var colors=button.colors;colors.fadeDuration=0;button.colors=colors;
                var label=new GameObject("Label",typeof(RectTransform),typeof(GameText)).GetComponent<GameText>();
                label.transform.SetParent(root.transform,false);
                var cost=new GameObject("Cost",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
                cost.transform.SetParent(root.transform,false);
                var icon=new GameObject("Icon",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
                icon.transform.SetParent(root.transform,false);
                Graphic[] graphics={button.targetGraphic,label,cost,icon};
                var authored=new Color(.81f,.64f,.28f,.63f);
                foreach(var graphic in graphics)graphic.color=authored;
                var rendererTint=new Color(.78f,.61f,.45f,.72f);
                foreach(var graphic in new Graphic[]{label,cost,icon})graphic.canvasRenderer.SetColor(rendererTint);
                var before=new Color[graphics.Length];
                for(int i=0;i<graphics.Length;i++)before[i]=graphics[i].canvasRenderer.GetColor();
                Button baseButton=button;
                baseButton.interactable=false;
                for(int i=0;i<graphics.Length;i++)
                {
                    var actual=graphics[i].canvasRenderer.GetColor();
                    Assert.That(actual.r,Is.LessThan(before[i].r*.9f),graphics[i].name+" must dim even with Transition.None.");
                    Assert.That(actual.g,Is.LessThan(before[i].g*.9f));
                    Assert.That(actual.a,Is.EqualTo(before[i].a).Within(.005f),"Availability changes RGB without fading the button.");
                    Assert.That(graphics[i].color,Is.EqualTo(authored),"Never overwrite the author's vertex color.");
                }
                baseButton.interactable=true;
                for(int i=0;i<graphics.Length;i++)
                    Assert.That(graphics[i].canvasRenderer.GetColor(),Is.EqualTo(before[i]),graphics[i].name+" must restore its own renderer tint.");
            }
            finally{Object.DestroyImmediate(root);}
        }

        [Test]
        public void ParentDisableKeepsIndependentSelectableOwnershipAndDimsPassiveDecoration()
        {
            var root=new GameObject("ParentAction",typeof(RectTransform),typeof(Image),typeof(GameButton));
            try
            {
                var parent=root.GetComponent<GameButton>();parent.targetGraphic=root.GetComponent<Image>();
                parent.transition=Selectable.Transition.None;
                var child=new GameObject("ChildAction",typeof(RectTransform),typeof(Image),typeof(GameButton));
                child.transform.SetParent(root.transform,false);
                var nested=child.GetComponent<GameButton>();nested.targetGraphic=child.GetComponent<Image>();
                nested.transition=Selectable.Transition.None;
                var passive=new GameObject("PassiveCard",typeof(RectTransform),typeof(Image),typeof(GameButton));
                passive.transform.SetParent(root.transform,false);
                passive.GetComponent<GameButton>().enabled=false;
                var icon=passive.GetComponent<Image>();
                parent.interactable=false;
                Assert.That(icon.canvasRenderer.GetColor().r,Is.LessThan(.9f));
                Assert.That(nested.image.canvasRenderer.GetColor(),Is.EqualTo(Color.white),"An independent active Selectable owns its own feedback.");
                nested.interactable=false;
                var nestedTint=nested.image.canvasRenderer.GetColor();
                parent.interactable=true;parent.interactable=false;
                Assert.That(nested.image.canvasRenderer.GetColor(),Is.EqualTo(nestedTint),"A disabled child must not receive a second parent tint.");
                parent.interactable=true;
                Assert.That(icon.canvasRenderer.GetColor(),Is.EqualTo(Color.white));
            }
            finally{Object.DestroyImmediate(root);}
        }
    }
}
