using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Directory = global::AstralOath.Editor.NameDirs;
using File = global::AstralOath.Editor.NameFiles;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using AstralOath.Client.CharacterPresentation;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    // Only authors the independently imported monster assets. Never edits a scene,
    // prefab, hero roster, global collector, or existing character import manifest.
    public static class MonsterAssets
    {
        public const string Root="Assets/Game/Modules/CharacterPresentation/Res/Monsters/";
        public const string IndexPath=Root+"Prepared/MonsterArtIndex.asset";

        // 无参数，返回 void。先核对可战斗怪物白名单和客户端规则，再生成怪物展示索引、图集及技能依赖。
        public static void Build()
        {
            var manifest=JObject.Parse(File.ReadAllText(Root+"MonsterArt.json"));
            var rows=manifest["assets"].ToArray();
            var shared=JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json"))["entries"]
                .ToDictionary(r=>(string)r["address"],r=>(string)r["path"],StringComparer.Ordinal);
            var paths=new Dictionary<string,string>(shared,StringComparer.Ordinal);
            foreach(var row in rows)paths[(string)row["address"]]=(string)row["path"];
            var sources=rows.Where(r=>(bool?)r["derivedJson"]!=true).ToDictionary(r=>(string)r["source"],StringComparer.Ordinal);
            var records=manifest["monsters"].Where(r=>(bool?)r["playable"]==true).ToArray();
            var catalog=JObject.Parse(File.ReadAllText("Config/Monsters/Catalog.json"));
            var ids=catalog["definitions"].Select(row=>(string)row["id"]).ToArray();
            var playable=new HashSet<string>(ids,StringComparer.Ordinal);
            if(ids.Length==0 || ids.Any(string.IsNullOrWhiteSpace) || playable.Count!=ids.Length ||
                records.Length!=ids.Length || !playable.SetEquals(records.Select(row=>(string)row["id"])))
                throw new InvalidDataException("MonsterArt.json 可战斗怪物必须与 Config/Monsters/Catalog.json 一一对应。");
            if(!JToken.DeepEquals(catalog,JObject.Parse(File.ReadAllText(Root+"MonsterRules.json"))))
                throw new InvalidDataException("客户端怪物规则与独立规则表不一致，请重新生成。");
            Directory.CreateDirectory(Root+"Prepared");
            Directory.CreateDirectory("Assets/Game/Modules/CharacterPresentation/Res/Atlas");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var materials=new Dictionary<string,Material>(StringComparer.Ordinal);
            foreach(var record in records.Where(r=>r["bodyMaterial"]!=null))
                materials.Add((string)record["modelAddress"],BodyMaterial(record["bodyMaterial"],paths));
            var required=new HashSet<string>(StringComparer.Ordinal);
            void Include(string source)
            {
                if(string.IsNullOrEmpty(source)||!required.Add(source))return;
                if(!sources.TryGetValue(source,out var entry))throw new InvalidDataException("Missing imported monster dependency: "+source);
                foreach(string dependency in entry["dependencies"].Values<string>())Include(dependency);
            }
            var built=new List<MonsterArt>();
            foreach(var record in records)
            {
                foreach(string field in new[]{"model","portrait","timeline","face"})Include((string)record[field]);
                if(record["bodyMaterial"] is JToken profile)
                    foreach(string field in new[]{"source","shaderSource","texture","mask"})Include((string)profile[field]);
                foreach(var skill in record["skills"]){Include((string)skill["graph"]);Include((string)skill["icon"]);}
                foreach(var immunity in record["immunities"]??new JArray())Include((string)immunity["icon"]);
                var related=new HashSet<string>(record["skills"].SelectMany(s=>s["relatedStatusIds"].Values<string>()),StringComparer.Ordinal);
                foreach(var status in manifest["statuses"].Where(s=>related.Contains((string)s["id"])))Include((string)status["icon"]);
                var art=Asset<MonsterArt>(AssetName((string)record["id"],"Art"));
                art.id=(string)record["id"];art.nameKey=(string)record["nameKey"];art.skin=(string)record["skin"];
                art.role=(string)record["sourceCharacter"]["role"];art.zodiac=(string)record["sourceCharacter"]["zodiac_sphere2"];
                art.introKey=(string)record["sourceCharacter"]["2line"];art.storyKey=(string)record["sourceCharacter"]["story"];
                art.sourceGrade=int.Parse((string)record["sourceCharacter"]["grade"],System.Globalization.CultureInfo.InvariantCulture);
                art.modelSource=(string)record["model"];art.portraitSource=(string)record["portrait"];
                art.model=Skeleton((string)record["modelAddress"],paths,materials);
                art.portrait=Skeleton((string)record["portraitAddress"],paths,materials);
                art.idleAnimations=(record["idleAnimations"]??new JArray()).Values<string>().ToArray();
                art.idleEffects=(record["idleEffects"]??new JArray()).Select(e=>new MonsterIdleEffect {source=(string)e["source"],bone=(string)e["bone"],
                    offset=new Vector2((float)e["offset"]["x"],(float)e["offset"]["y"]),scale=(float)e["scale"],sortingOrder=(int)e["sortingOrder"],loop=(bool)e["loop"]}).ToArray();
                art.face=Load<Sprite>(paths[(string)record["faceAddress"]]);art.displayScale=(float)record["scale"];
                art.skills=record["skills"].Select(s=>new MonsterSkillArt {
                    id=(string)s["id"],slot=(int)s["slot"],nameKey=(string)s["nameKey"],descriptionKey=(string)s["descriptionKey"],
                    cooldownTurns=(int)s["cooldownTurns"],passive=(bool)s["passive"],relatedStatusIds=s["relatedStatusIds"].Values<string>().ToArray(),
                    graph=string.IsNullOrEmpty((string)s["graphAddress"])?null:Load<TextAsset>(paths[(string)s["graphAddress"]]),
                    icon=Load<Sprite>(paths[(string)s["iconAddress"]]),effectEvent=(string)s["effectEvent"],effectBank=(string)s["effectBank"] }).ToArray();
                string prefix="event:/model/"+(string)record["sourceCharacter"]["model_id"]+"/ani/";
                art.animationSounds=((JObject)record["animationAudio"]).Properties().Select(p=>new MonsterAnimationSound {
                    animation=p.Name.Substring(prefix.Length),eventPath=p.Name,bankAddress=(string)p.Value["bank"] }).ToArray();
                art.immunities=(record["immunities"]??new JArray()).Select(s=>new MonsterImmunityArt {
                    sourceId=(string)s["id"],nameKey=(string)s["nameKey"],descriptionKey=(string)s["descriptionKey"],
                    icon=Load<Sprite>(paths[(string)s["iconAddress"]]) }).ToArray();
                art.relatedStatuses=manifest["statuses"].Where(s=>related.Contains((string)s["id"])).Select(s=>new MonsterImmunityArt {
                    sourceId=(string)s["id"],nameKey=(string)s["nameKey"],descriptionKey=(string)s["descriptionKey"],
                    debuff=(bool)s["debuff"],icon=Load<Sprite>(paths[(string)s["iconAddress"]]) }).ToArray();
                EditorUtility.SetDirty(art);built.Add(art);
            }
            var index=Asset<MonsterArtIndex>("MonsterArtIndex");
            index.entries=built.ToArray();index.catalog=Load<TextAsset>(Root+"MonsterRules.json");index.texts=Load<TextAsset>(Root+"MonsterText.json");
            index.graphs=built.SelectMany(a=>a.skills).Select(s=>s.graph).Where(g=>g).Distinct().ToArray();
            index.assets=required.OrderBy(s=>s,StringComparer.Ordinal).Where(s=>!s.EndsWith(".atlas",StringComparison.Ordinal)&&!s.EndsWith(".stg",StringComparison.Ordinal))
                .Select(s=>SourceAsset(s,sources[s],paths,materials)).ToArray();
            var banks=built.SelectMany(a=>a.animationSounds.Select(s=>s.bankAddress).Concat(a.skills.Select(s=>s.effectBank)))
                .Where(s=>!string.IsNullOrEmpty(s)).Distinct(StringComparer.Ordinal).OrderBy(s=>s,StringComparer.Ordinal).ToArray();
            index.bankAddresses=banks;index.banks=banks.Select(b=>Load<TextAsset>(shared[b])).ToArray();
            EditorUtility.SetDirty(index);
            CommonAtlases.SetFolders("Assets/Game/Modules/CharacterPresentation/Res/Atlas/MonsterIcons.spriteatlasv2",new[]{Root+"Ui"});
            AssetDatabase.SaveAssets();
        }

        static Material BodyMaterial(JToken profile,IReadOnlyDictionary<string,string> paths)
        {
            if((string)profile["shader"]!="dreamer_base")throw new InvalidDataException("Unimplemented original body material profile.");
            var shader=Load<Shader>(Root+"Shaders/Dreamer.shader");
            string path=Root+"Prepared/DreamerMat.mat";var result=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!result){result=new Material(shader);AssetDatabase.CreateAsset(result,path);}
            result.shader=shader;result.SetTexture("_AniTexture",Load<Texture2D>(paths[(string)profile["textureAddress"]]));
            result.SetTexture("_AniMask",Load<Texture2D>(paths[(string)profile["maskAddress"]]));
            result.renderQueue=3000;EditorUtility.SetDirty(result);return result;
        }
        static CharacterSkeletonArt Skeleton(string address,IReadOnlyDictionary<string,string> paths,IReadOnlyDictionary<string,Material> materials)
        {
            var descriptor=JObject.Parse(File.ReadAllText(paths[address]));
            if(descriptor["jsonAddress"]==null)throw new InvalidDataException("Original monster skeleton is not a runtime descriptor: "+address);
            var result=Asset<CharacterSkeletonArt>(AssetName(address,"Model"));
            result.skeleton=Load<TextAsset>(paths[(string)descriptor["jsonAddress"]]);
            result.atlas=string.IsNullOrEmpty((string)descriptor["atlasAddress"])?null:Load<TextAsset>(paths[(string)descriptor["atlasAddress"]]);
            result.pageNames=descriptor["pages"].Select(p=>(string)p["name"]).ToArray();
            result.pages=descriptor["pages"].Select(p=>Load<Texture2D>(paths[(string)p["address"]])).ToArray();
            result.premultipliedAlpha=(bool)descriptor["premultipliedAlpha"];result.scale=(float)descriptor["scale"];
            result.materialTemplate=materials.TryGetValue(address,out var template)?template:null;
            EditorUtility.SetDirty(result);return result;
        }
        static MonsterSourceAsset SourceAsset(string source,JToken row,IReadOnlyDictionary<string,string> paths,IReadOnlyDictionary<string,Material> materials)
        {
            string path=(string)row["path"];
            var result=new MonsterSourceAsset { source=source };
            if(source.EndsWith(".scsp",StringComparison.Ordinal))
            {
                var skeleton=Skeleton((string)row["address"],paths,materials);
                result.document=skeleton.skeleton;result.atlas=skeleton.atlas;result.pageNames=skeleton.pageNames;result.pages=skeleton.pages;
                result.premultipliedAlpha=skeleton.premultipliedAlpha;result.scale=skeleton.scale;
                result.materialTemplate=skeleton.materialTemplate;
            }
            else if(source.EndsWith(".sct",StringComparison.Ordinal)||source.EndsWith(".sct2",StringComparison.Ordinal)||source.EndsWith(".png",StringComparison.Ordinal))
                result.texture=Load<Texture2D>(path);
            else result.document=Load<TextAsset>(path);
            return result;
        }
        static T Asset<T>(string name) where T:ScriptableObject
        {
            string path=Root+"Prepared/"+name+".asset";var result=AssetDatabase.LoadAssetAtPath<T>(path);
            if(result)return result;
            result=ScriptableObject.CreateInstance<T>();AssetDatabase.CreateAsset(result,path);return result;
        }
        static string AssetName(string identity,string suffix)
        {
            string name=string.Concat(identity.Split(new[]{'/','_','-','.'},StringSplitOptions.RemoveEmptyEntries).Select(s=>char.ToUpperInvariant(s[0])+s.Substring(1)))+suffix;
            if(name.Length<=20)return name;
            using var sha=SHA256.Create();string hash=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-","").Substring(0,6);
            return name.Substring(0,14)+hash;
        }
        static T Load<T>(string path) where T:UnityEngine.Object=>AssetDatabase.LoadAssetAtPath<T>(path)
            ??throw new InvalidDataException("Required original monster asset is not imported: "+path);
    }
}
