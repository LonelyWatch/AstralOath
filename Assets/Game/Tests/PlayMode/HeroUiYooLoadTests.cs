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

        [UnityTest, Timeout(600000)]
        public IEnumerator ScopedHeroesLoadIndexedUsesAndReleaseTheirFoundationHandles()
        {
            string path = Environment.GetEnvironmentVariable("ASTRAL_HERO_UI_SCOPE");
            if (string.IsNullOrWhiteSpace(path)) Assert.Ignore("Set ASTRAL_HERO_UI_SCOPE to a D-drive JSON file with an ids array.");
            Assert.That(Path.GetPathRoot(path)?.Replace('/', '\\'), Is.EqualTo(@"D:\").IgnoreCase, "Expected an absolute D-drive scope path.");
            var rows = JObject.Parse(File.ReadAllText(path))["ids"] as JArray;
            Assert.That(rows, Is.Not.Null, "Expected an ids array.");
            Assert.That(rows.Count, Is.GreaterThan(0));
            Assert.That(rows.All(row => row.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)row)), Is.True);
            var ids = rows.Values<string>().ToArray();
            Assert.That(ids.Distinct(StringComparer.Ordinal).Count(), Is.EqualTo(ids.Length), "Duplicate scope ID.");
            var task = CheckScope(ids, path);
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        async Task CheckScope(string[] ids, string scopePath)
        {
            string folder = Environment.GetEnvironmentVariable("ASTRAL_HERO_ART_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(folder)) folder = Path.GetDirectoryName(scopePath);
            Directory.CreateDirectory(folder);
            string output = Path.Combine(folder, "HeroUiScope-" + Guid.NewGuid().ToString("N") + ".json");
            samples.Clear();
            closures.Clear();
            var report = new JObject { ["ids"] = new JArray(ids), ["scopePath"] = scopePath, ["mode"] = "Foundation EditorSimulate",
                ["samples"] = samples, ["buildMapClosures"] = closures };
            try
            {
                Assert.That((bool)Type.GetType("YooAsset.YooAssets, YooAsset", true).GetProperty("Initialized").GetValue(null),
                    Is.False, "Run in an isolated PlayMode process.");
                using var service = new YooAssetService();
                using var login = new BindingScope(default);
                await service.InitializeAsync(login.Token, null);
                package = YooLifeProbe.Field(service, "package");
                manager = YooLifeProbe.Field(package, "_resourceManager");
                var systems = (IEnumerable)YooLifeProbe.Field(YooLifeProbe.Field(package, "_playModeImpl"), "FileSystems");
                Assert.That(systems.Cast<object>().Any(system => system.GetType().FullName == "YooAsset.DefaultEditorFileSystem"), Is.True);
                report["packageVersion"] = (string)YooLifeProbe.Call(package, "GetPackageVersion");

                CharacterArtIndex index;
                CharacterArtIndex.Hero[] all;
                using (var reader = new BindingScope(login.Token))
                {
                    var text = await service.LoadAsync<TextAsset>(CharacterArtIndex.Address, reader);
                    index = CharacterArtIndex.Parse(text.text);
                    all = JObject.Parse(text.text)["heroes"].Select(row => index.Get((string)row["id"])).ToArray();
                    AssertLive("scope index", CharacterArtIndex.Address, 1);
                }
                var art = await CharacterUiArt.CreateAsync(service, login);
                AssertReleased("scope index closed");
                var bundles = BuildMap();
                var roots = bundles.SelectMany(pair => Items(YooLifeProbe.Field(pair.Value, "AllPackAssets")).Select(item =>
                    new { path = (string)YooLifeProbe.Field(YooLifeProbe.Property(item, "AssetInfo"), "AssetPath"), name = pair.Key }))
                    .ToLookup(row => row.path, row => row.name, StringComparer.Ordinal);
                VerifyClosure(bundles, "scope index", CharacterArtIndex.Address, _ => false, roots);
                foreach (string id in ids)
                {
                    var hero = index.Get(id);
                    string owner = id.ToUpperInvariant();
                    var expected = new List<string>();
                    using (var scope = new BindingScope(login.Token))
                    {
                        var thumbs = await art.AcquireThumbnailsAsync(new[] { id }, scope);
                        Assert.That(UnityEditor.AssetDatabase.GetAssetPath(thumbs.Get(id)), Does.StartWith(CharacterRoot + owner + "/Ui/List/"));
                        var members = new HashSet<string>(all.Where(h => h.thumbnailGroupAddress == hero.thumbnailGroupAddress)
                            .Select(h => h.id.ToUpperInvariant()), StringComparer.Ordinal);
                        var lists = VerifyClosure(bundles, id + " thumbnail", hero.thumbnailGroupAddress,
                            p => p.Length == 4 && members.Contains(p[0]) && p[1] == "Ui" && p[2] == "List", roots);
                        Assert.That(lists.Select(p => p.Split('/')[0]).Distinct(), Is.EquivalentTo(members));
                        expected.Add(hero.thumbnailGroupAddress);

                        foreach (var (use, address) in new[] { (CharacterSpriteUse.Wide, hero.wideAddress),
                            (CharacterSpriteUse.Card, hero.cardAddress), (CharacterSpriteUse.Detail, hero.detailAddress) })
                        {
                            if (use == CharacterSpriteUse.Detail && address == hero.cardAddress) continue;
                            var sprite = await art.AcquireSpriteAsync(id, use, scope);
                            string path = AssetPath(address);
                            Assert.That(UnityEditor.AssetDatabase.GetAssetPath(sprite.Value), Is.EqualTo(path));
                            Assert.That(path, Does.StartWith(CharacterRoot + owner + "/Ui/" + use + "/"));
                            VerifyClosure(bundles, id + " " + use, address,
                                p => p.Length == 4 && p[0] == owner && p[1] == "Ui" && p[2] == use.ToString(), roots);
                            expected.Add(address);
                        }
                        foreach (var (use, address) in new[] { (CharacterSkeletonUse.Model, hero.modelAddress),
                            (CharacterSkeletonUse.Portrait, hero.portraitAddress) })
                        {
                            var skeleton = await art.AcquireSkeletonAsync(id, use, scope);
                            Assert.That(skeleton.Value.Json, Is.Not.Empty, address);
                            Assert.That(skeleton.Value.Atlas, Is.Not.Empty, address);
                            Assert.That(skeleton.Value.Textures, Is.Not.Empty, address);
                            foreach (var texture in skeleton.Value.Textures.Values)
                                Assert.That(UnityEditor.AssetDatabase.GetAssetPath(texture), Does.StartWith(CharacterRoot + owner + "/Textures/" + use + "/"));
                            string part = use.ToString();
                            Assert.That(AssetPath(address), Is.EqualTo(CharacterRoot + owner + "/Ui/" + part + ".asset"));
                            var paths = VerifyClosure(bundles, id + " " + use, address, p => p[0] == owner &&
                                (p.Length == 3 && p[1] == "Ui" && p[2] == part + ".asset" ||
                                 p.Length == 4 && p[2] == part && (p[1] == "Textures" || p[1] == "Animations" || p[1] == "Atlas")), roots);
                            Assert.That(paths.Any(p => p.StartsWith(owner + "/Textures/" + part + "/", StringComparison.Ordinal)), Is.True, address);
                            expected.Add(address);
                        }
                        Assert.That(hero.skills, Is.Not.Empty, id + " skill icons");
                        foreach (var group in hero.skills.GroupBy(skill => skill.address, StringComparer.Ordinal))
                        {
                            var skill = group.First();
                            var sprite = await art.AcquireSkillIconAsync(id, skill.id, scope, skill.variant);
                            string path = AssetPath(skill.address);
                            Assert.That(UnityEditor.AssetDatabase.GetAssetPath(sprite.Value), Is.EqualTo(path));
                            bool shared = all.Any(h => h.id != id && h.skills.Any(s => s.address == skill.address));
                            Assert.That(path, Does.StartWith(shared ? "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Skills/" :
                                CharacterRoot + owner + "/Ui/Skills/"));
                            VerifyClosure(bundles, id + " " + skill.id + "/" + skill.variant, skill.address, p => !shared &&
                                p.Length == 4 && p[0] == owner && p[1] == "Ui" && (p[2] == "Skills" ||
                                p[2] == "Atlas" && p[3] == "Skills.spriteatlasv2"), roots);
                            expected.Add(skill.address);
                        }
                        var live = Snapshot(id + " open").Where(p => (int)p["refs"] != 0 || (int)p["handles"] != 0)
                            .ToDictionary(p => (string)p["path"], StringComparer.Ordinal);
                        var counts = expected.Select(AssetPath).GroupBy(path => path).ToArray();
                        Assert.That(live.Keys, Is.EquivalentTo(counts.Select(group => group.Key)), id);
                        foreach (var group in counts)
                        {
                            Assert.That((int)live[group.Key]["refs"], Is.EqualTo(group.Count()), group.Key);
                            Assert.That((int)live[group.Key]["handles"], Is.EqualTo(group.Count()), group.Key);
                        }
                    }
                    AssertReleased(id + " closed");
                }
                login.Dispose();
                var unused = YooLifeProbe.Call(package, "UnloadUnusedAssetsAsync", 10);
                await YooLifeProbe.Until(() => (bool)YooLifeProbe.Property(unused, "IsDone"));
                Assert.That(YooLifeProbe.Property(unused, "Status").ToString(), Is.EqualTo("Succeed"));
                await YooLifeProbe.Frames(2);
                AssertReleased("scope package unused");
                Assert.That(Providers.Count, Is.Zero);
                Assert.That(Loaders.Count, Is.Zero);
                report["status"] = "passed";
            }
            catch (Exception error) { report["status"] = "failed"; report["error"] = error.ToString(); throw; }
            finally
            {
                File.WriteAllText(output, report.ToString() + "\n");
                samples.Clear();
                closures.Clear();
            }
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

        string[] VerifyClosure(Dictionary<string,object> bundles,string use,string address,Func<string[],bool> allowed,
            ILookup<string,string> roots = null)
        {
            var work=new Queue<string>();
            var main=AssetPath(address);
            if (roots != null)
                foreach (string name in roots[main].Distinct(StringComparer.Ordinal)) work.Enqueue(name);
            else
            {
                foreach(var pair in bundles)
                    if (Items(YooLifeProbe.Field(pair.Value,"AllPackAssets")).Any(item=>
                        (string)YooLifeProbe.Field(YooLifeProbe.Property(item,"AssetInfo"),"AssetPath")==main))
                        work.Enqueue(pair.Key);
            }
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
