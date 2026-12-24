#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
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
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class MerurinAttendancePresentationTests
    {
        // 检验首次打开、奖励音效和关闭释放。无参数，返回 IEnumerator 逐帧等待，设置抓图目录时以录屏中的第五日为样本。
        [UnityTest,Timeout(60000)]
        public IEnumerator FirstInactiveCalendarOpenPlaysGreetingAndNewClaimAddsOnlyOneCue()
        {
            const string captureVariable="ASTRAL_ATTENDANCE_FOLLOW_CAPTURE";
            var labels=JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/arena-zh-hans.json"))["rows"]
                .ToDictionary(row=>(string)row["key"],row=>(string)row["text"]);
            var locale=new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>>{["zh"]=labels},"zh","ja","ja");
            var root=new GameObject("CalendarFirstOpen",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            var art=AssetDatabase.LoadAssetAtPath<MerurinAttendanceArt>("Assets/Game/Modules/Home/Res/Attendance/MerurinAttendanceArt.asset");
            var provider=typeof(UiAudioPlayback).GetProperty("AcquireClipLease",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public);
            var priorLease=(Func<AudioClip,Action>)provider.GetValue(null);
            int greetings=0,claims=0,releases=0;
            UiAudioPlayback.AcquireClipLease=clip=>
            {
                var old=priorLease?.Invoke(clip);
                bool greeting=art.courierVoices.Contains(clip),claim=art.claimCues.Contains(clip);
                if(greeting)greetings++;if(claim)claims++;
                return ()=>{old?.Invoke();if(greeting||claim)releases++;};
            };
            var initial=Object.FindObjectsOfType<UiAudioPlayback>().ToHashSet();
            string folder=Environment.GetEnvironmentVariable(captureVariable);
            bool capture=!string.IsNullOrEmpty(folder);
            using var lifetime=new BindingScope(CancellationToken.None);BindingScope opening=null;
            var calendar=new AttendanceCalendar{serviceDay="2026-12-02",canClaim=true,claimedDays=2,consecutiveDays=2,cycle=1,
                rewards=Enumerable.Range(1,28).Select(day=>new AttendanceReward{day=day,itemId="bookmarks",icon="token_ticket_rare",quantity=10,rarity=3,name="Fixture",description="Fixture"}).ToArray()};
            if(capture)
            {
                // 仅供视觉回归。录屏的数量与当前服务端加倍后的签到表不同。
                calendar.claimedDays=calendar.consecutiveDays=4;
                var week=new (string id,string icon,int count)[]{
                    ("leif","token_light",2),("gold","token_gold",100000),("ma_est4e","icon_eq_stone_equip_2",3),
                    ("bookmarks","token_ticket_rare",10),("ma_moragora1","ma_moragora1",1),("skystones","token_crystal",100),
                    ("ma_elemental_2","ma_elemental_2",4)};
                foreach(var day in calendar.rewards)
                {
                    (day.itemId,day.icon,day.quantity)=day.day switch
                    {
                        11 or 25=>("mysticMedals","token_ticket_special",50),
                        14=>("sp_artibox_3","sp_artibox_3",1),
                        21=>("sp_herobox_3","sp_herobox_3",1),
                        28=>("galaxyBookmarks","token_ticket_moon",5),
                        _=>week[(day.day-1)%7]
                    };
                    day.rarity=ItemFrames.Grade(day.itemId);
                }
            }
            try
            {
                Assert.That(art.icons.All(icon=>icon),Is.True,"Regenerated source icons must be complete before testing caller audio.");
                var registry=new UIViewRegistry();registry.Register<HomeWindow>();registry.Register<MerurinAttendance>();var assets=new Prefabs();
                var home=registry.CreateAsync<HomeWindow>(assets,root.transform,lifetime).GetAwaiter().GetResult();
                new HomeWindowBinder(home,locale,_=>Task.CompletedTask,_=>Task.CompletedTask,_=>Task.CompletedTask,null).OpenAsync(lifetime).GetAwaiter().GetResult();
                opening=new BindingScope(lifetime.Token);
                var first=registry.CreateAsync<MerurinAttendance>(assets,root.transform,opening).GetAwaiter().GetResult();
                Assert.That(first.Root.activeSelf,Is.False,"The registry's real first open begins inactive.");
                first.Root.GetComponent<BindingMap>().Require<AudioSource>("audio").mute=true;
                new MerurinAttendanceBinder().Open(first,calendar,art,locale,opening,()=>{},(_,__,___)=>{},false);
                Assert.That(greetings,Is.EqualTo(1),"The actual Binder must show the AudioSource owner before playing the first greeting.");
                Assert.That(claims,Is.Zero,"A view of unclaimed data alone cannot invent a grant cue.");
                yield return new WaitForSecondsRealtime(.35f);
                yield return MailPresentationTests.Frame(root,"merurin-unclaimed",2464,1200,captureVariable);
                opening.Dispose();opening=null;
                yield return new WaitForSecondsRealtime(UiAudioPlayback.FadeSeconds+.15f);
                Assert.That(releases,Is.EqualTo(1));
                calendar.claimedDays=calendar.consecutiveDays=capture?5:3;calendar.canClaim=false;
                opening=new BindingScope(lifetime.Token);
                var claimed=registry.CreateAsync<MerurinAttendance>(assets,root.transform,opening).GetAwaiter().GetResult();
                claimed.Root.GetComponent<BindingMap>().Require<AudioSource>("audio").mute=true;
                new MerurinAttendanceBinder().Open(claimed,calendar,art,locale,opening,()=>{},(_,__,___)=>{},true);
                Assert.That(greetings,Is.EqualTo(2));Assert.That(claims,Is.EqualTo(1));
                var map=claimed.Root.GetComponent<BindingMap>();var stamp=map.Require<BindingMap>("day"+calendar.claimedDays).Require<GameObject>("stamp");
                float deadline=Time.realtimeSinceStartup+5;
                while(!stamp.activeSelf&&Time.realtimeSinceStartup<deadline)yield return null;
                Assert.That(stamp.activeSelf,Is.True);
                yield return MailPresentationTests.Frame(root,"merurin-claim",2464,1200,captureVariable);
                var effect=map.Require<MerurinClaimEffect>("claimEffect");
                deadline=Time.realtimeSinceStartup+10;
                while(effect.enabled&&Time.realtimeSinceStartup<deadline)yield return null;
                Assert.That(effect.enabled,Is.False,"The stable claimed-state frame must follow the actual effect completion.");
                yield return null;yield return null;
                Assert.That(stamp.activeSelf,Is.True);
                yield return MailPresentationTests.Frame(root,"merurin-claimed-stable",2464,1200,captureVariable);
                opening.Dispose();opening=null;
                yield return new WaitForSecondsRealtime(UiAudioPlayback.FadeSeconds+.15f);
                Assert.That(releases,Is.EqualTo(3));
                Assert.That(Object.FindObjectsOfType<UiAudioPlayback>().Where(value=>!initial.Contains(value)),Is.Empty);
                if(capture)global::System.IO.File.WriteAllText(Path.Combine(folder,"CalendarReceipt.json"),
                    "{\"fixture\":\"actual registry and Binder with in-memory calendars\",\"realServiceWrites\":0,\"firstOpenGreeting\":1,\"claimCue\":1,\"released\":3,\"stableClaimedStateCaptured\":true,\"listeningVerified\":false}");
            }
            finally
            {
                opening?.Dispose();lifetime.Dispose();UiAudioPlayback.AcquireClipLease=priorLease;
                foreach(var audio in Object.FindObjectsOfType<UiAudioPlayback>().Where(value=>!initial.Contains(value)))Object.DestroyImmediate(audio.gameObject);
                Object.DestroyImmediate(root);
            }
        }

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
            // A client test consumes the endpoint shape and can also display a captured GET response.
            // It must have no dependency on the database bootstrap or its day assignments.
            var fixture = Environment.GetEnvironmentVariable("ASTRAL_ATTENDANCE_CALENDAR_RESPONSE");
            var state=new AttendanceCalendar { serviceDay="2026-11-29",canClaim=true,claimedDays=1,consecutiveDays=1,cycle=1,
                rewards=string.IsNullOrEmpty(fixture)
                    ? Enumerable.Range(1,28).Select(day=>new AttendanceReward {
                        day=day, quantity=day==2?100000:day==11?50:10, rarity=3,
                        icon=day==2?"token_gold":day==11?"token_ticket_special":"token_ticket_rare",
                        name=day==2?"金币":"誓约书签", description="测试服务端说明", itemId=day==2?"gold":"bookmarks"}).ToArray()
                    : JsonUtility.FromJson<AttendanceCalendar>(File.ReadAllText(fixture)).rewards };
            var labels=JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/arena-zh-hans.json"))["rows"]
                .ToDictionary(row=>(string)row["key"],row=>(string)row["text"]);
            var locale=new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>> { ["zh"]=labels },"zh","ja","ja");
            var root=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Attendance presentation"),typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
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
                var effect = map.Require<MerurinClaimEffect>("claimEffect");
                Assert.That(effect.isActiveAndEnabled);
                var today=map.Require<BindingMap>("day2");
                yield return ClaimFlash(root.GetComponent<Canvas>(),effect,today,captureVariable);
                var deadline=Time.realtimeSinceStartup+20f;
                while(effect.enabled && Time.realtimeSinceStartup<deadline) yield return null;
                Assert.That(effect.enabled,Is.False);
                Assert.That(grants,Is.EqualTo(1));
                Assert.That(refreshes,Is.EqualTo(1));
                Assert.That(map.Require<RawImage>("portrait").texture,Is.Not.Null);
                for(int i=1;i<=28;i++)
                {
                    var cell=map.Require<BindingMap>("day"+i);
                    Assert.That(cell.Require<GameObject>("stamp").activeSelf,Is.EqualTo(i<=2));
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(cell.Require<Image>("rewardIcon").sprite),Is.EqualTo(state.rewards[i-1].icon));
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
                Assert.That(map.Require<MerurinClaimEffect>("claimEffect").enabled,Is.False,"Revisiting cannot replay a grant.");
                var day4 = map.Require<BindingMap>("day4").Require<GameButton>("inspect");
                var press = day4.GetComponent<GameLongPress>();
                var pointer = new PointerEventData(EventSystem.current) {button=PointerEventData.InputButton.Left};
                press.OnPointerDown(pointer);
                press.OnPointerUp(pointer);
                day4.onClick.Invoke();
                var tooltip=map.Require<BindingMap>("itemTooltip");
                Assert.That(tooltip.gameObject.activeSelf,Is.False,"A tap must not inspect a reward.");
                press.OnPointerDown(pointer);
                yield return new WaitForSecondsRealtime(.55f);
                Assert.That(tooltip.gameObject.activeInHierarchy);
                Assert.That(tooltip.Require<GameText>("tooltipName").text,Is.EqualTo(state.rewards[3].name));
                Assert.That(tooltip.Require<GameText>("tooltipBody").text,Is.EqualTo(state.rewards[3].description));
                yield return new WaitForSecondsRealtime(.20f);
                yield return MailPresentationTests.Frame(root,"inspect-bookmarks",2464,1200,captureVariable);
                press.OnPointerUp(pointer);
                var opacity=tooltip.GetComponent<CanvasGroup>();
                Assert.That(opacity.interactable,Is.False);
                Assert.That(tooltip.gameObject.activeSelf,Is.True,"Releasing the reward keeps the visible card for its fade.");
                Assert.That(opacity.alpha,Is.GreaterThan(0f));
                yield return new WaitForSecondsRealtime(.16f);
                // The player loop resumes the CanvasGroup fade and deactivates the root after the coroutine phase.
                for(int frame=0;frame<3 && tooltip.gameObject.activeSelf;frame++)yield return null;
                Assert.That(opacity.alpha,Is.Zero);
                Assert.That(tooltip.gameObject.activeSelf,Is.False);
                map.Require<GameButton>("confirm").onClick.Invoke();
                Assert.That(panel,Is.Null);
                Assert.That(grants,Is.EqualTo(1));
            }
            finally { panel?.Dispose(); Object.Destroy(root); }

            async Task Open(bool automatic)
            {
                bool received = false;
                var shown=await MerurinAttendanceSession.OpenAsync(automatic,scope.Token,()=>Task.FromResult(state),day=>
                {
                    Assert.That(day,Is.EqualTo(state.serviceDay));
                    ++grants; ++state.claimedDays; ++state.consecutiveDays;state.canClaim=false;
                    return Task.FromResult(state);
                },()=>{ ++refreshes; received=true; });
                if(shown==null)return;
                panel=new BindingScope(scope.Token);
                var view=await registry.CreateAsync<MerurinAttendance>(assets,root.transform,panel);
                map=view.Root.GetComponent<BindingMap>();
                new MerurinAttendanceBinder().Open(view,shown,art,locale,panel,()=>
                { panel.Dispose();panel=null; },(tip,origin,reward)=>ItemTooltipBinder.Show(tip,origin,locale.Resolve("attendance.reward"),
                    reward.name,reward.description,375,string.Format(locale.Resolve("attendance.quantity"),reward.quantity),preferRight:true),received);
            }
        }

        private static IEnumerator ClaimFlash(Canvas canvas,MerurinClaimEffect effect,BindingMap day,string captureVariable)
        {
            var camera=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Calendar reward capture"),typeof(Camera)).GetComponent<Camera>();
            var target=RenderTexture.GetTemporary(2464,1200,24);
            var previous=RenderTexture.active;
            var buffer=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            var directory=Environment.GetEnvironmentVariable(captureVariable);
            try
            {
                camera.targetTexture=target;
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=Color.black;
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;
                canvas.planeDistance=1;
                var stamp=day.Require<GameObject>("stamp");
                var icon=day.Require<Image>("rewardIcon").rectTransform;
                var deadline=Time.realtimeSinceStartup+10f;
                while(!stamp.activeSelf && Time.realtimeSinceStartup<deadline) yield return null;
                Assert.That(effect.enabled && stamp.activeSelf,"The stamp must be revealed during the flash.");
                Canvas.ForceUpdateCanvases();
                Vector2 center=RectTransformUtility.WorldToScreenPoint(camera,icon.TransformPoint(icon.rect.center));
                int x=Mathf.Clamp(Mathf.RoundToInt(center.x)-70,0,target.width-140);
                int y=Mathf.Clamp(Mathf.RoundToInt(center.y)-70,0,target.height-140);
                var bright=Capture("claim-flash");
                var geometry=effect.canvasRenderer.GetMesh();
                Assert.That(geometry,Is.Not.Null,"Calendar flash requires a submitted Canvas mesh.");
                Assert.That(geometry.vertexCount,Is.GreaterThanOrEqualTo(4),"Calendar flash mesh has no geometry.");
                string meshDescription=$"{geometry.vertexCount} vertices, mesh bounds {geometry.bounds}, graphic {effect.rectTransform.rect}, root {canvas.pixelRect}, " +
                    $"canvasCull={effect.canvasRenderer.cull}, graphicDepth={effect.depth}, atlas={effect.mainTexture}, shader={effect.material.shader.name}, center={center}, " +
                    $"first vert={geometry.vertices[0]}, color={geometry.colors32[0]}, uv={geometry.uv[0]}";
                effect.enabled=false;
                var clean=Capture("claim-without-flash");
                effect.enabled=true;
                int changed=0,clipped=0;
                for(int i=0;i<bright.Length;i++)
                {
                    if(Mathf.Max(bright[i].r-clean[i].r,bright[i].g-clean[i].g)*255f>25f)changed++;
                    if(Mathf.Min(bright[i].r,bright[i].g,bright[i].b)>=247f/255f)clipped++;
                }
                Assert.That(changed,Is.GreaterThan(500),"The visible flash must brighten the actual rewarded-cell pixels. " + meshDescription);
                Assert.That(clipped,Is.LessThan(1400),"The flash may highlight the frame but must keep the actual item visible. " + meshDescription);

                Color[] Capture(string name)
                {
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    RenderTexture.active=target;
                    buffer.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                    buffer.Apply();
                    if(!string.IsNullOrEmpty(directory))
                    {
                        Directory.CreateDirectory(directory);
                        File.WriteAllBytes(Path.Combine(directory,name+".png"),buffer.EncodeToPNG());
                    }
                    return buffer.GetPixels(x,y,140,140);
                }
            }
            finally
            {
                canvas.renderMode=RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera=null;
                camera.targetTexture=null;
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(buffer);
                Object.Destroy(camera.gameObject);
            }
        }
    }
}
#endif
