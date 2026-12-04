#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class ArtifactPanelProbe
    {
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type Up = typeof(ArtifactUpProbe), Mat = typeof(EnhanceMatProbe);
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(2464,1200), new Vector2Int(3440,1440), new Vector2Int(1280,1080) };

        [UnityTest, Timeout(180000)]
        public IEnumerator ActualWornDialogFixedRolesAcrossBagAndRosterEntries()
        {
            string folder = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_PANEL_QA"); Assert.That(folder, Is.Not.Null.And.Not.Empty);
            string phase = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_PANEL_PHASE") ?? "Before";
            Assert.That(phase == "Before" || phase == "After", Is.True);
            string file = Path.Combine(folder,phase,"Geometry.json"); Assert.That(File.Exists(file), Is.False); Directory.CreateDirectory(Path.GetDirectoryName(file));
            JObject before = null;
            if (phase == "After")
            {
                string baseline = Path.Combine(folder,"Before","Geometry.json");
                Assert.That(Hash(baseline), Is.EqualTo("d6997348c30f7af5d69a4e8516a4309c8e10e8d4239c9c782bcd9282cdbb7596"));
                before = JObject.Parse(File.ReadAllText(baseline)); Assert.That((bool)before["complete"], Is.True);
            }
            string scopePath = Path.Combine(folder,"Scope.json"), statsPath = Path.Combine(folder,"Stats.json");
            Assert.That(Hash(scopePath), Is.EqualTo("7606292b0a3fe63ab132b2d94f6110f80e3274dd93779673e971e230e0f420a2"));
            Assert.That(Hash(statsPath), Is.EqualTo("938d3b1a5c247860d18cb99b56bb8812698c762afa652c44d37a8c46da27541e"));
            var scope = JObject.Parse(File.ReadAllText(scopePath)); var ids = scope["targets"].Select(value => (string)value["id"]).ToArray(); Assert.That(ids.Distinct().Count(), Is.EqualTo(39));
            var stats = JObject.Parse(File.ReadAllText(statsPath)); Assert.That(Hash((string)stats["path"]), Is.EqualTo((string)stats["sha256"]));
            var narrowType = typeof(ArtifactCardProbe).GetNestedType("NarrowAssets", BindingFlags.NonPublic);
            var data = Activator.CreateInstance(narrowType, Hidden, null, new object[] { Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_PANEL_DATA") }, null);
            try
            {
                var heroes = (HomeHeroArt)Field(data,"Heroes"); var art = (ArtifactArtCatalog)Field(data,"Artifacts");
                heroes.heroes[0].growth = stats["growth"].ToObject<BattleCatalogData.GrowthRow>(); heroes.heroes[0].awakeningSteps = stats["awakeningSteps"].ToObject<BattleCatalogData.AwakeningRow[]>();
                var frames = new JArray(); var entries = new JArray(); var result = new JObject { ["complete"] = false, ["frames"] = frames, ["entries"] = entries, ["targets"] = JArray.FromObject(ids), ["sourceSHA256"] = Hash(Hero),
                    ["boundary"] = "39 actual fixed-dialog descendants; saved/viewport/fitter/body/hint are separate. Real bagArtifact and bagPortrait->VisitWearer->artifactSlot callbacks, real HeroInventory/Artifact Binder and same source c1001 metadata/sprites; exactnumeric growth/awakening metadata added for roster stats. No full HomeHeroArt/hero model/illustration, glyph-force/audio/PNG/API/economy. Roster uses supported missing-native-data fallback; only worn-dialog node geometry is acceptance.",
                    ["states"] = JArray.FromObject(new[] { "FiveSkill", "FiveStory", "LockedMax", "ThreeSkill" }) };
                Save(file,result);
                foreach (var size in Sizes)
                {
                    using var render = new AnchorRenderScope(size); render.Camera.enabled = false;
                    var type = Up.GetNestedType("Fixture", BindingFlags.NonPublic); var fixture = Activator.CreateInstance(type,true);
                    try
                    {
                        var opening = (System.Threading.Tasks.Task)type.GetMethod("OpenWithArt",Hidden).Invoke(fixture,new object[] { render.Root.transform,heroes,art });
                        while (!opening.IsCompleted) yield return null; opening.GetAwaiter().GetResult();
                        var root = (GameObject)type.GetProperty("Root",Hidden).GetValue(fixture); var map = root.GetComponent<BindingMap>();
                        var binder = Field(fixture,"binder"); var artifacts = Field(fixture,"artifacts"); var page = (BindingMap)Field(artifacts,"heroPage"); var popup = page.Require<GameObject>("popup");
                        map.Require<GameButton>("tabHeroes").onClick.Invoke(); yield return Settle();
                        object HeroCard() => ((IEnumerable)Field(binder,"bagCards")).Cast<object>().Single(card => ((HeroInventoryItem)card.GetType().GetProperty("Item",Hidden).GetValue(card)).instanceId == "Hero");
                        BindingMap BagMap() => ((RectTransform)Field(HeroCard(),"Root")).GetComponent<BindingMap>();
                        var snapshot = (ArtifactInventorySnapshot)Field(artifacts,"snapshot"); var target = snapshot.artifacts.Single(item => item.instanceId == "Target"); var foreign = snapshot.artifacts.Single(item => item.instanceId == "Spare0");
                        var candidates = popup.GetComponentsInChildren<RectTransform>(true).Where(rect => (string)Identity(rect)["guid"] == (string)scope["sourceGuid"]).ToArray();
                        var targets = ids.ToDictionary(id => id,id => { var found = candidates.Where(rect => (string)Identity(rect)["fileID"] == id).ToArray(); Assert.That(found.Length, Is.EqualTo(1),id); return found[0]; });
                        var dialog = (RectTransform)page.Require<GameText>("popupName").transform.parent.parent;
                        foreach (string entry in new[] { "BagSlot", "RosterSlot" })
                        {
                            if (entry == "RosterSlot")
                            {
                                SetReadState("FiveSkill"); BagMap().Require<GameButton>("bagPortrait").onClick.Invoke(); yield return Settle();
                                Assert.That((bool)Field(binder,"roster"), Is.True);
                            }
                            foreach (string state in new[] { "FiveSkill", "FiveStory", "LockedMax", "ThreeSkill" })
                            {
                                SetReadState(state);
                                var button = entry == "BagSlot" ? BagMap().Require<GameButton>("bagArtifact") : map.Require<GameButton>("artifactSlot");
                                Assert.That(button.isActiveAndEnabled && button.IsInteractable(), Is.True); button.onClick.Invoke();
                                yield return Visible(popup); yield return Settle();
                                if (state == "FiveStory") { page.Require<GameButton>("storyTab").onClick.Invoke(); yield return Settle(); }
                                Assert.That(popup.activeInHierarchy, Is.True); Assert.That((bool)Field(artifacts,"inspectingWorn"), Is.True);
                                var frame = new JObject { ["width"] = size.x,["height"] = size.y,["entry"] = entry,["state"] = state,["dialog"] = Rect(render,dialog),["popup"] = Rect(render,(RectTransform)popup.transform),["scale"] = new JArray(popup.transform.localScale.x,popup.transform.localScale.y),["bodyHeight"] = page.Require<GameText>("popupBody").rectTransform.rect.height };
                                frames.Add(frame);
                                foreach (var pair in targets)
                                {
                                    var rect = pair.Value; var parent = (RectTransform)rect.parent; Assert.That(parent.rect.width, Is.GreaterThan(0),pair.Key); Assert.That(parent.rect.height, Is.GreaterThan(0),pair.Key);
                                    entries.Add(new JObject { ["width"] = size.x,["height"] = size.y,["entry"] = entry,["state"] = state,["identity"] = Identity(rect),["active"] = rect.gameObject.activeInHierarchy,["root"] = Rect(render,rect),["parent"] = Rect(render,parent),
                                        ["enabled"] = rect.TryGetComponent<Graphic>(out var graphic) ? (JToken)new JValue(graphic.enabled) : JValue.CreateNull(),["drawQuad"] = rect.TryGetComponent<Image>(out var image) ? Mat.GetMethod("DrawQuad",Static).Invoke(null,new object[] { render,image }) as JArray : null });
                                }
                                Assert.That((int)Field(fixture,"Requests"), Is.Zero); Save(file,result);
                                page.Require<GameButton>("outside").onClick.Invoke(); float deadline = Time.realtimeSinceStartup + 5;
                                while (popup.activeSelf && Time.realtimeSinceStartup < deadline) yield return null; Assert.That(popup.activeSelf, Is.False); yield return Settle();
                            }
                        }
                        void SetReadState(string state)
                        {
                            bool three = state == "ThreeSkill"; target.heroInstanceId = three ? null : "Hero"; foreign.heroInstanceId = three ? "Hero" : null;
                            target.locked = state == "LockedMax"; target.limitBreaks = state == "LockedMax" ? 5 : 0; target.level = state == "LockedMax" ? 15 : 0; target.experience = art.Catalog.ExperienceForLevel(target.level);
                            ((Action)Field(artifacts,"onChanged")).Invoke();
                        }
                    }
                    finally { ((IDisposable)fixture).Dispose(); }
                }
                Assert.That(frames.Count, Is.EqualTo(32)); Assert.That(entries.Count, Is.EqualTo(1248));
                var dimensions = new JArray();
                foreach (string id in ids)
                {
                    var group = entries.Where(value => (string)value["identity"]["fileID"] == id).ToArray();
                    foreach (string axis in new[] { "x", "y" })
                    {
                        float[] values = group.Select(value => value["parent"]["size"][axis].Value<float>()).ToArray(); Assert.That(values.Max()-values.Min(), Is.LessThanOrEqualTo(.003f),id+"/actualStableParent"+axis);
                    }
                    dimensions.Add(new JObject { ["id"] = id,["parentSize"] = group[0]["parent"]["size"].DeepClone(),["rootSize"] = group[0]["root"]["size"].DeepClone() });
                }
                Assert.That(Hash(Hero), Is.EqualTo((string)result["sourceSHA256"]), "The node-only probe never saves source assets.");
                result["stableParents"] = dimensions; result["complete"] = true; Save(file,result);
                if (before != null)
                {
                    Compare(before,result);
                    result["comparisonPassed"] = true; Save(file,result);
                }
            }
            finally { ((IDisposable)data).Dispose(); }
        }
        static void Compare(JObject before,JObject after)
        {
            Assert.That(after["targets"].Values<string>(), Is.EqualTo(before["targets"].Values<string>()));
            var oldFrames=(JArray)before["frames"]; var frames=(JArray)after["frames"];
            var oldEntries=(JArray)before["entries"]; var entries=(JArray)after["entries"];
            Assert.That(frames.Count, Is.EqualTo(32)); Assert.That(entries.Count, Is.EqualTo(1248));
            for (int i=0;i<frames.Count;i++)
            {
                var a=oldFrames[i]; var b=frames[i]; SameContext(a,b,"frame"+i);
                EqualRect(a["dialog"],b["dialog"],"dialog"+i); EqualRect(a["popup"],b["popup"],"popup"+i);
                Assert.That(b["bodyHeight"].Value<float>(), Is.EqualTo(a["bodyHeight"].Value<float>()).Within(.003f),"bodyHeight"+i);
                ExactNumbers(a["scale"],b["scale"],"popupScale"+i);
            }
            for (int i=0;i<entries.Count;i++)
            {
                var a=oldEntries[i]; var b=entries[i]; string label="role"+i+"/"+(string)a["identity"]["fileID"];
                SameContext(a,b,label); Assert.That(JToken.DeepEquals(a["identity"],b["identity"]), Is.True,label+"/sourceIdentity");
                Assert.That((bool)b["active"], Is.EqualTo((bool)a["active"]),label+"/active");
                Assert.That((bool?)b["enabled"], Is.EqualTo((bool?)a["enabled"]),label+"/graphicEnabled");
                EqualRect(a["root"],b["root"],label+"/root"); EqualRect(a["parent"],b["parent"],label+"/parent");
                EqualPoints(a["drawQuad"],b["drawQuad"],label+"/nativeImageQuad");
                foreach (string anchor in new[] { "anchorMin","anchorMax" })
                {
                    Assert.That(b["root"][anchor]["x"].Value<float>(), Is.EqualTo(.5f),label+"/"+anchor+"X");
                    Assert.That(b["root"][anchor]["y"].Value<float>(), Is.EqualTo(.5f),label+"/"+anchor+"Y");
                }
            }
        }
        static void SameContext(JToken a,JToken b,string label)
        {
            foreach (string key in new[] { "width","height","entry","state" }) Assert.That(JToken.DeepEquals(a[key],b[key]), Is.True,label+"/"+key);
        }
        static void EqualRect(JToken a,JToken b,string label)
        {
            Assert.That(JToken.DeepEquals(a["identity"],b["identity"]), Is.True,label+"/identity");
            EqualPoint(a["size"],b["size"],label+"/size"); EqualPoints(a["corners"],b["corners"],label+"/worldCorners");
            foreach (string axis in new[] { "x","y" }) Assert.That(b["pivot"][axis].Value<float>(), Is.EqualTo(a["pivot"][axis].Value<float>()),label+"/pivot"+axis);
            ExactNumbers(a["scale"],b["scale"],label+"/scale"); ExactNumbers(a["rotation"],b["rotation"],label+"/rotation");
        }
        static void ExactNumbers(JToken a,JToken b,string label)
        {
            Assert.That(b.Count(), Is.EqualTo(a.Count()),label);
            for (int i=0;i<a.Count();i++) Assert.That(b[i].Value<float>(), Is.EqualTo(a[i].Value<float>()),label+"/"+i);
        }
        static void EqualPoints(JToken a,JToken b,string label)
        {
            if (a == null || a.Type == JTokenType.Null) { Assert.That(b == null || b.Type == JTokenType.Null, Is.True,label); return; }
            Assert.That(b, Is.Not.Null,label); Assert.That(b.Count(), Is.EqualTo(a.Count()),label);
            for (int i=0;i<a.Count();i++) EqualPoint(a[i],b[i],label+"/"+i);
        }
        static void EqualPoint(JToken a,JToken b,string label)
        {
            var p=new Vector2(a["x"].Value<float>(),a["y"].Value<float>()); var q=new Vector2(b["x"].Value<float>(),b["y"].Value<float>());
            Assert.That(Vector2.Distance(p,q), Is.LessThanOrEqualTo(.003f),label);
        }
        static IEnumerator Settle() { Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases(); }
        static IEnumerator Visible(GameObject popup)
        {
            float deadline = Time.realtimeSinceStartup + 5;
            while (Time.realtimeSinceStartup < deadline)
            {
                var group = popup.GetComponent<CanvasGroup>(); if (popup.activeInHierarchy && (!group || group.alpha >= .99999f) && Vector3.Distance(popup.transform.localScale,Vector3.one) < .00001f) yield break;
                yield return null;
            }
            Assert.Fail("Actual popup fade did not reach its full native geometry.");
        }
        static object Field(object value,string name) => value.GetType().GetField(name,Hidden).GetValue(value);
        static JObject Identity(UnityEngine.Object value) => (JObject)Up.GetMethod("Identity",Static).Invoke(null,new object[] { value });
        static JObject Rect(AnchorRenderScope scope,RectTransform rect) => (JObject)Up.GetMethod("Rect",Static).Invoke(null,new object[] { scope,rect });
        static string Hash(string path) { using var sha = SHA256.Create(); using var file = File.OpenRead(Path.IsPathRooted(path)?path:Path.Combine(Application.dataPath,"..",path)); return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant(); }
        static void Save(string file,JObject value) => File.WriteAllText(file,value.ToString());
    }
}
#endif
