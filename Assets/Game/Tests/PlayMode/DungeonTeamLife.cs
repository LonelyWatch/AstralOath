#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
namespace AstralOath.Client.Tests
{
    public sealed class DungeonTeamLife
    {
        // 当前页体力从 0 补足时，原队伍可直接开战，扫荡入口与消耗同步。降到不足时重新锁定。
        [UnityTest] public IEnumerator RefillRefreshesStartAndSweepInPlace()=>Run(async f=>
        {
            var launch=f.Ui.Require<GameButton>("confirm");
            var cost=f.Ui.Require<GameText>("flagCost");
            Assert.That(cost.text,Is.EqualTo("4/0"));
            Assert.That(launch.interactable,Is.False);
            Assert.That(f.SweepIcon.color,Is.Not.EqualTo(Color.white));
            f.EnergyChanged?.Invoke(4,100);
            Assert.That(cost.text,Is.EqualTo("4/4"));
            Assert.That(launch.interactable,Is.True);
            Assert.That(f.SweepIcon.color,Is.EqualTo(Color.white));
            f.Click("confirm");await Task.Yield();
            Assert.That(f.Starts,Is.EqualTo(1));
            f.EnergyChanged?.Invoke(2,100);
            Assert.That(cost.text,Is.EqualTo("4/2"));
            Assert.That(launch.interactable,Is.False);
            Assert.That(f.SweepIcon.color,Is.Not.EqualTo(Color.white));
            f.Click("addSquad");await Task.Yield();
            f.EnergyChanged?.Invoke(100,100);
            Assert.That(cost.text,Is.EqualTo("4/100"));
            Assert.That(launch.interactable,Is.False,"An empty squad must stay disabled.");
            f.Close();
            Assert.That(f.EnergyChanged,Is.Null);
        },0);

        [UnityTest] public IEnumerator DungeonConfirmUsesBattleReadyCue()=>Run(f=>
        {
            Assert.That(f.Ui.Require<GameButton>("confirm").FeedbackSound,Is.EqualTo(GameUiFeedback.Sound.DungeonStart));
            return Task.CompletedTask;
        });

        // 无参数，返回 IEnumerator，检查队伍列表末尾的新增入口、改名和新增后的队签。
        [UnityTest] public IEnumerator RenameAndAddUseTheActualSharedControlsAndDurableTypedRows()=>Run(async f=>
        {
            f.Click("rename");await Task.Delay(220);Assert.That(f.Ui.Require<GameObject>("renameDialog").activeSelf,Is.True);
            f.Ui.Require<TMP_InputField>("renameInput").SetTextWithoutNotify("NamedTeam");f.Click("renameConfirm");await Task.Delay(240);
            Assert.That(f.LastSaved.name,Is.EqualTo("NamedTeam"));Assert.That(f.LastSaved.number,Is.EqualTo(1));Assert.That(f.LastSaved.heroInstanceIds,Is.EqualTo(new[]{"a","","",""}));Assert.That(f.Ui.Require<GameObject>("renameDialog").activeSelf,Is.False);
            f.Click("addSquad");await Task.Yield();Assert.That(f.Adds,Is.EqualTo(1));Assert.That(f.Slots,Is.EqualTo(new[]{"","","",""}));Assert.That(f.Ui.Require<GameButton>("confirm").interactable,Is.False);
            var rows=f.Ui.Require<ScrollRect>("squads").content.Cast<Transform>().Where(t=>t.gameObject.activeSelf).ToArray();
            Assert.That(rows.Length,Is.EqualTo(3));
            Assert.That(rows[2],Is.EqualTo(f.Ui.Require<GameButton>("addSquad").transform));
            Assert.That(rows[0].GetComponent<BindingMap>().Require<GameText>("name").text,Is.EqualTo("NamedTeam"));
        });
        [UnityTest] public IEnumerator RenameFailureKeepsTheSameDialogAndRetrySavesBeforeClosing()=>Run(async f=>
        {
            f.FailSave=true;f.Click("rename");await Task.Delay(220);f.Ui.Require<TMP_InputField>("renameInput").SetTextWithoutNotify("RetryTeam");f.Click("renameConfirm");await Task.Delay(30);
            Assert.That(f.LastSaved,Is.Null);Assert.That(f.Ui.Require<GameObject>("renameDialog").activeSelf,Is.True);Assert.That(f.Ui.Require<GameText>("feedback").text,Is.EqualTo("tower.save_retry"));
            f.FailSave=false;f.Click("renameConfirm");await Task.Delay(240);Assert.That(f.LastSaved.name,Is.EqualTo("RetryTeam"));Assert.That(f.Ui.Require<GameObject>("renameDialog").activeSelf,Is.False);
        });
        static IEnumerator Run(Func<Fixture,Task> exercise,long initialEnergy=100)
        {using var f=new Fixture();var work=f.Open(initialEnergy);while(!work.IsCompleted)yield return null;work.GetAwaiter().GetResult();work=exercise(f);double until=UnityEditor.EditorApplication.timeSinceStartup+15;while(!work.IsCompleted&&UnityEditor.EditorApplication.timeSinceStartup<until)yield return null;Assert.That(work.IsCompleted,Is.True);work.GetAwaiter().GetResult();}
        sealed class Fixture:IDisposable
        {
            readonly GameObject root=new GameObject("DungeonTeamLife",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));readonly BindingScope scope=new BindingScope(default);
            DungeonSquadsDto saved=new DungeonSquadsDto{selectedSquad=1,squads=new[]{new DungeonSquadDto{number=1,name="Team1",heroInstanceIds=new[]{"a","","",""}}}};
            public BindingMap Ui;public DungeonSquadDto LastSaved;public bool FailSave;public int Adds;public string[] Slots;
            public Action<long,int> EnergyChanged;public Image SweepIcon;public int Starts;
            public void Close()=>scope.Dispose();
            public async Task Open(long initialEnergy)
            {
                root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;var scale=root.GetComponent<CanvasScaler>();scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scale.referenceResolution=new Vector2(1920,1080);
                var page=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab"),root.transform,false);var map=page.GetComponent<BindingMap>();Ui=map.Require<BindingMap>("formation");var stage=new DungeonStageDto{id="fixture",typeId="gold",displayName="fixture",energyCost=4,unlocked=true,battleAvailable=true,unlockRank=1,sweepUnlocked=true};
                SweepIcon=map.Require<Image>("sweepIcon");
                var services=new DungeonUiServices{ReadPage=_=>Task.FromResult(new DungeonPageDto{rank=10,energy=initialEnergy,revision=1,sweepLimit=5,stages=new[]{stage}}),ReadHeroes=_=>Task.FromResult(new[]{new DungeonHeroDto{instanceId="a",templateId="c1001",name="a",level=1,stars=3}}),ReadSquads=_=>Task.FromResult(saved),ReadEnemies=(_,__)=>Task.FromResult(Array.Empty<DungeonEnemyDto>()),SelectSquad=(_,__)=>Task.FromResult(saved),
                    SaveSquad=(row,_)=>{if(FailSave)throw new IOException("controlled save rejection");LastSaved=new DungeonSquadDto{number=row.number,name=row.name,heroInstanceIds=(string[])row.heroInstanceIds.Clone()};saved.squads[0]=LastSaved;return Task.FromResult(saved);},
                    AddSquad=_=>{Adds++;saved=new DungeonSquadsDto{selectedSquad=2,squads=saved.squads.Concat(new[]{new DungeonSquadDto{number=2,name="Added",heroInstanceIds=new string[4]}}).ToArray()};return Task.FromResult(saved);},CreateFormationRendering=(_,__,___)=>Task.FromResult(new FormationRendering{ShowTeam=ids=>Slots=(string[])ids.Clone()}),Start=(_,__,___)=>{Starts++;return Task.CompletedTask;},
                    BindEnergyChanges=(owner,change)=>{EnergyChanged+=change;owner.Add(()=>EnergyChanged-=change);}};
                await new DungeonReadyBinder(new DungeonReady(map),new Locale(),services,()=>Task.CompletedTask).OpenAsync(scope,stage);Canvas.ForceUpdateCanvases();
            }
            public void Click(string key)=>Ui.Require<GameButton>(key).onClick.Invoke();public void Dispose(){scope.Dispose();UnityEngine.Object.DestroyImmediate(root);}
        }
        sealed class Locale:ILocaleService{public string TextLocale=>"zh-CN";public string VoiceLocale=>"ja-JP";public event Action TextChanged{add{}remove{}}public void SelectText(string s){}public void SelectVoice(string s){}public string Resolve(string key)=>key=="tower.default_squad"?"Team{0}":key;}
    }
}
#endif
