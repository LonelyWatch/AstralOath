using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    internal sealed class ReplayBarBinder
    {
        private static readonly Color InactiveTurn=new Color32(128,128,128,255);
        // GameButton applies its disabled color to the glyph. Preserve the source's soft opacity over the scene.
        private static readonly Color InactiveArrow=new Color32(255,255,255,165);
        private readonly ReplayBar view;
        private readonly ReplayBattleSession session;
        private readonly GraphicRaycaster raycaster;
        internal DungeonPause Options=>view.Options;

        // Called after EventSystem.Update so touching a HUD button cannot also toggle the strip.
        internal void ReadPointer()
        {
            if(session.Scope.Token.IsCancellationRequested || !view.Root || !view.Root.activeInHierarchy)return;
            if(Input.touchCount>0)
            {
                if(Input.touchCount!=1)return;
                var touch=Input.GetTouch(0);
                if(touch.phase==TouchPhase.Began)
                    HandlePress(touch.position,EventSystem.current && EventSystem.current.IsPointerOverGameObject(touch.fingerId));
            }
            else if(Input.GetMouseButtonDown(0))
                HandlePress(Input.mousePosition,EventSystem.current && EventSystem.current.IsPointerOverGameObject());
        }

        internal void HandlePress(Vector2 point,bool overUi)
        {
            if(Options.Root.activeSelf)return;
            if(overUi || view.ContainsPress(point,raycaster.eventCamera))
            {
                if(session.ControlsVisible)session.TouchControls();
                return;
            }
            session.ToggleControls();
            view.ShowControls(session.ControlsVisible);
        }

        internal void ShowOptions(bool open)
        {
            session.TouchControls();
            if(open)Options.Show();else Options.Hide();
            view.ShowControls(!open);
        }

        internal ReplayBarBinder(Transform parent,GameObject prefab,ReplayBattleSession replay,Func<string,string> label,Action<bool> pause,
            Func<int,bool> canStep,Action<int> step)
        {
            var root=UnityEngine.Object.Instantiate(prefab,parent,false);root.name="ReplayBar";
            session=replay;
            var scope=replay.Scope;
            scope.Add(()=>{if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}});
            view=ReplayBar.ForInstance(root);var m=view.Map;
            var canvas=root.AddComponent<Canvas>();canvas.overrideSorting=true;
            var owner=parent.GetComponentInParent<Canvas>();
            if(owner){canvas.sortingLayerID=owner.sortingLayerID;canvas.worldCamera=owner.worldCamera;}
            canvas.sortingOrder=ReplayBar.OverlayOrder;
            raycaster=root.AddComponent<GraphicRaycaster>();
            view.Configure(canvas);
            var previous=m.Require<GameButton>("previous");var next=m.Require<GameButton>("next");
            var previousTurn=m.Require<GameButton>("previousTurn");var nextTurn=m.Require<GameButton>("nextTurn");
            var left=Arrows(previous);var right=Arrows(next);
            var farLeft=Arrows(previousTurn);var farRight=Arrows(nextTurn);
            var progress=m.Require<GameText>("progress");
            var progressIcon=m.Require<RectTransform>("progressIcon");
            int totalTurns=Mathf.Max(1,(int)replay.Data.Detail["result"]["turnNumber"]);
            var segments=BuildTurnSegments(m.Require<Image>("turnBar"),totalTurns);
            int highlighted=-1;
            m.Require<GameText>("stepHint").text=label("record.replay.stepHint");
            previous.Bind(scope,_=>{step(-1);Paint();return Task.CompletedTask;},()=>canStep(-1));
            next.Bind(scope,_=>{step(1);Paint();return Task.CompletedTask;},()=>canStep(1));
            previousTurn.Bind(scope,_=>{step(-1);Paint();return Task.CompletedTask;},()=>canStep(-1));
            nextTurn.Bind(scope,_=>{step(1);Paint();return Task.CompletedTask;},()=>canStep(1));
            m.Require<GameButton>("pause").Bind(scope,_=>{replay.TouchControls();replay.Clock.Paused=!replay.Clock.Paused;pause(replay.Clock.Paused);Paint();return Task.CompletedTask;});
            Canvas.willRenderCanvases+=Paint;scope.Add(()=>Canvas.willRenderCanvases-=Paint);view.Show();Paint();
            void Paint()
            {
                if(!root)return;
                bool visible=replay.ControlsVisible&&!Options.Root.activeSelf;
                view.ShowControls(visible);
                if(!visible)return;
                PaintArrow(previous,left,canStep(-1));PaintArrow(next,right,canStep(1));
                PaintArrow(previousTurn,farLeft,canStep(-1));PaintArrow(nextTurn,farRight,canStep(1));
                string caption=replay.ErrorKey!=null?label(replay.ErrorKey):string.Format(CultureInfo.InvariantCulture,
                    label("record.replay.turn"),replay.CurrentTurn,totalTurns);
                if(progress.text!=caption)
                {
                    progress.text=caption;
                    float width=Mathf.Min(progress.rectTransform.rect.width,progress.GetPreferredValues(caption).x);
                    var position=progress.rectTransform.anchoredPosition;
                    progressIcon.anchoredPosition=new Vector2(position.x-width*.5f-50,position.y);
                }
                progressIcon.gameObject.SetActive(replay.ErrorKey==null);
                int turn=Mathf.Clamp(replay.CurrentTurn-1,0,totalTurns-1);
                int index=(int)((long)turn*segments.Length/totalTurns);
                if(highlighted!=index)
                {
                    if(highlighted>=0)segments[highlighted].color=InactiveTurn;
                    segments[index].color=Color.white;
                    highlighted=index;
                }
                m.Require<GameText>("pauseLabel").text=label(replay.Clock.Paused?"record.resume":"record.pause");
                m.Require<GameObject>("pauseIcon").SetActive(!replay.Clock.Paused);
                m.Require<GameObject>("playIcon").SetActive(replay.Clock.Paused);
            }
        }

        private static Image[] Arrows(GameButton button) => button.GetComponentsInChildren<Image>()
            .Where(image=>image!=button.targetGraphic).ToArray();

        private static void PaintArrow(GameButton button,Image[] arrows,bool enabled)
        {
            button.interactable=enabled;
            var color=enabled?Color.white:InactiveArrow;
            foreach(var arrow in arrows)arrow.color=color;
        }

        private static Image[] BuildTurnSegments(Image template,int totalTurns)
        {
            // Aggregate records past the ordinary battle's 200-turn limit before the separators saturate the strip.
            var segments=new Image[Mathf.Min(200,totalTurns)];
            float halfGap=1.8f/1830f;
            for(int i=0;i<segments.Length;i++)
            {
                var item=new GameObject("TurnSegment",typeof(RectTransform),typeof(Image));
                var rect=(RectTransform)item.transform;
                rect.SetParent(template.transform,false);
                rect.anchorMin=new Vector2((float)i/segments.Length+(i==0?0:halfGap),0);
                rect.anchorMax=new Vector2((float)(i+1)/segments.Length-(i==segments.Length-1?0:halfGap),1);
                rect.offsetMin=rect.offsetMax=Vector2.zero;
                var image=item.GetComponent<Image>();
                image.sprite=template.sprite;
                image.material=template.material;
                image.color=InactiveTurn;
                image.raycastTarget=false;
                segments[i]=image;
            }
            return segments;
        }
    }
}
