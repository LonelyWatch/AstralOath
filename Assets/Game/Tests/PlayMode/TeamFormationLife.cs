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
        public IEnumerator JoiningPlaysOneAddCueButMovingAndRemovingDoNot()=>Run(f=>
        {
            f.Focus("ras-b");
            var check=ObserveCues(f);
            check(()=>f.Click("rosterAction"),"UiTeamAdd");
            check(()=>f.Click("rosterAction"),"UiConfirm");
            check(()=>f.Click("position0"),"UiTeamAdd");
            check(()=>f.Click("position0"),"UiConfirm");
            check(()=>f.Click("change1"),"UiConfirm");
            Assert.That(f.Slots,Is.EqualTo(new[]{"merc","ras-b","rose","angel"}));
            return Task.CompletedTask;
        });

        [UnityTest]
        public IEnumerator OnlyCommittedSquadSwitchPlaysItsCueOnce()=>Run(f=>
        {
            var check=ObserveCues(f);
            check(()=>f.Choose(1),null);
            f.FailSelection=true;
            check(()=>f.Choose(2),null);
            f.FailSelection=false;
            check(()=>f.Choose(2),"UiTeamSwitch");
            Assert.That(f.Selected,Is.EqualTo(2));
            return Task.CompletedTask;
        });

        static Action<Action,string> ObserveCues(Fixture f)
        {
            AudioClip Clip(string name)=>AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Game/Common/Res/Sounds/"+name+".wav");
            var feedback=f.Ui.GetComponentInParent<Canvas>().rootCanvas.gameObject.AddComponent<GameUiFeedback>();
            feedback.Configure(null,null,Clip("UiConfirm"),null,null);
            feedback.ConfigureAdditionalCues(new GameUiFeedback.SoundCue(GameUiFeedback.Sound.TeamAdd,Clip("UiTeamAdd")),
                new GameUiFeedback.SoundCue(GameUiFeedback.Sound.TeamSwitch,Clip("UiTeamSwitch")));
            return (click,expected)=>
            {
                var before=UnityEngine.Object.FindObjectsOfType<UiAudioPlayback>();
                click();
                var started=UnityEngine.Object.FindObjectsOfType<UiAudioPlayback>().Except(before)
                    .Select(p=>p.GetComponent<AudioSource>().clip.name).ToArray();
                Assert.That(started,Is.EqualTo(expected==null?Array.Empty<string>():new[]{expected}));
            };
        }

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
            int shows=f.Shows;
            f.FailSelection=true;f.Choose(2);await Task.Yield();
            Assert.That(f.Selected,Is.EqualTo(1));Assert.That(f.Slots[0],Is.EqualTo("ras-a"));
            Assert.That(f.Ui.Require<GameText>("feedback").text,Is.EqualTo("save-retry"));
            Assert.That(f.Shows,Is.EqualTo(shows),"A rejected switch must not restart a preview that is still loading.");
            f.FailSelection=false;f.Choose(2);await Task.Yield();
            Assert.That(f.Selected,Is.EqualTo(2));Assert.That(f.Slots,Is.EqualTo(new[]{"merc","","",""}));
        });

        [UnityTest]
        public IEnumerator WarmSquadSwitchesDoNotRelayoutTheRosterOrRestartUnchangedPreviews()=>Run(async f=>
        {
            await Task.Yield();
            var list=f.Ui.Require<ScrollRect>("list");
            var cards=list.content.Cast<Transform>().Where(row=>row.gameObject.activeSelf).ToArray();
            var positions=cards.Select(card=>card.localPosition).ToArray();
            var first=cards.Select(c=>c.GetComponent<BindingMap>()).Single(r=>r.Require<GameText>("name").text=="ras-a");
            var tick=first.Require<Image>("pickedIcon").gameObject;
            Assert.That(tick.activeSelf,Is.True);
            int layouts=f.Layouts,shows=f.Shows;
            f.Choose(3);
            Assert.That(f.Layouts,Is.EqualTo(layouts),"Choosing an empty team changes check marks, not the pool or focus geometry.");
            Assert.That(f.Selected,Is.EqualTo(3));Assert.That(tick.activeSelf,Is.False);
            Assert.That(f.Ui.Require<GameButton>("confirm").interactable,Is.False);
            f.Choose(1);
            Assert.That(tick.activeSelf,Is.True);
            Assert.That(f.Ui.Require<GameButton>("confirm").interactable,Is.True);
            f.Choose(4);
            Assert.That(f.Selected,Is.EqualTo(4));
            Assert.That(f.Shows,Is.EqualTo(shows+2),"Identical instance order must not restart the same four actors.");
            Assert.That(f.Layouts,Is.EqualTo(layouts));
            CollectionAssert.AreEqual(cards,list.content.Cast<Transform>().Where(row=>row.gameObject.activeSelf));
            CollectionAssert.AreEqual(positions,cards.Select(card=>card.localPosition));
            f.Binder.SetRosterVisible(false);
            layouts=f.Layouts;
            for(int i=0;i<3;i++){f.Choose(3);f.Choose(1);}
            Assert.That(f.Layouts,Is.EqualTo(layouts),"The covered roster cannot move or reshuffle during squad selection.");
            f.Binder.SetRosterVisible(true);
            Assert.That(tick.activeSelf,Is.True);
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
                new FormationSquad{number=2,name="two",heroInstanceIds=new[]{"merc","","",""}},
                new FormationSquad{number=3,name="empty",heroInstanceIds=new[]{"","","",""}},
                new FormationSquad{number=4,name="copy",heroInstanceIds=new[]{"ras-a","merc","rose","angel"}}}};
            public BindingMap Ui;public TeamFormationBinder Binder;public string[] Slots;
            public int Saves,Starts,Shows,Layouts,Selected=1;public bool FailSelection;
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
                Binder=new TeamFormationBinder(new TeamFormation(Ui),new TeamFormationOptions
                {
                    Copy=new FormationCopy{defaultSquad="team{0}",duplicateHero="duplicate",saveRetry="save-retry",squadFull="full",renameRules="rules",invalidSquadName="invalid",search="search"},
                    Rendering=new FormationRendering{ShowTeam=ids=>{Shows++;Slots=(string[])ids.Clone();}},
                    BindFilter=(map,tools,scope,changed)=>new FormationFilter{Compact=()=>{Layouts++;return false;}},
                    CanStart=()=>true,Start=(ids,ct)=>{Starts++;return Task.CompletedTask;},
                    SaveSquad=async(row,ct)=>{Saves++;if(PendingSave!=null)await PendingSave.Task;},
                    AddSquad=ct=>Task.FromResult(squads),
                    SelectSquad=async(number,ct)=>{if(PendingSelection!=null)await PendingSelection.Task;if(FailSelection)throw new IOException("controlled selection failure");Selected=number;}
                });
                await Binder.OpenAsync(life,heroes,squads);Canvas.ForceUpdateCanvases();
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
