#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class TeamFormationLife
    {
        [UnityTest]
        public IEnumerator ActualSharedSideActionReplacesTemplateAndKeepsRosterScroll()=>Run(async f=>
        {
            f.Focus("ras-b");var before=f.Ui.Require<ScrollRect>("list").content.anchoredPosition;
            f.Click("rosterAction");await Task.Yield();
            Assert.That(f.Slots,Is.EqualTo(new[]{"ras-b","merc","rose","angel"}));
            Assert.That(f.Saves,Is.EqualTo(1));
            Assert.That(f.Ui.Require<ScrollRect>("list").content.anchoredPosition.y,Is.EqualTo(before.y).Within(.01f));
            f.Click("rosterAction");await Task.Yield();
            Assert.That(f.Slots,Is.EqualTo(new[]{"","merc","rose","angel"}));
        });

        [UnityTest]
        public IEnumerator SlotSwapUsesTheSameSourceOrderAndContextCommands()=>Run(async f=>
        {
            Vector2 Center(int i)=>f.Ui.Require<GameButton>("position"+i).transform.parent.position;
            Assert.That(Center(0).x,Is.GreaterThan(Center(3).x),"Slot1 is the front/right, slot4 is the back/left.");
            Assert.That(Center(1).y,Is.LessThan(Center(0).y));Assert.That(Center(2).y,Is.GreaterThan(Center(0).y));
            f.Click("position0");
            Assert.That(f.Ui.Require<GameObject>("commands0").activeSelf,Is.True);
            Assert.That(f.Ui.Require<GameButton>("remove0").gameObject.activeSelf,Is.True);
            f.Click("change3");await Task.Yield();
            Assert.That(f.Slots,Is.EqualTo(new[]{"angel","merc","rose","ras-a"}));
            Assert.That(f.Ui.Require<GameObject>("commands0").activeSelf,Is.False);
        });

        [UnityTest]
        public IEnumerator FailedSquadSelectionKeepsTheDisplayedTeamAndCanRetry()=>Run(async f=>
        {
            f.FailSelection=true;f.Choose(2);await Task.Yield();
            Assert.That(f.Selected,Is.EqualTo(1));Assert.That(f.Slots[0],Is.EqualTo("ras-a"));
            Assert.That(f.Ui.Require<GameText>("feedback").text,Is.EqualTo("save-retry"));
            f.FailSelection=false;f.Choose(2);await Task.Yield();
            Assert.That(f.Selected,Is.EqualTo(2));Assert.That(f.Slots,Is.EqualTo(new[]{"merc","","",""}));
        });

        [UnityTest]
        public IEnumerator SelectingAnotherTeamLocksInputWithoutFlashingButtons()=>Run(async f=>
        {
            var choose=f.Row(2);
            var locked=new[]{f.Ui.Require<GameButton>("confirm"),f.Ui.Require<GameButton>("rosterAction"),
                f.Ui.Require<GameButton>("addSquad"),choose};
            await Task.Yield();
            var graphics=locked.SelectMany(button=>button.GetComponentsInChildren<Graphic>()).ToArray();
            var colors=graphics.Select(g=>(Color32)g.canvasRenderer.GetColor()).ToArray();
            Assert.That(locked.All(b=>b.interactable),Is.True);
            f.PendingSelection=new TaskCompletionSource<bool>();
            f.Choose(2);
            try
            {
                Canvas.ForceUpdateCanvases();await Task.Yield();
                Assert.That(locked.All(b=>!b.IsInteractable()),Is.True);
                Assert.That(f.Selected,Is.EqualTo(1));
                for(int i=0;i<graphics.Length;i++)
                    Assert.That((Color32)graphics[i].canvasRenderer.GetColor(),Is.EqualTo(colors[i]),graphics[i].name);
            }
            finally{f.PendingSelection.TrySetResult(true);}
            await Task.Yield();await Task.Yield();
            Assert.That(f.Selected,Is.EqualTo(2));
            Assert.That(locked.All(b=>b.interactable),Is.True);
            Assert.That(f.Ui.Require<GameButton>("confirm").KeepBrightnessWhenDisabled,Is.False);
            Assert.That(f.Starts,Is.Zero);
        });

        [UnityTest]
        public IEnumerator PendingSaveDisablesStartAndDoesNotQueueAnAccidentalLaunch()=>Run(async f=>
        {
            f.PendingSave=new TaskCompletionSource<bool>();f.Focus("ras-b");f.Click("rosterAction");
            Assert.That(f.Ui.Require<GameButton>("confirm").interactable,Is.False);
            f.Click("confirm");Assert.That(f.Starts,Is.Zero);
            f.PendingSave.SetResult(true);await Task.Yield();await Task.Yield();
            Assert.That(f.Starts,Is.Zero);Assert.That(f.Ui.Require<GameButton>("confirm").interactable,Is.True);
            f.Click("confirm");await Task.Yield();Assert.That(f.Starts,Is.EqualTo(1));
        });

        static IEnumerator Run(Func<Fixture,Task> exercise)
        {
            using var fixture=new Fixture();var task=fixture.Open();
            double until=UnityEditor.EditorApplication.timeSinceStartup+15;
            while(!task.IsCompleted&&UnityEditor.EditorApplication.timeSinceStartup<until)yield return null;
            Assert.That(task.IsCompleted,Is.True,"The fixture has no external service.");task.GetAwaiter().GetResult();
            task=exercise(fixture);until=UnityEditor.EditorApplication.timeSinceStartup+15;
            while(!task.IsCompleted&&UnityEditor.EditorApplication.timeSinceStartup<until)yield return null;
            Assert.That(task.IsCompleted,Is.True);task.GetAwaiter().GetResult();
        }
        sealed class Fixture:IDisposable
        {
            readonly BindingScope life=new BindingScope(default);
            readonly GameObject canvas=new GameObject("FormationLife",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            readonly FormationSquads squads=new FormationSquads{selectedSquad=1,squads=new[]{
                new FormationSquad{number=1,name="one",heroInstanceIds=new[]{"ras-a","merc","rose","angel"}},
                new FormationSquad{number=2,name="two",heroInstanceIds=new[]{"merc","","",""}}}};
            public BindingMap Ui;public string[] Slots;public int Saves,Starts,Selected=1;public bool FailSelection;
            public TaskCompletionSource<bool> PendingSave,PendingSelection;
            public async Task Open()
            {
                canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
                var scale=canvas.GetComponent<CanvasScaler>();scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scale.referenceResolution=new Vector2(1920,1080);
                var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/TeamFormation.prefab");
                Assert.That(source,Is.Not.Null,"Use the actual common authored formation, not a synthetic interface fixture.");
                var root=UnityEngine.Object.Instantiate(source,canvas.transform,false);root.SetActive(true);Ui=root.GetComponent<BindingMap>();
                var heroes=new[]{("ras-a","c1001"),("ras-b","c1001"),("merc","c1005"),("rose","c1003"),("angel","c1062")}
                    .Select((h,i)=>new FormationHero{instanceId=h.Item1,templateId=h.Item2,name=h.Item1,level=1,stars=3,combatPower=2000-i}).ToArray();
                var binder=new TeamFormationBinder(new TeamFormation(Ui),new TeamFormationOptions
                {
                    Copy=new FormationCopy{defaultSquad="team{0}",duplicateHero="duplicate",saveRetry="save-retry",squadFull="full",renameRules="rules",invalidSquadName="invalid",search="search"},
                    Rendering=new FormationRendering{ShowTeam=ids=>Slots=(string[])ids.Clone()},
                    CanStart=()=>true,Start=(ids,ct)=>{Starts++;return Task.CompletedTask;},
                    SaveSquad=async(row,ct)=>{Saves++;if(PendingSave!=null)await PendingSave.Task;},
                    AddSquad=ct=>Task.FromResult(squads),
                    SelectSquad=async(number,ct)=>{if(PendingSelection!=null)await PendingSelection.Task;if(FailSelection)throw new IOException("controlled selection failure");Selected=number;}
                });
                await binder.OpenAsync(life,heroes,squads);Canvas.ForceUpdateCanvases();
            }
            public void Focus(string id)
            {
                var row=Ui.Require<ScrollRect>("list").content.Cast<Transform>().Where(t=>t.gameObject.activeSelf)
                    .Select(t=>t.GetComponent<BindingMap>()).Single(r=>r.Require<GameText>("name").text==id);
                row.Require<GameButton>("button").onClick.Invoke();
            }
            public void Click(string key)=>Ui.Require<GameButton>(key).onClick.Invoke();
            public GameButton Row(int number)=>Ui.Require<ScrollRect>("squads").content.GetChild(number-1).GetComponent<BindingMap>().Require<GameButton>("choose");
            public void Choose(int number)=>Row(number).onClick.Invoke();
            public void Dispose(){life.Dispose();UnityEngine.Object.DestroyImmediate(canvas);}
        }
    }
}
#endif
