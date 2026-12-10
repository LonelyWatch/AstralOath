#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class HeroUiYooLoadTests
    {
        const string Hero = "c1001";
        const string SharedAddress = "character/ui/sprite/92600f9bb7e552ef9707afb242624ba4";
        const string CharacterRoot = "Assets/Game/Modules/CharacterPresentation/Res/Characters/";
        readonly JArray samples = new JArray(), closures = new JArray();
        object package, manager;

        [UnityTest, Timeout(360000)]
        public IEnumerator IndexedUsesHaveIsolatedFoundationBundlesAndReleaseTheirRealHandles()
        {
            var task = Check();
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        async Task Check()
        {
            var project = Directory.GetParent(Application.dataPath);
            var main = project.Parent?.Name == ".artifacts" ? project.Parent.Parent : project;
            var folder = Environment.GetEnvironmentVariable("ASTRAL_HERO_ART_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(folder))
                folder = Path.Combine(main.FullName,".artifacts","HeroRelease","HeroArtReview20261210","Home","Yoo");
            Directory.CreateDirectory(folder);
            string output = Path.Combine(folder,"YooLoad-" + Guid.NewGuid().ToString("N") + ".json");
            var report = new JObject { ["mode"]="Foundation EditorSimulate", ["samples"]=samples, ["buildMapClosures"]=closures,
                ["dependencySource"]="Foundation CreateBuildMap(false), including atlas dependencies",
                ["measurement"]="SDK provider references and handles; editor textures and player GPU memory are unmeasured." };
            try
            {
                Assert.That((bool)Type.GetType("YooAsset.YooAssets, YooAsset",true).GetProperty("Initialized").GetValue(null),Is.False,"Run in an isolated PlayMode process.");
                using var service = new YooAssetService();
                using var login = new BindingScope(default);
                await service.InitializeAsync(login.Token,null);
                package = YooLifeProbe.Field(service,"package");
                manager = YooLifeProbe.Field(package,"_resourceManager");
                report["packageVersion"]=(string)YooLifeProbe.Call(package,"GetPackageVersion");
                var filesystems=(IEnumerable)YooLifeProbe.Field(YooLifeProbe.Field(package,"_playModeImpl"),"FileSystems");
                Assert.That(filesystems.Cast<object>().Any(f=>f.GetType().FullName=="YooAsset.DefaultEditorFileSystem"),Is.True);
                CharacterArtIndex index;
                var addresses = new HashSet<string>(StringComparer.Ordinal) { CharacterArtIndex.Address };
                var members = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var owner = new BindingScope(login.Token))
                {
                    var text=await service.LoadAsync<TextAsset>(CharacterArtIndex.Address,owner);
                    index=CharacterArtIndex.Parse(text.text);
                    var rows=(JArray)JObject.Parse(text.text)["heroes"];
                    Assert.That(rows.Count,Is.GreaterThanOrEqualTo(150));
                    string bucket=index.Get(Hero).thumbnailGroupAddress;
                    foreach (var row in rows)
                    {
                        var item=index.Get((string)row["id"]);
                        if (item.thumbnailGroupAddress==bucket) members.Add(item.id);
                        foreach(string address in new[]{item.thumbnailGroupAddress,item.cardAddress,item.wideAddress,item.detailAddress,item.modelAddress,item.portraitAddress})
                            addresses.Add(address);
                        foreach(var skill in item.skills) addresses.Add(skill.address);
                    }
                    foreach(string address in addresses)
                        Assert.That((bool)YooLifeProbe.Call(package,"CheckLocationValid",address),Is.True,address);
                    report["indexedHeroes"]=rows.Count;
                    report["verifiedLocations"]=addresses.Count;
                    AssertLive("index",CharacterArtIndex.Address,1);
                }
                AssertReleased("index closed");
                var art=await CharacterUiArt.CreateAsync(service,login);
                var hero=index.Get(Hero);
                var normal=hero.skills.Single(s=>s.id=="c1001.s1" && s.variant=="normal");
                foreach(string id in new[]{"c3015","c3035"})
                    Assert.That(index.Get(id).skills.Single(s=>s.id==id+".s2" && s.variant=="normal").address,Is.EqualTo(SharedAddress));

                using (var owner=new BindingScope(login.Token))
                {
                    var thumbs=await art.AcquireThumbnailsAsync(new[]{Hero},owner);
                    Assert.That(thumbs.Get(Hero),Is.Not.Null);
                    Assert.That(thumbs.Get("c1002"),Is.Null);
                    AssertLive("thumbnail",hero.thumbnailGroupAddress,1);
                }
                AssertReleased("thumbnail closed");
                using (var owner=new BindingScope(login.Token))
                {
                    var card=await art.AcquireSpriteAsync(Hero,CharacterSpriteUse.Card,owner);
                    Assert.That(UnityEditor.AssetDatabase.GetAssetPath(card.Value),Is.EqualTo(AssetPath(hero.cardAddress)));
                    AssertLive("card",hero.cardAddress,1);
                }
                AssertReleased("card closed");
                foreach(var use in new[]{CharacterSkeletonUse.Portrait,CharacterSkeletonUse.Model})
                {
                    using (var owner=new BindingScope(login.Token))
                    {
                        var skeleton=await art.AcquireSkeletonAsync(Hero,use,owner);
                        Assert.That(skeleton.Value.Json,Is.Not.Empty);
                        Assert.That(skeleton.Value.Atlas,Is.Not.Empty);
                        Assert.That(skeleton.Value.Textures,Is.Not.Empty);
                        foreach(var texture in skeleton.Value.Textures.Values)
                            Assert.That(UnityEditor.AssetDatabase.GetAssetPath(texture),Does.StartWith(CharacterRoot+"C1001/Textures/"+use+"/"));
                        AssertLive(use.ToString(),use==CharacterSkeletonUse.Model?hero.modelAddress:hero.portraitAddress,1);
                    }
                    AssertReleased(use+" closed");
                }
                using(var owner=new BindingScope(login.Token))
                {
                    var skill=await art.AcquireSkillIconAsync(Hero,normal.id,owner);
                    Assert.That(UnityEditor.AssetDatabase.GetAssetPath(skill.Value),Is.EqualTo(AssetPath(normal.address)));
                    AssertLive("exclusive skill",normal.address,1);
                }
                AssertReleased("exclusive skill closed");
                using(var first=new BindingScope(login.Token))
                {
                    var a=await art.AcquireSkillIconAsync("c3015","c3015.s2",first);
                    using(var second=new BindingScope(login.Token))
                    {
                        var b=await art.AcquireSkillIconAsync("c3035","c3035.s2",second);
                        Assert.That(a.Value,Is.SameAs(b.Value));
                        Assert.That(UnityEditor.AssetDatabase.GetAssetPath(a.Value),Is.EqualTo(AssetPath(SharedAddress)));
                        AssertLive("shared skill two owners",SharedAddress,2);
                    }
                    AssertLive("shared skill first owner remains",SharedAddress,1);
                }
                AssertReleased("shared skill closed");
                login.Dispose();
                var unused=YooLifeProbe.Call(package,"UnloadUnusedAssetsAsync",10);
                await YooLifeProbe.Until(()=>(bool)YooLifeProbe.Property(unused,"IsDone"));
                Assert.That(YooLifeProbe.Property(unused,"Status").ToString(),Is.EqualTo("Succeed"));
                await YooLifeProbe.Frames(2);
                AssertReleased("after package unused");
                Assert.That(Providers.Count,Is.Zero);
                Assert.That(Loaders.Count,Is.Zero);

                // EditorSimulate skips static/dependency collectors. Inspect the actual non-simulated
                // build map separately so its empty simulated dependency list cannot pass this proof.
                var bundles=BuildMap();
                VerifyClosure(bundles,"index",CharacterArtIndex.Address,_=>false);
                var thumbnailPaths=VerifyClosure(bundles,"thumbnail",hero.thumbnailGroupAddress,path=>
                    path.Length==4 && members.Contains(path[0]) && path[1]=="Ui" && path[2]=="List");
                Assert.That(thumbnailPaths.Select(p=>p.Split('/')[0]).Distinct().Count(),Is.EqualTo(members.Count));
                VerifyClosure(bundles,"card",hero.cardAddress,path=>path.Length==4 && path[0]=="C1001" && path[1]=="Ui" && path[2]=="Card");
                foreach(string part in new[]{"Portrait","Model"})
                {
                    var paths=VerifyClosure(bundles,part,part=="Portrait"?hero.portraitAddress:hero.modelAddress,path=>
                        path[0]=="C1001" && (path.Length==3 && path[1]=="Ui" && path[2]==part+".asset" ||
                        path.Length==4 && path[2]==part && (path[1]=="Textures" || path[1]=="Animations" || path[1]=="Atlas")));
                    Assert.That(paths.Any(p=>p.StartsWith("C1001/Textures/"+part+"/",StringComparison.Ordinal)),Is.True,part);
                }
                VerifyClosure(bundles,"exclusive skill",normal.address,path=>path.Length==4 && path[0]=="C1001" && path[1]=="Ui" &&
                    (path[2]=="Skills" || path[2]=="Atlas" && path[3]=="Skills.spriteatlasv2"));
                VerifyClosure(bundles,"shared skill",SharedAddress,_=>false);
                report["status"]="passed";
            }
            catch (Exception error) { report["status"]="failed"; report["error"]=error.ToString(); throw; }
            finally { File.WriteAllText(output,report.ToString()+"\n"); }
        }

        IDictionary Providers => (IDictionary)YooLifeProbe.Field(manager,"ProviderDic");
        IDictionary Loaders => (IDictionary)YooLifeProbe.Field(manager,"LoaderDic");
        string AssetPath(string address) => (string)YooLifeProbe.Property(YooLifeProbe.Call(package,"GetAssetInfo",address),"AssetPath");

        JArray Snapshot(string step)
        {
            var rows=new JArray();
            foreach(object provider in Providers.Values)
            {
                var info=YooLifeProbe.Property(provider,"MainAssetInfo");
                rows.Add(new JObject { ["path"]=(string)YooLifeProbe.Property(info,"AssetPath"),
                    ["refs"]=(int)YooLifeProbe.Property(provider,"RefCount"),
                    ["handles"]=(int)YooLifeProbe.Property(YooLifeProbe.Field(provider,"_handles"),"Count") });
            }
            var loaders=new JArray();
            foreach(DictionaryEntry loader in Loaders)
                loaders.Add(new JObject { ["bundle"]=(string)loader.Key, ["refs"]=(int)YooLifeProbe.Property(loader.Value,"RefCount") });
            samples.Add(new JObject { ["step"]=step,["frame"]=Time.frameCount,["providers"]=rows,["loaders"]=loaders });
            return rows;
        }

        void AssertLive(string step,string address,int count)
        {
            var live=Snapshot(step).Where(r=>(int)r["refs"]>0 || (int)r["handles"]>0).ToArray();
            Assert.That(live.Length,Is.EqualTo(1),step);
            Assert.That((string)live[0]["path"],Is.EqualTo(AssetPath(address)),step);
            Assert.That((int)live[0]["refs"],Is.EqualTo(count),step);
            Assert.That((int)live[0]["handles"],Is.EqualTo(count),step);
        }

        void AssertReleased(string step) =>
            Assert.That(Snapshot(step).Any(r=>(int)r["refs"]!=0 || (int)r["handles"]!=0),Is.False,step);

        static object[] Items(object list) => list==null?Array.Empty<object>():((IEnumerable)list).Cast<object>().ToArray();

        static Dictionary<string,object> BuildMap()
        {
            // The PlayMode assembly references the bootstrap service; SDK build types live in YooAsset.Editor.
            object Create(string name)=>Activator.CreateInstance(Type.GetType("YooAsset.Editor."+name+", YooAsset.Editor",true));
            var parameters=Create("BuiltinBuildParameters");
            void Set(string key,object value)=>parameters.GetType().GetField(key).SetValue(parameters,value);
            Set("BuildTarget",UnityEditor.EditorUserBuildSettings.activeBuildTarget);
            Set("BuildPipeline","BuiltinBuildPipeline");
            Set("PackageName",YooAssetService.PackageName);
            Set("BuildBundleType",Convert.ToInt32(Enum.Parse(Type.GetType("YooAsset.EBuildBundleType, YooAsset",true),"AssetBundle")));
            var map=YooLifeProbe.Call(Create("TaskGetBuildMap"),"CreateBuildMap",false,parameters);
            return Items(YooLifeProbe.Property(map,"Collection")).ToDictionary(b=>(string)YooLifeProbe.Property(b,"BundleName"),StringComparer.Ordinal);
        }

        string[] VerifyClosure(Dictionary<string,object> bundles,string use,string address,Func<string[],bool> allowed)
        {
            var work=new Queue<string>();
            var main=AssetPath(address);
            foreach(var pair in bundles)
                if (Items(YooLifeProbe.Field(pair.Value,"AllPackAssets")).Any(item=>
                    (string)YooLifeProbe.Field(YooLifeProbe.Property(item,"AssetInfo"),"AssetPath")==main))
                    work.Enqueue(pair.Key);
            Assert.That(work.Count,Is.EqualTo(1),address);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            var paths=new HashSet<string>(StringComparer.Ordinal);
            while(work.Count>0)
            {
                string next=work.Dequeue();
                if(!seen.Add(next)) continue;
                var bundle=bundles[next];
                foreach(var source in Items(YooLifeProbe.Call(bundle,"GetBundleContents")))
                    paths.Add((string)YooLifeProbe.Field(source,"AssetPath"));
                foreach(var item in Items(YooLifeProbe.Field(bundle,"AllPackAssets")))
                    foreach(var dep in Items(YooLifeProbe.Property(item,"AllDependAssetInfos")))
                    {
                        var name=(string)YooLifeProbe.Property(dep,"BundleName");
                        if(!string.IsNullOrEmpty(name) && !seen.Contains(name)) work.Enqueue(name);
                    }
            }
            var characters=paths.Where(p=>p.StartsWith(CharacterRoot,StringComparison.OrdinalIgnoreCase))
                .Select(p=>p.Substring(CharacterRoot.Length)).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            closures.Add(new JObject { ["use"]=use,["address"]=address,["bundles"]=new JArray(seen.OrderBy(s=>s,StringComparer.Ordinal)),
                ["assetCount"]=paths.Count,["characterPaths"]=new JArray(characters) });
            Assert.That(characters.Where(p=>!allowed(p.Split('/'))).ToArray(),Is.Empty,use+" contains unrelated character art");
            return characters;
        }
    }
}
#endif
