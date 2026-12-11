using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    public sealed class FormationLimitTests
    {
        [UnityTest] public IEnumerator AuthorityLimitDisablesAddWithoutHidingExistingSquads()=>Run(Check(2,false));
        [UnityTest] public IEnumerator UnspecifiedLimitPreservesTheArenaAddBehavior()=>Run(Check(0,true));
        [UnityTest] public IEnumerator ReachingTheAuthorityCapKeepsAddDisabledAfterItsAsyncHandlerCompletes()=>Run(Check(3,true,true));
        static async Task Check(int maximum,bool canAdd,bool grow=false)
        {
            var canvas=new GameObject("LimitFixture",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));var scope=new BindingScope(default);
            try
            {
                canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);
                var root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/TeamFormation.prefab"),canvas.transform,false);root.SetActive(true);var map=root.GetComponent<BindingMap>();
                var saved=new FormationSquads{selectedSquad=1,squads=new[]{new FormationSquad{number=1,name="one",heroInstanceIds=new[]{"a","","",""}},new FormationSquad{number=2,name="two",heroInstanceIds=new string[4]}}};
                // Reflection lets this behavioral test run before the optional DTO member is introduced.
                typeof(FormationSquads).GetField("maximumSquads")?.SetValue(saved,maximum);int added=0;
                var options=new TeamFormationOptions{Copy=new FormationCopy{defaultSquad="team{0}",duplicateHero="duplicate",saveRetry="retry",squadFull="full",renameRules="rules",invalidSquadName="invalid",search="search"},Rendering=new FormationRendering{ShowTeam=_=>{}},SaveSquad=(_,__)=>Task.CompletedTask,SelectSquad=(_,__)=>Task.CompletedTask,AddSquad=_=>{added++;if(grow){saved.squads=saved.squads.Concat(new[]{new FormationSquad{number=3,name="three",heroInstanceIds=new string[4]}}).ToArray();saved.selectedSquad=3;}return Task.FromResult(saved);}};
                await new TeamFormationBinder(new TeamFormation(map),options).OpenAsync(scope,new[]{new FormationHero{instanceId="a",templateId="c1001",name="a"}},saved);Canvas.ForceUpdateCanvases();
                var button=map.Require<GameButton>("addSquad");Assert.That(button.gameObject.activeSelf,Is.True);Assert.That(button.interactable,Is.EqualTo(canAdd));
                Assert.That(map.Require<ScrollRect>("squads").content.Cast<Transform>().Count(t=>t.gameObject.activeSelf),Is.EqualTo(2),"An authority cap never deletes or hides existing teams.");if(!canAdd)button.interactable=true;button.onClick.Invoke();await Task.Yield();Assert.That(added,Is.EqualTo(canAdd?1:0),"Stale enabled visuals cannot bypass the configured bound.");if(!canAdd||grow)Assert.That(button.interactable,Is.False,"GameButton busy restoration must re-evaluate the authority limit.");
            }
            finally{scope.Dispose();Object.DestroyImmediate(canvas);}
            LogAssert.NoUnexpectedReceived();
        }
        static IEnumerator Run(Task work){while(!work.IsCompleted)yield return null;work.GetAwaiter().GetResult();}
    }
}
