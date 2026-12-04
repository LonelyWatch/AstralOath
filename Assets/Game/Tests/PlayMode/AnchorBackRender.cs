#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorBackRender
    {
        const string Path="Assets/Game/Common/Res/Prefab/HeaderBackButton.prefab";

        [UnityTest]
        public IEnumerator FixedBackFaceKeepsPixelsFocusAndTheSeparateHitAreaAtFourRatios()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var source=((Image)prefab.GetComponent<BindingMap>().Require<GameButton>("button").targetGraphic).rectTransform;
            bool converted=source.anchorMin==Vector2.one*.5f&&source.anchorMax==source.anchorMin;
            string folder=AnchorRenderScope.Folder("ASTRAL_BACK_ANCHOR_QA","BackRender");
            var before=AnchorRenderScope.Baseline(folder,converted);string output=System.IO.Path.Combine(folder,converted?"After":"Before");
            var proof=new AnchorRenderScope.Proof{phase=converted?"AfterFixed":"BeforeProportional",prefabGuid=AssetDatabase.AssetPathToGUID(Path),
                method="Real shared back prefab in the declared99x99 factory slot. Height-match offscreen rendering plus real owned GraphicRaycaster and ExecuteEvents dispatch, focus/submit and source SpriteSwap. Invisible adjacent title/help input probes are fixture controls, not a full Home/Summon page."};
            var previousEvents=EventSystem.current;GameObject previousSelection=previousEvents?previousEvents.currentSelectedGameObject:null;
            bool previousEnabled=previousEvents&&previousEvents.enabled;
            if(previousEvents)previousEvents.enabled=false;
            var ownEvents=new GameObject("BackEvents",typeof(EventSystem));var events=ownEvents.GetComponent<EventSystem>();
            try
            {
                foreach(var resolution in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024)})
                {
                    using var scope=new AnchorRenderScope(resolution);var raycaster=scope.Root.AddComponent<GraphicRaycaster>();
                    var slot=AnchorRenderScope.Box(scope.Root.transform,"HeaderSlot",new Vector2(650,99),new Vector2(80,-70),Vector2.up,Vector2.up);
                    var instance=Object.Instantiate(prefab,slot,false);var root=(RectTransform)instance.transform;
                    // Same explicit geometry as SharedHeaderBack, not a detached root's zero size.
                    root.anchorMin=root.anchorMax=root.pivot=Vector2.up;root.sizeDelta=Vector2.one*99;root.anchoredPosition=Vector2.zero;
                    var button=instance.GetComponent<BindingMap>().Require<GameButton>("button");var face=(Image)button.targetGraphic;
                    var title=Probe(slot,"TitleProbe",110,210);var help=Probe(slot,"HelpProbe",330,80);
                    int backClicks=0,titleClicks=0,helpClicks=0;
                    button.onClick.AddListener(()=>backClicks++);title.onClick.AddListener(()=>titleClicks++);help.onClick.AddListener(()=>helpClicks++);
                    scope.Layer();Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                    Assert.That(root.rect.size,Is.EqualTo(Vector2.one*99));Assert.That(face.raycastTarget,Is.False);
                    Record("Normal");
                    Assert.That(Hit(new Vector2(50,50)),Is.SameAs(button.gameObject));
                    Assert.That(Hit(new Vector2(98,50)),Is.SameAs(button.gameObject));
                    Click(new Vector2(50,50));Click(new Vector2(98,50));
                    Assert.That(backClicks,Is.EqualTo(2));
                    Assert.That(Hit(new Vector2(101,50)),Is.Null,"The375-wide visual may not extend the99-wide hit target into the title gap.");
                    Click(new Vector2(101,50));Click(new Vector2(160,50));Click(new Vector2(350,50));
                    Assert.That(backClicks,Is.EqualTo(2));Assert.That(titleClicks,Is.EqualTo(1));Assert.That(helpClicks,Is.EqualTo(1));
                    events.SetSelectedGameObject(button.gameObject);Assert.That(events.currentSelectedGameObject,Is.SameAs(button.gameObject));
                    Record("Focused");ExecuteEvents.Execute(button.gameObject,new BaseEventData(events),ExecuteEvents.submitHandler);
                    Assert.That(backClicks,Is.EqualTo(3),"Keyboard submission retains the original selectable behavior.");
                    // OnSubmit has a short internal Pressed transition; finish it before pointer proof.
                    yield return new WaitForSecondsRealtime(.15f);Canvas.ForceUpdateCanvases();
                    var pointer=Pointer(new Vector2(50,50));pointer.pointerEnter=button.gameObject;
                    ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerEnterHandler);
                    ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerDownHandler);
                    Assert.That(face.overrideSprite,Is.SameAs(button.spriteState.pressedSprite));
                    Record("Pressed");
                    pointer.position=Position(new Vector2(160,50));
                    ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerExitHandler);
                    ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerUpHandler);
                    Assert.That(Hit(new Vector2(160,50)),Is.SameAs(title.gameObject));
                    Assert.That(backClicks,Is.EqualTo(3),"Releasing over a different handler must not click the back action.");
                    Assert.That(face.overrideSprite,Is.SameAs(face.sprite));events.SetSelectedGameObject(null);

                    Vector2 Position(Vector2 topLeft)=>RectTransformUtility.WorldToScreenPoint(scope.Camera,slot.TransformPoint(new Vector3(topLeft.x,-topLeft.y,0)));
                    PointerEventData Pointer(Vector2 point)=>new PointerEventData(events){position=Position(point),button=PointerEventData.InputButton.Left};
                    GameObject Hit(Vector2 point)
                    {
                        var hits=new List<RaycastResult>();raycaster.Raycast(Pointer(point),hits);
                        return hits.Count==0?null:ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
                    }
                    void Click(Vector2 point)
                    {
                        var target=Hit(point);if(!target)return;var pointer=Pointer(point);
                        pointer.pointerEnter=target;pointer.pointerPress=target;
                        ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerEnterHandler);
                        ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerDownHandler);
                        ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerUpHandler);
                        if(Hit(point)==target)ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerClickHandler);
                        ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerExitHandler);
                    }
                    void Record(string state)
                    {
                        Canvas.ForceUpdateCanvases();var frame=new AnchorRenderScope.Frame{width=resolution.x,height=resolution.y,state=state};proof.frames.Add(frame);
                        scope.Add(frame,"Hit",root);scope.Add(frame,"NativeFace",face.rectTransform);
                        scope.Add(frame,"TitleProbe",(RectTransform)title.transform);scope.Add(frame,"HelpProbe",(RectTransform)help.transform);
                        var prior=AnchorRenderScope.Prior(before,resolution,state);frame.crop=prior!=null?prior.crop:scope.Crop(new[]{scope.Corners(face.rectTransform)},8);
                        scope.Capture(frame,output,prior);
                    }
                }
            }
            finally
            {
                AnchorRenderScope.Save(output,proof);
                if(ownEvents)Object.DestroyImmediate(ownEvents);
                if(previousEvents){previousEvents.enabled=previousEnabled;if(previousEnabled)previousEvents.SetSelectedGameObject(previousSelection?previousSelection:null);}
            }
            Assert.That(converted,Is.True,"Normal/focused/pressed original captures and real hit probes were recorded before failing the fixed-face anchor contract.");
        }

        static GameButton Probe(RectTransform parent,string name,float x,float width)
        {
            var rect=AnchorRenderScope.Box(parent,name,new Vector2(width,99),new Vector2(x,0),Vector2.up,Vector2.up);
            var image=rect.gameObject.AddComponent<Image>();image.color=Color.clear;image.raycastTarget=true;image.canvasRenderer.cullTransparentMesh=false;
            var button=rect.gameObject.AddComponent<GameButton>();button.targetGraphic=image;button.transition=Selectable.Transition.None;return button;
        }
    }
}
#endif
