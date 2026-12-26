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
using AstralOath.Client.ChannelChat;
using AstralOath.Client.Arena;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using ChatView = AstralOath.Client.ChannelChat.ChannelChat;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ChannelSummonInformationTests
    {
        private const string Modules="Assets/Game/Modules/";
        [Serializable] private sealed class Labels { public Label[] rows; }
        [Serializable] private sealed class Label { public string key,text; }
        private sealed class Prefabs : IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope) where T : Object
            {
                string path=address==ArenaTower.Address?"Arena/Res/Prefab/ArenaTower":
                    address==ChatView.Address?"ChannelChat/Res/Prefab/ChannelChat":
                    address==HeroInformation.Address?"Home/Res/Prefab/HeroInformation":"Home/Res/Prefab/ArtifactInformation";
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(Modules+path+".prefab"));
            }
        }
        private sealed class Feed : IChannelChatApi
        {
            public Task<ChatPreferences> PreferencesAsync(CancellationToken token)=>Task.FromResult(new ChatPreferences{notifications=new ChatNotifications(),keywords=Array.Empty<string>()});
            internal readonly ChatMessage[] Messages = { Message("1","hero5","c1024"), Message("2","artifact5","efr02") };
            private static ChatMessage Message(string id,string kind,string template) => new ChatMessage
            {
                id=id,kind=kind,templateId=template,channel=1,createdAt=DateTime.UtcNow.AddMinutes(-2).ToString("O"),
                player=new ChatSender{id="other",displayName="圣剑多旺达",avatarId="c1001"}
            };
            public Task<ChatPage> ListAsync(int channel,string after,int wait,CancellationToken token) =>
                Task.FromResult(new ChatPage{channel=1,nextAfter=Messages.Last().id,messages=after=="0"?Messages:Array.Empty<ChatMessage>()});
            public Task<ChatPreferences> SavePreferencesAsync(ChatPreferenceRequest req,CancellationToken token)=>throw new NotSupportedException();
            public Task<ChatMessage> SendAsync(int channel,ChatSendRequest req,CancellationToken token)=>throw new NotSupportedException();
            public Task WatchAsync(int channel,Action changed,CancellationToken token)=>Task.Delay(Timeout.Infinite,token);
            public void Dispose(){}
        }

        // Set ASTRAL_SUMMON_CHAT_CAPTURE_DIR to retain 1920x1080 PNGs of each live state.
        [UnityTest]
        public IEnumerator IconLinksOpenCatalogWithoutOwningEitherReward()
        {
            var root=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Channel fixture"),typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            var cam=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Capture camera"),typeof(Camera)).GetComponent<Camera>();
            var canvas=root.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera;
            canvas.worldCamera=cam;
            canvas.planeDistance=1;
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color32(18,26,44,255);
            cam.cullingMask=1<<31;
            var size=ArenaReferenceCapture.Size(1920,1080);
            var target=RenderTexture.GetTemporary(size.x,size.y,24);
            cam.targetTexture=target;
            cam.enabled=false;
            var scaler=root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.matchWidthOrHeight=1;
            var scope=new BindingScope(default);
            using var towerWindows=new WindowCoordinator(scope.Token);
            var registry=new UIViewRegistry();
            var prefabs=new Prefabs();
            registry.Register<ChatView>();registry.Register<HeroInformation>();registry.Register<ArtifactInformation>();
            var labels=JsonUtility.FromJson<Labels>(File.ReadAllText(Modules+"Arena/Configs/arena-zh-hans.json")).rows.ToDictionary(x=>x.key,x=>x.text);
            var locale=new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>>{{"zh",labels}},"zh","ja","ja");
            var heroes=AssetDatabase.LoadAssetAtPath<HomeHeroArt>(Modules+"Home/Configs/HomeHeroArt.asset");
            var artifact=AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>(Modules+"Home/Configs/ArtifactArtCatalog.asset").Find("efr02");
            var hero=heroes.heroes.Single(h=>h.id=="c1024");
            registry.Register<ArenaTower>();
            var underlay=registry.CreateAsync<ArenaTower>(prefabs,root.transform,scope).GetAwaiter().GetResult();
            var towerData=JsonUtility.FromJson<TowerPageDto>(File.ReadAllText(TowerTable()));
            towerData.highestCleared=54;towerData.currentStage=55;towerData.rankId="master";
            foreach(var stage in towerData.stages){stage.cleared=stage.stage<55;stage.unlocked=stage.stage<=55;}
            var draftArt=AssetDatabase.LoadAssetAtPath<ArenaDraftArt>(Modules+"Arena/Configs/ArenaDraftArt.asset");
            var characterArt=global::AstralOath.Editor.TestCharacterArt.Open(scope);
            var tower=new ArenaTowerBinder(underlay,locale,towerWindows,_=>Task.FromResult(towerData),
                (stage,token)=>Task.FromResult(new TowerTeamDto()),_=>Task.FromResult(Array.Empty<TowerHeroDto>()),
                (stage,ids,token)=>Task.CompletedTask,characterArt,
                ()=>Task.CompletedTask,()=>Task.CompletedTask,()=>Task.CompletedTask,key=>{}, draftArt:draftArt);
            var underlayOpened=towerWindows.ShowPageAsync(tower.OpenAsync);
            while(!underlayOpened.IsCompleted)yield return null;
            underlayOpened.GetAwaiter().GetResult();
            var chat=registry.CreateAsync<ChatView>(prefabs,root.transform,scope).GetAwaiter().GetResult();
            var feed=new Feed();
            using var session=new ChannelChatSession(feed);
            var binder=new ChannelChatBinder(chat,scope,session,()=>{},k=>{},p=>{},characterArt:characterArt);
            binder.RewardIcon=(kind,id)=>kind=="artifact5"?artifact.combatIcon:null;
            binder.RewardName=(kind,id)=>kind=="hero5"?hero.name:artifact.template.Name;
            BindingScope detail=null;
            UIBaseView opened=null;
            void Close(){opened.Hide();detail.Dispose(); detail=null;}
            binder.RewardSelected=(kind,id)=>
            {
                detail=new BindingScope(scope.Token);
                if(kind=="hero5")
                {
                    Assert.That(id,Is.EqualTo(hero.id));
                    var v=registry.CreateAsync<HeroInformation>(prefabs,root.transform,detail).GetAwaiter().GetResult();
                    new HeroInformationBinder(v,hero,characterArt,locale,detail,Close);opened=v;
                }
                else
                {
                    Assert.That(id,Is.EqualTo(artifact.template.Id));
                    var v=registry.CreateAsync<ArtifactInformation>(prefabs,root.transform,detail).GetAwaiter().GetResult();
                    new ArtifactInformationBinder(v,artifact,locale,detail,Close);opened=v;
                }
            };
            try
            {
                var load=binder.OpenAsync(scope.Token);
                while(!load.IsCompleted)yield return null;
                load.GetAwaiter().GetResult();
                yield return null;
                var content=chat.Map.Require<ScrollRect>("messages").content;
                var visible=content.Cast<Transform>().Where(child=>child.gameObject.activeInHierarchy).ToArray();
                var messageNames=feed.Messages.Select(message=>NodeLabel.Format("Message "+message.id)).ToArray();
                Assert.That(visible.Length,Is.EqualTo(2));
                Assert.That(visible.Select(child=>child.name),Is.EqualTo(messageNames),"Visible rows must match the two DTOs in feed order.");
                var rows=visible.Select(child=>child.GetComponent<BindingMap>()).ToArray();
                Assert.That(rows[0].Require<GameText>("rewardText").text,Does.Contain(hero.name));
                var rewardLabel=rows[0].Require<GameText>("rewardText");
                Assert.That(rewardLabel.fontSize,Is.InRange(25f,26.5f));
                Assert.That(rows[0].Require<GameObject>("reward").GetComponent<RectTransform>().rect.height,Is.EqualTo(99f).Within(.5f));
                Canvas.ForceUpdateCanvases();
                var viewport=chat.Map.Require<ScrollRect>("messages").viewport;
                var corners=new Vector3[4];
                ((RectTransform)rows[1].Require<GameObject>("reward").transform).GetWorldCorners(corners);
                var gap=viewport.InverseTransformPoint(corners[0]).y-viewport.rect.yMin;
                Assert.That(gap,Is.InRange(-1f,18f),"Short history must end immediately above the input divider.");
                Frame("01-channel");
                rows[0].Require<GameButton>("rewardButton").onClick.Invoke();
                yield return null;
                var info=opened.Root.GetComponent<BindingMap>();
                var surface=info.Require<RawImage>("animated").rectTransform;
                var panel=(RectTransform)surface.parent;
                Assert.That(surface.rect.width,Is.GreaterThanOrEqualTo(panel.rect.width+2f*Mathf.Abs(surface.anchoredPosition.x)-.2f));
                Assert.That(info.Require<GameText>("name").text,Is.EqualTo(hero.name));
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(info.Require<Image>("imprintFormation").sprite),Is.EqualTo("hero_dedi_p_1234"));
                Assert.That(info.Require<GameText>("imprintLabel").text,Does.Contain("攻击力"));
                Assert.That(info.Require<GameText>("name").fontStyle,Is.EqualTo(TMPro.FontStyles.Normal));
                Assert.That(info.Require<GameText>("currentLevel").text,Does.Contain("<color=#C5C5C5>/50</color>"));
                yield return new WaitForSecondsRealtime(.20f);
                Frame("02-hero");
                var skillButton=info.Require<GameButton>("skill2");
                skillButton.onClick.Invoke();
                var panelRoot=opened.Root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle Inspection"));
                Assert.That(panelRoot.gameObject.activeSelf,Is.False,"Tapping a skill must leave its details closed.");
                var hold = skillButton.GetComponent<GameLongPress>();
                Assert.That(hold, Is.Not.Null);
                var pointer=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current){pointerId=7};
                hold.OnPointerDown(pointer);
                yield return new WaitForSecondsRealtime(.55f);
                Assert.That(opened.Root.GetComponentsInChildren<GameText>(false).Any(t=>t.text==hero.skills[2].name),Is.True);
                Assert.That(hero.skills[2].upgrades,Does.Contain("强化技能"));
                var effects=panelRoot.GetComponentsInChildren<BindingMap>(false)
                    .Where(m=>m.name=="SkillEffectPanel(Clone)").ToArray();
                Assert.That(effects.Select(m=>m.Require<GameText>("title").text),
                    Is.EquivalentTo(new[]{"无法强化","防御力降低"}));
                var rankNames=Enumerable.Range(1,6).Select(rank=>NodeLabel.Format("Upgrade rank "+rank)).ToArray();
                var upgradeRows=panelRoot.GetComponentsInChildren<GameText>(false)
                    .Where(label=>rankNames.Contains(label.name)).ToArray();
                Assert.That(upgradeRows.Length,Is.EqualTo(6));
                Assert.That(upgradeRows.Select(label=>label.name),Is.EqualTo(rankNames));
                Assert.That(upgradeRows.All(t=>((Color32)t.color).Equals(new Color32(136,136,136,255))),Is.True);
                Assert.That(upgradeRows.All(t=>t.fontSize==25f && t.fontSharedMaterial.IsKeywordEnabled("OUTLINE_ON")),Is.True);
                yield return new WaitForSecondsRealtime(.20f);
                Frame("03-hero-skill");
                hold.OnPointerUp(pointer);
                Assert.That(panelRoot.GetComponent<CanvasGroup>().interactable,Is.False);
                yield return new WaitForSecondsRealtime(.22f);
                Assert.That(panelRoot.gameObject.activeSelf,Is.False);
                Close();
                rows[1].Require<GameButton>("rewardButton").onClick.Invoke();
                yield return null;
                info=opened.Root.GetComponent<BindingMap>();
                Assert.That(info.Require<GameText>("name").text,Is.EqualTo(artifact.template.Name));
                Assert.That(info.Require<GameText>("description").richText,Is.True);
                Assert.That(info.Require<GameText>("description").text,Does.Contain("<color=#FFAA27>50%</color>"));
                yield return new WaitForSecondsRealtime(.20f);
                Frame("04-artifact");
                info.Require<GameButton>("story").onClick.Invoke();
                Assert.That(info.Require<GameText>("description").text,Is.EqualTo(locale.Resolve("home.artifacts.story.efr02")));
                Frame("04b-artifact-story");
                info.Require<GameButton>("zoom").onClick.Invoke();
                Assert.That(info.Require<GameObject>("painting").activeSelf,Is.True);
                var gesturePanel=info.Require<RectTransform>("gesturePanel");
                var gestureIcon=gesturePanel.Find(global::AstralOath.Client.Core.NodeLabel.Path("Information")).GetComponent<Image>();
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(gestureIcon.sprite),Is.EqualTo("cm_icon_etcinfor"));
                Assert.That(gesturePanel.GetComponent<Image>().color.a,Is.InRange(.17f,.23f));
                Assert.That(gestureIcon.color.a,Is.InRange(.36f,.44f));
                var gestureText=info.Require<GameText>("gestureHelp");
                Assert.That(gestureText.color.r,Is.EqualTo(gestureText.color.b).Within(.015f));
                Assert.That(gestureText.text,Does.Contain("滚动画面"));
                yield return new WaitForSecondsRealtime(.20f);
                Frame("05-artifact-painting");
                info.Require<GameButton>("rotate").onClick.Invoke();
                Assert.That(info.Require<RectTransform>("paintingPage").localEulerAngles.z,Is.EqualTo(90f).Within(.1f));
                Frame("06-artifact-rotated");
                info.Require<GameButton>("paintBack").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.22f);
                Assert.That(info.Require<GameObject>("painting").activeSelf,Is.False);
            }
            finally
            {
                detail?.Dispose();scope.Dispose();cam.targetTexture=null;
                RenderTexture.ReleaseTemporary(target);Object.DestroyImmediate(cam.gameObject);Object.DestroyImmediate(root);
            }

            void Frame(string name)
            {
                string directory=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CHAT_CAPTURE_DIR");
                if(string.IsNullOrEmpty(directory))return;
                Directory.CreateDirectory(directory);
                foreach(var t in root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
                Canvas.ForceUpdateCanvases();cam.Render();
                ArenaReferenceCapture.Measure(directory,name,root.transform,cam,target);
                var old=RenderTexture.active;var png=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=target;
                    png.ReadPixels(new Rect(0,0,target.width,target.height),0,0);png.Apply();
                    File.WriteAllBytes(Path.Combine(directory,name+".png"),png.EncodeToPNG());
                }
                finally{RenderTexture.active=old;Object.DestroyImmediate(png);}
            }
        }
        private static string TowerTable()
        {
            for(var dir=Directory.GetParent(Application.dataPath);dir!=null;dir=dir.Parent)
            {
                var path=Path.Combine(dir.FullName,"Config","ArenaTower","catalog.json");
                if(File.Exists(path))return path;
            }
            throw new FileNotFoundException("Config/ArenaTower/catalog.json");
        }
    }
}
#endif
