#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class MerurinAttendancePresentationTests
    {
        private sealed class Prefabs : IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope) where T:Object
            {
                string name=address==HomeWindow.Address ? "HomeWindow" : "MerurinAttendance";
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Home/Res/Prefab/"+name+".prefab"));
            }
        }

        [UnityTest]
        public IEnumerator LoginStampsTodayAndHomeEventsReopensTheSameCalendar()
        {
            const string captureVariable="ASTRAL_ATTENDANCE_CAPTURE_DIR";
            var config=JObject.Parse(File.ReadAllText("Config/Attendance/merurin.json"));
            var itemRows=config["items"].ToDictionary(item=>(string)item["id"]);
            var state=new AttendanceCalendar { serviceDay="2026-11-29",canClaim=true,claimedDays=1,consecutiveDays=1,cycle=1,
                rewards=config["days"].Select((day,index)=>
                {
                    var item=itemRows[(string)day["itemId"]];
                    return new AttendanceReward {day=index+1,itemId=(string)day["itemId"],quantity=(int)day["quantity"],
                        icon=(string)item["icon"],name=(string)item["name"],description=(string)item["description"],rarity=(int)item["rarity"]};
                }).ToArray()};
            var labels=JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/arena-zh-hans.json"))["rows"]
                .ToDictionary(row=>(string)row["key"],row=>(string)row["text"]);
            var locale=new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>> { ["zh"]=labels },"zh","ja","ja");
            var root=new GameObject("Attendance presentation",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.matchWidthOrHeight=1;
            using var scope=new BindingScope(CancellationToken.None);
            BindingScope panel=null;
            var registry=new UIViewRegistry();registry.Register<HomeWindow>();registry.Register<MerurinAttendance>();
            var assets=new Prefabs();
            var art=AssetDatabase.LoadAssetAtPath<MerurinAttendanceArt>("Assets/Game/Modules/Home/Res/Attendance/MerurinAttendanceArt.asset");
            int grants=0,refreshes=0;
            BindingMap map=null;
            try
            {
                var home=registry.CreateAsync<HomeWindow>(assets,root.transform,scope).GetAwaiter().GetResult();
                var homeBinder=new HomeWindowBinder(home,locale,_=>Task.CompletedTask,_=>Task.CompletedTask,_=>Task.CompletedTask,null);
                homeBinder.OpenAttendance=_=>Open(false);
                homeBinder.OpenAsync(scope).GetAwaiter().GetResult();
                Open(true).GetAwaiter().GetResult();
                yield return null;
                Assert.That(grants,Is.EqualTo(1));
                Assert.That(refreshes,Is.EqualTo(1));
                Assert.That(map.Require<RawImage>("portrait").texture,Is.Not.Null);
                for(int i=1;i<=28;i++)
                {
                    var cell=map.Require<BindingMap>("day"+i);
                    Assert.That(cell.Require<GameObject>("stamp").activeSelf,Is.EqualTo(i<=2));
                    Assert.That(cell.Require<Image>("rewardIcon").sprite.name,Is.EqualTo(state.rewards[i-1].icon));
                }
                yield return MailPresentationTests.Frame(root,"login-day-2",2464,1200,captureVariable);
                map.Require<GameButton>("confirm").onClick.Invoke();
                yield return null;
                Assert.That(panel,Is.Null);
                Open(true).GetAwaiter().GetResult();
                Assert.That(panel,Is.Null,"The same account already claimed this service day.");
                home.Feature("events").onClick.Invoke();
                yield return null;
                Assert.That(panel,Is.Not.Null);
                map.Require<BindingMap>("day4").Require<GameButton>("inspect").onClick.Invoke();
                var tooltip=map.Require<BindingMap>("itemTooltip");
                Assert.That(tooltip.gameObject.activeInHierarchy);
                Assert.That(tooltip.Require<GameText>("tooltipName").text,Is.EqualTo(state.rewards[3].name));
                Assert.That(tooltip.Require<GameText>("tooltipBody").text,Is.EqualTo(state.rewards[3].description));
                yield return MailPresentationTests.Frame(root,"inspect-bookmarks",2464,1200,captureVariable);
                tooltip.Require<GameButton>("tooltipClose").onClick.Invoke();
                Assert.That(tooltip.gameObject.activeSelf,Is.False);
                map.Require<GameButton>("confirm").onClick.Invoke();
                Assert.That(panel,Is.Null);
                Assert.That(grants,Is.EqualTo(1));
            }
            finally { panel?.Dispose(); Object.Destroy(root); }

            async Task Open(bool automatic)
            {
                var shown=await MerurinAttendanceSession.OpenAsync(automatic,scope.Token,()=>Task.FromResult(state),day=>
                {
                    Assert.That(day,Is.EqualTo(state.serviceDay));
                    ++grants; ++state.claimedDays; ++state.consecutiveDays;state.canClaim=false;
                    return Task.FromResult(state);
                },()=>++refreshes);
                if(shown==null)return;
                panel=new BindingScope(scope.Token);
                var view=await registry.CreateAsync<MerurinAttendance>(assets,root.transform,panel);
                map=view.Root.GetComponent<BindingMap>();
                new MerurinAttendanceBinder().Open(view,shown,art,locale,panel,()=>
                { panel.Dispose();panel=null; },(tip,origin,reward)=>ItemTooltipBinder.Show(tip,origin,locale.Resolve("attendance.reward"),
                    reward.name,reward.description,375,string.Format(locale.Resolve("attendance.quantity"),reward.quantity)));
            }
        }
    }
}
#endif
