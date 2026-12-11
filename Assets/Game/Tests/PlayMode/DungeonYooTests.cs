#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonYooTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const BindingFlags Statics=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        const string CommonRoot="Assets/Game/Common/Res/Textures/DungeonBackdrops/";
        static readonly (string Address,string Path)[] Required={
            ("dungeons/menu","Assets/Game/Modules/Dungeons/Res/Prefab/DungeonMenu.prefab"),
            ("dungeons/ready","Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab"),
            ("dungeons/reward","Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReward.prefab"),
            ("dungeons/art","Assets/Game/Modules/Dungeons/Res/DungeonArt.asset"),
            ("common/team-formation","Assets/Game/Common/Res/Prefab/TeamFormation.prefab")
        };

        [UnityTest,Timeout(180000),Explicit("Requires an isolated Yoo runtime, complete Foundation inputs and an explicit ASTRAL_DUNGEON_YOO output directory.")]
        public IEnumerator ProductionDungeonClosureUsesRealEditorServiceAndReleasesHandles()
        {
            var task=RunActual();
            while(!task.IsCompleted)yield return null;
            task.GetAwaiter().GetResult();
        }

        async Task RunActual()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_YOO");
            Assert.That(string.IsNullOrWhiteSpace(output),Is.False,"Set an explicit D-drive artifact output directory.");
            Assert.That(Path.GetPathRoot(Path.GetFullPath(output))?.Replace('/','\\'),Is.EqualTo("D:\\").IgnoreCase);
            output=Path.Combine(output,"Run"+DateTime.UtcNow.ToString("MMddHHmmss")+Guid.NewGuid().ToString("N").Substring(0,6));
            Directory.CreateDirectory(output);
            var report=new JObject { ["status"]="Running",["mode"]="Production YooAssetService Foundation EditorSimulate; real IAssetService, no fake service/manifest/package",
                ["limits"]="Five production addresses, instantiated inactive prefab binding contracts, actual nested TeamFormation source GUID, seven referenced original PNGs. No HTTP, scene load, native AssetBundles, graphics/audio/distribution acceptance. Full Foundation collector prerequisites remain authoritative; missing declarations must fail rather than be removed." };
            var identities=new JArray();report["loaded"]=identities;
            IDisposable owner=null;BindingScope scope=null;GameObject host=null;Type sdk=null;
            try
            {
                sdk=Find("YooAsset.YooAssets","YooAsset");
                Assert.That(Initialized(sdk),Is.False,"Use an isolated process; never take over another production Yoo owner.");
                Assert.That(AssetBundle.GetAllLoadedAssetBundles().Any(),Is.False,"This probe only releases its own runtime and handles.");
                report["sceneIdentityOnly"]=ReadSceneIdentity();
                var service=Find("AstralOath.Client.Bootstrap.YooAssetService","AstralOath.Client.Bootstrap");
                report["provider"]=service.AssemblyQualifiedName;
                owner=NewOwner(service);
                using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(150));
                await Finished((Task)service.GetMethod("InitializeAsync",Members,null,new[]{typeof(CancellationToken),typeof(string)},null)
                    .Invoke(owner,new object[]{deadline.Token,null}),"production EditorSimulate initialization",35);
                Assert.That((bool)Field(owner,"editorSimulate"),Is.True);
                var package=Field(owner,"package");var manager=Field(package,"_resourceManager");
                report["playModeType"]=Field(package,"_playModeImpl").GetType().FullName;
                int baseline=HandleCount(manager);Assert.That(baseline,Is.Zero);report["baselineHandles"]=baseline;
                var assets=owner as IAssetService;Assert.That(assets,Is.Not.Null);
                scope=new BindingScope(deadline.Token);
                var loaded=new Dictionary<string,Object>(StringComparer.Ordinal);
                foreach(var row in Required)
                {
                    Assert.That(ConfiguredAddress(row.Path),Is.EqualTo(row.Address),"The actual HomeArenaAddressRule route changed.");
                    var task=assets.LoadAsync<Object>(row.Address,scope);
                    await Finished(task,row.Address,25);var value=await task;
                    Assert.That(value,Is.Not.Null,row.Address);
                    string expected=ReadGuid(Resolve(row.Path)+".meta");
                    Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long localId),Is.True);
                    Assert.That(guid,Is.EqualTo(expected),row.Address);Assert.That(localId,Is.Not.Zero);
                    loaded.Add(row.Address,value);identities.Add(new JObject { ["address"]=row.Address,["guid"]=guid,["fileID"]=localId,["type"]=value.GetType().FullName });
                }
                Assert.That(loaded.Count,Is.EqualTo(5));Assert.That(HandleCount(manager),Is.GreaterThanOrEqualTo(5));
                host=new GameObject("DungeonYooProbe");host.SetActive(false);
                foreach(string address in new[]{"dungeons/menu","dungeons/ready","dungeons/reward","common/team-formation"})
                {
                    var prefab=loaded[address] as GameObject;Assert.That(prefab,Is.Not.Null,address);
                    prefab.GetComponent<BindingMap>().Validate();
                    var instance=Object.Instantiate(prefab,host.transform);var map=instance.GetComponent<BindingMap>();
                    Assert.That(map,Is.Not.Null,address);map.Validate();
                    if(address=="dungeons/menu")new DungeonMenu(map).Validate();
                    else if(address=="dungeons/ready")new DungeonReady(map).Validate();
                    else if(address=="dungeons/reward")new DungeonReward(map).Validate();
                    else new TeamFormation(map).Validate();
                }
                var ready=(GameObject)loaded["dungeons/ready"];
                var formation=ready.GetComponent<BindingMap>().Require<BindingMap>("formation");
                var original=PrefabUtility.GetCorrespondingObjectFromSource(formation.gameObject);
                Assert.That(original,Is.Not.Null,"The Ready formation must be a real nested prefab, not a copied hierarchy.");
                string teamGuid=ReadGuid(Resolve(Required[4].Path)+".meta");
                Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string nestedGuid,out long nestedId),Is.True);
                Assert.That(nestedGuid,Is.EqualTo(teamGuid));Assert.That(nestedId,Is.Not.Zero);
                Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(loaded["common/team-formation"],out string directGuid,out long directId),Is.True);
                Assert.That(directGuid,Is.EqualTo(nestedGuid));Assert.That(directId,Is.EqualTo(nestedId));
                report["sharedFormation"]=new JObject { ["nestedGuid"]=nestedGuid,["directGuid"]=directGuid,["fileID"]=nestedId };
                report["backgrounds"]=CheckBackgrounds((DungeonUiArt)loaded["dungeons/art"]);
                Object.DestroyImmediate(host);host=null;loaded.Clear();
                scope.Dispose();scope=null;
                Assert.That(HandleCount(manager),Is.EqualTo(baseline),"The real five Yoo handles must be released by the binding scope.");
                await Finished(((IAssetCleanup)owner).CleanupAsync(),"production unused-resource cleanup",35);
                Assert.That(HandleCount(manager),Is.EqualTo(baseline));report["releasedHandles"]=HandleCount(manager);
                owner.Dispose();owner=null;Assert.That(Initialized(sdk),Is.False);
                report["status"]="Passed";
            }
            catch(Exception error)
            {
                report["status"]="Failed";report["error"]=error.ToString();throw;
            }
            finally
            {
                try { if(host)Object.DestroyImmediate(host);scope?.Dispose(); }
                finally
                {
                    try { owner?.Dispose(); }
                    finally
                    {
                        report["sdkInitializedAfterFinally"]=sdk!=null&&Initialized(sdk);
                        File.WriteAllText(Path.Combine(output,"Receipt.json"),report.ToString()+"\n");
                    }
                }
            }
        }

        static JArray CheckBackgrounds(DungeonUiArt art)
        {
            Assert.That(art,Is.Not.Null);Assert.That(art.stageBackdrops.Length,Is.EqualTo(7));
            var source=JObject.Parse(ReadText(Resolve(CommonRoot+"Source.json")));
            var rows=(JArray)source["entries"];Assert.That(rows.Count,Is.EqualTo(7));
            CollectionAssert.AreEquivalent(rows.Select(r=>(string)r["id"]).ToArray(),art.stageBackdrops.Select(r=>r.id).ToArray());
            Assert.That(art.stageBackdrops.Select(r=>r.image).Distinct().Count(),Is.EqualTo(7));
            var result=new JArray();var allGuids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var row in rows)
            {
                string id=(string)row["id"],path=Resolve(CommonRoot+(string)row["file"]);
                var image=art.StageBackdrop(id);Assert.That(image,Is.Not.Null,id);Assert.That(image.texture,Is.Not.Null,id);
                Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(image,out string guid,out long fileId),Is.True);
                Assert.That(guid,Is.EqualTo(ReadGuid(path+".meta")));Assert.That(allGuids.Add(guid),Is.True);
                Assert.That(image.rect,Is.EqualTo(new Rect(0,0,(int)row["width"],(int)row["height"])));
                Assert.That(image.texture.width,Is.EqualTo((int)row["width"]));Assert.That(image.texture.height,Is.EqualTo((int)row["height"]));
                Assert.That(AssetDatabase.GetAssetPath(image.texture),Is.EqualTo(path),"A whole backdrop must be the original PNG, not a packed UI atlas.");
                string sha=Hash(ReadBytes(path));Assert.That(sha,Is.EqualTo((string)row["sourceSha256"]));Assert.That(sha,Is.EqualTo((string)row["outputSha256"]));
                result.Add(new JObject { ["typeId"]=id,["guid"]=guid,["fileID"]=fileId,["width"]=image.texture.width,["height"]=image.texture.height,["sha256"]=sha });
            }
            return result;
        }

        static JObject ReadSceneIdentity()
        {
            const string path="Assets/Game/Modules/BattleScene/Scenes/BattleScene.unity";
            Assert.That(ConfiguredAddress(path),Is.EqualTo("battle/online-scene"));
            string physical=Resolve(path),text=ReadText(physical),script=ReadGuid(Resolve("Assets/Game/Modules/BattleScene/Scripts/BattleHudPreview.cs")+".meta");
            var components=Regex.Matches(text,@"(?ms)^--- !u!114 &[^\r\n]+\r?\n(.*?)(?=^---|\z)").Cast<Match>()
                .Where(m=>Regex.IsMatch(m.Groups[1].Value,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+script+@", type: 3\}\r?$")).ToArray();
            Assert.That(components.Length,Is.EqualTo(1));
            var result=new JObject { ["address"]="battle/online-scene",["guid"]=ReadGuid(physical+".meta"),["sourceSha256"]=Hash(ReadBytes(physical)),["loaded"]=false };
            foreach(string field in new[]{"monsters","waveArt"})
            {
                var match=Regex.Match(components[0].Groups[1].Value,@"(?m)^  "+field+@": \{fileID: 11400000, guid: ([0-9a-f]{32}), type: 2\}\r?$");
                Assert.That(match.Success,Is.True,"Production BattleHudPreview "+field+" reference is required.");
                string referenced=AssetDatabase.GUIDToAssetPath(match.Groups[1].Value);
                Assert.That(string.IsNullOrEmpty(referenced),Is.False,field);Assert.That(File.Exists(Native(referenced)),Is.True,field);
                result[field+"Guid"]=match.Groups[1].Value;result[field+"Path"]=referenced;
            }
            return result;
        }

        static async Task Finished(Task task,string phase,int seconds)
        {
            using var timer=new CancellationTokenSource();var delay=Task.Delay(TimeSpan.FromSeconds(seconds),timer.Token);
            if(await Task.WhenAny(task,delay)!=task)throw new TimeoutException(phase+" exceeded its finite probe deadline.");
            timer.Cancel();await task;
        }
        static Type Find(string name,string assembly)=>Type.GetType(name+", "+assembly,false)
            ??AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(name)).FirstOrDefault(t=>t!=null)
            ??throw new InvalidOperationException("Actual production type unavailable: "+name);
        static IDisposable NewOwner(Type type)
        {
            try{return (IDisposable)type.GetConstructor(new[]{typeof(string)}).Invoke(new object[]{"Foundation"});}
            catch(TargetInvocationException error){ExceptionDispatchInfo.Capture(error.InnerException).Throw();throw;}
        }
        static bool Initialized(Type sdk)=>(bool)sdk.GetProperty("Initialized",Statics).GetValue(null);
        static object Field(object owner,string name)
        {
            for(var type=owner.GetType();type!=null;type=type.BaseType)
            {
                var field=type.GetField(name,Members|BindingFlags.DeclaredOnly);if(field!=null)return field.GetValue(owner);
            }
            throw new MissingFieldException(owner.GetType().FullName,name);
        }
        static int HandleCount(object manager)
        {
            var providers=(IDictionary)Field(manager,"ProviderDic");
            return providers.Values.Cast<object>().Sum(p=>(int)Field(p,"_handles").GetType().GetProperty("Count").GetValue(Field(p,"_handles")));
        }
        static string ConfiguredAddress(string path)=>(string)Find("AstralOath.Editor.ArenaUiBuilder","AstralOath.Client.Editor").GetMethod("AddressFor",Statics).Invoke(null,new object[]{Resolve(path)});
        static string Resolve(string path)=>(string)Find("AstralOath.Editor.AssetNamePaths","AstralOath.Client.Editor").GetMethod("Resolve",Statics).Invoke(null,new object[]{path});
        static string ReadGuid(string path)
        {
            var match=Regex.Match(ReadText(path),@"(?m)^guid: ([0-9a-f]{32})\r?$");Assert.That(match.Success,Is.True,path);return match.Groups[1].Value;
        }
        static string Native(string path)=>Path.Combine(Path.GetDirectoryName(Application.dataPath),path);
        static string ReadText(string path)=>File.ReadAllText(Native(path));
        static byte[] ReadBytes(string path)=>File.ReadAllBytes(Native(path));
        static string Hash(byte[] bytes)
        {
            using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
    }
}
#endif
