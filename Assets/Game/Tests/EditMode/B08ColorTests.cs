#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
namespace AstralOath.Tests
{
    public sealed class B08ColorTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const string Module="AstralOath.Client.BattleScene";
        GameObject root;IDisposable playback;Type runtime;Component actor;
        [SetUp] public void Setup()
        {
            runtime=Type.GetType(Module+".BattleSkillPresentation, "+Module,true);
            var actorType=Type.GetType(Module+".BattlePreviewActor, "+Module,true);
            var assetType=Type.GetType(Module+".BattleSkillPresentationAsset, "+Module,true);
            root=new GameObject("ColorWindowRoot");
            var slot=new GameObject("CasterSlot");slot.transform.SetParent(root.transform,false);
            var actorObject=new GameObject("Caster");actorObject.transform.SetParent(slot.transform,false);
            actor=actorObject.AddComponent(actorType);
            playback=(IDisposable)Activator.CreateInstance(runtime,Members,null,new object[]{root.transform,
                Array.Empty<TextAsset>(),Array.CreateInstance(assetType,0),null,null,null,null},CultureInfo.InvariantCulture);
            runtime.GetField("caster",Members).SetValue(playback,actor);
        }
        [TearDown] public void Cleanup()
        {
            playback?.Dispose();playback=null;if(root)Object.DestroyImmediate(root);
        }
        static TextAsset ActualSource(string source,string kind)
        {
            var manifest=JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json").text);
            string path=(string)manifest["entries"].Single(row=>(string)row["source"]==source&&(string)row["type"]==kind)["path"];
            return AssetDatabase.LoadAssetAtPath<TextAsset>(path);
        }
        static JObject ActualGraph(string source)=>JObject.Parse(ActualSource(source,"graph").text);
        static JObject Node(JObject graph,int guid)=>(JObject)graph["source"]["entities"].Single(node=>(int)node["guid"]==guid);
        float Completion(JObject node)=>(float)runtime.GetMethod("Completion",Members).Invoke(playback,new object[]{node,null});
        List<(float At,JObject Node,float Duration)> Cues(JObject graph)
        {
            var output=new List<(float,JObject,float)>();
            foreach(var cue in (IEnumerable)runtime.GetMethod("ReadCues",Members).Invoke(playback,new object[]{graph}))
            {
                var type=cue.GetType();output.Add(((float)type.GetField("Item1").GetValue(cue),
                    (JObject)type.GetField("Item2").GetValue(cue),(float)type.GetField("Item3").GetValue(cue)));
            }
            return output;
        }
        [Test]
        public void MissingHitWithAConsumerStillWarns()
        {
            actor.GetType().GetField("skeleton",Members).SetValue(actor,ActualSource("model/ras.scsp","spine-json"));
            runtime.GetField("currentPresentationId",Members).SetValue(playback,"missing_marker");
            var graph = new JObject
            {
                ["id"]="missing_marker", ["assets"]=new JArray(), ["source"]=new JObject
                {
                    ["entrypoint"]=new JObject { ["start"]=1 },
                    ["entities"]=new JArray(
                        new JObject{ ["guid"]=1, ["etty"]="ANI", ["ani"]="absent" },
                        new JObject{ ["guid"]=2, ["etty"]="ONEVENT", ["ani"]="absent", ["name"]="hit", ["handled"]=true },
                        new JObject{ ["guid"]=3, ["etty"]="HIT" }),
                    ["connections"]=new JArray(new JObject{ ["from"]=2, ["to"]=3, ["when"]=1, ["etty"]="CONNECTION" })
                }
            };
            LogAssert.Expect(LogType.Warning,"missing_marker: Missing source event absent/hit.");
            Assert.That(Cues(graph).Any(cue => (int)cue.Node["guid"] == 3), Is.False);
        }

        // The focused region retains every original tested node and completion edge.
        // Only the entry is rebased to source zero, avoiding unrelated model/CFX loading.
        static JObject Region(JObject graph,int start,int[] ids)
        {
            var set=ids.ToHashSet();return new JObject{["id"]=(string)graph["id"],["assets"]=new JArray(),
                ["source"]=new JObject{["entrypoint"]=new JObject{["start"]=start},
                    ["entities"]=new JArray(graph["source"]["entities"].Where(node=>set.Contains((int)node["guid"])).Select(node=>node.DeepClone())),
                    ["connections"]=new JArray(graph["source"]["connections"].Where(edge=>set.Contains((int)edge["from"])&&set.Contains((int)edge["to"])).Select(edge=>edge.DeepClone()))}};
        }
        (float Action,float Full,float Stored) BeginWithOptionalColor(JObject color)
        {
            // Exercise real Begin's control/afterglow maxima without GPU or substituted
            // rendering. The actual Ras source supplies event metadata; this is not a
            // claim of visual acceptance for a body-free timing fixture.
            actor.GetType().GetField("skeleton",Members).SetValue(actor,ActualSource("model/ras.scsp","spine-json"));
            var ani=ActualGraph("stagept/c_ras_skill_01.stg")["source"]["entities"].OfType<JObject>()
                .First(node=>(string)node["etty"]=="ANI"&&((string)node["ani"]).StartsWith("skill",StringComparison.Ordinal));
            string id=color==null?"color_clock_baseline":"color_clock_tint";
            var entities=new JArray(new JObject{["guid"]=10001,["etty"]="ENTRY"},ani.DeepClone());
            var connections=new JArray(new JObject{["from"]=10001,["to"]=(int)ani["guid"],["when"]=1,["etty"]="CONNECTION"});
            if(color!=null)
            {
                entities.Add(color.DeepClone());
                connections.Add(new JObject{["from"]=10001,["to"]=(int)color["guid"],["when"]=1,["etty"]="CONNECTION"});
            }
            var graph=new JObject{["id"]=id,["assets"]=new JArray(),["source"]=new JObject{
                ["entrypoint"]=new JObject{["start"]=10001},["entities"]=entities,["connections"]=connections}};
            ((IDictionary)runtime.GetField("graphs",Members).GetValue(playback)).Add(id,graph);
            var timing=((float Impact,float Duration))runtime.GetMethod("Begin",Members).Invoke(playback,
                new object[]{id,actor,null,Array.CreateInstance(actor.GetType(),0)});
            // Alpha-zero body masks are implemented. Other tints remain inspectable in editor diagnostics.
            if(color!=null && (float?)color["alpha_channel"] != 0f)
            {
                var notes=(IEnumerable<string>)runtime.GetProperty("EditorDiagnostics",Members).GetValue(playback);
                Assert.That(notes, Does.Contain(id+": COLOR_BLEND "+color["guid"]+" tint layering is pending source verification."));
            }
            float full=(float)runtime.GetProperty("FullDuration",Members).GetValue(playback);
            float stored=color==null?0f:Cues(graph).Single(cue=>(int)cue.Node["guid"]==(int)color["guid"]).Duration;
            runtime.GetMethod("Tick",Members).Invoke(playback,new object[]{Mathf.Max(timing.Duration,full)+.01f});
            Assert.That((int)actor.GetType().GetField("presentationControlCount",Members).GetValue(actor),Is.Zero,"Control must actually be released after the measured action.");
            return(timing.Duration,full,stored);
        }
        [TestCase("stagept/c_dominiel_m_skill_03.stg",24)]
        [TestCase("stagept/c_haste_skill_03.stg",26)]
        [TestCase("stagept/c_araminta_m_skill_03.stg",12)]
        [TestCase("stagept/c_spear_light_c_skill_03.stg",67)]
        public void RealLeafTintDoesNotExtendBeginControlOrAfterglow(string source,int guid)
        {
            var original=ActualGraph(source);var color=Node(original,guid);
            Assert.That(original["source"]["connections"].Any(edge=>(int)edge["from"]==guid&&((int?)edge["when"]??0)==0),Is.False,"Use an actual source node with no completion successor.");
            var baseline=BeginWithOptionalColor(null);var tinted=BeginWithOptionalColor(color);
            TestContext.WriteLine(source+"/"+guid+" baseline action/full="+baseline.Action+"/"+baseline.Full+" tinted="+tinted.Action+"/"+tinted.Full+" cue occupancy="+tinted.Stored);
            Assert.That(tinted.Action,Is.EqualTo(baseline.Action).Within(.00001f),"A non-rendered leaf tint must not delay input control.");
            Assert.That(tinted.Full,Is.EqualTo(baseline.Full).Within(.00001f),"A non-rendered leaf tint must not invent an afterglow gap.");
            Assert.That(tinted.Stored,Is.Zero,"Connection completion and stored presentation occupancy are independent.");
            Assert.That(Completion(color),Is.GreaterThan(0f),"Keep the authored finite completion for any real completion edge.");
        }
        [TestCase("stagept/c_spear_light_c_skill_03.stg",27,.099f)]
        [TestCase("stagept/c_spear_light_c_skill_03.stg",40,.033f)]
        [TestCase("stagept/c_spear_light_c_skill_03.stg",67,1.5f)]
        [TestCase("stagept/c_luluka_skill_03.stg",14,.1f)]
        [TestCase("stagept/c_luluka_skill_03.stg",15,.1f)]
        [TestCase("stagept/c_luluka_skill_03.stg",16,.034f)]
        [TestCase("stagept/c_luluka_skill_03.stg",17,.067f)]
        public void RealFiniteColorNodesRetainTheirAuthoredCompletion(string source,int guid,float expected)
        {
            var node=Node(ActualGraph(source),guid);Assert.That((string)node["etty"],Is.EqualTo("COLOR_BLEND"));
            Assert.That(Completion(node),Is.EqualTo(expected).Within(.00001f));
        }
        [Test] public void Actual99And33MsEdgesDoNotStopTheNewWhitePlateBeforeItExists()
        {
            var original=ActualGraph("stagept/c_spear_light_c_skill_03.stg");
            var graph=Region(original,1,new[]{1,21,27,40,41,47,48,67});
            foreach(var edge in original["source"]["connections"].OfType<JObject>().Where(edge=>(int)edge["from"]==19&&new[]{21,40,47}.Contains((int)edge["to"])))
            {var entry=(JObject)edge.DeepClone();entry["from"]=1;((JArray)graph["source"]["connections"]).Add(entry);}
            var cues=Cues(graph);
            float At(int id)=>cues.Single(cue=>(int)cue.Node["guid"]==id).At;
            Assert.That(At(47),Is.EqualTo(1.498f).Within(.00001f),"Original delayed white DARK start");
            Assert.That(At(48)-At(47),Is.EqualTo(.099f).Within(.00001f),"STOP dk must follow the original 99ms color interval, preserving a short white flash.");
            Assert.That(At(41)-At(40),Is.EqualTo(.033f).Within(.00001f),"The real independent 33ms color->STOP edge also waits for completion.");
            Assert.That(At(67)-At(27),Is.EqualTo(.099f).Within(.00001f),"Both original completion successors use the same 99ms interval.");
        }
        [Test] public void ActualLulukaColorsKeepTheir1001003467MsSequenceAndStartEdgesStayImmediate()
        {
            var graph=Region(ActualGraph("stagept/c_luluka_skill_03.stg"),14,new[]{14,15,16,17,18});
            ((JArray)graph["source"]["entities"]).Add(new JObject{["guid"]=999,["etty"]="ENTRY"});
            ((JArray)graph["source"]["connections"]).Add(new JObject{["from"]=14,["to"]=999,["when"]=1,["etty"]="CONNECTION"});
            var cues=Cues(graph);
            float At(int id)=>cues.Single(cue=>(int)cue.Node["guid"]==id).At;
            Assert.That(new[]{At(14),At(15),At(16),At(17),At(18)},Is.EqualTo(new[]{0f,.1f,.2f,.234f,.301f}).Within(.00001f),"Original four completion edges must not collapse into one frame.");
            Assert.That(At(999),Is.Zero,"Start edges remain simultaneous with the color start, not its completion.");
            Assert.That(cues.Where(cue=>(string)cue.Node["etty"]=="COLOR_BLEND").All(cue=>cue.Duration==0f),Is.True,"The corrected chain does not assign new blocking ownership to unsupported tint nodes.");
        }
        [TestCase(-1f)] [TestCase(0f)]
        public void PermanentAndZeroDurationKeepTheirExistingCompletionSemantics(float duration)
        {
            var node=(JObject)Node(ActualGraph("stagept/c_spear_light_c_skill_03.stg"),7).DeepClone();node["duration"]=duration;
            Assert.That(Completion(node),Is.Zero,"A permanent color is still released by STOP; do not turn -1 into a finite clock or block its existing start chain.");
            var graph=Region(ActualGraph("stagept/c_spear_light_c_skill_03.stg"),7,new[]{7});
            graph["source"]["entities"][0]=node;
            Assert.That(Cues(graph).Single().Duration,Is.Zero,"Permanent and zero cues retain their old occupancy.");
        }
        [Test] public void ExistingFiniteHideStillIncludesItsAuthoredFadeOut()
        {
            var node=(JObject)Node(ActualGraph("stagept/c_spear_light_c_skill_03.stg"),21).DeepClone();node["fadeOut"]=75;
            Assert.That(Completion(node),Is.EqualTo(1.573f).Within(.00001f),"The existing duration+fadeOut hide formula is retained.");
            var graph=Region(ActualGraph("stagept/c_spear_light_c_skill_03.stg"),21,new[]{21});
            graph["source"]["entities"][0]=node;
            Assert.That(Cues(graph).Single().Duration,Is.EqualTo(1.573f).Within(.00001f),"An existing actual hide retains its display ownership too.");
        }
    }
}
#endif
