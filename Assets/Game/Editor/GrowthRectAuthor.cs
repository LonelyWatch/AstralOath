using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
#if !ASTRAL_GROWTH_PATCH_ONLY
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
#endif

namespace AstralOath.Editor
{
#if !ASTRAL_GROWTH_PATCH_ONLY
    internal static class GrowthRectAuthor
    {
        const string HeroPath="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        sealed class Owner
        {
            internal RectTransform Rect;
            internal HashSet<RectTransform> Skip;
            internal Vector2 Design;
        }
        internal static void ConfigureTraining(BindingMap growth)
        {foreach(var owner in Training(growth))foreach(var rect in Candidates(owner))Center(rect);}
        internal static void ConfigureCombat(RectTransform comparison)
        {foreach(var rect in Candidates(new Owner{Rect=comparison,Design=new Vector2(960,225),Skip=new HashSet<RectTransform>()}))Center(rect);}
        static Owner[] Training(BindingMap map)
        {
            var skip=new HashSet<RectTransform>();
            foreach(string key in new[]{"trainingElement","trainingRole","trainingImprint","progressRail"})skip.Add(map.Require<Image>(key).rectTransform);
            for(int i=0;i<4;i++){skip.Add(map.Require<GameText>("materialName"+i).rectTransform);skip.Add(map.Require<Image>("materialIcon"+i).rectTransform);}
            return new[]{
                new Owner{Rect=(RectTransform)map.Require<GameText>("powerLabel").transform.parent,Design=new Vector2(570,982.5f),Skip=skip},
                new Owner{Rect=(RectTransform)map.Require<GameText>("itemHeading").transform.parent,Design=new Vector2(546,982.5f),Skip=skip},
                new Owner{Rect=(RectTransform)map.Require<GameObject>("penguins").transform,Design=new Vector2(720,435),Skip=skip}};
        }
        static RectTransform[] Candidates(Owner owner)
        {
            if(owner.Rect.rect.width!=owner.Design.x||owner.Rect.rect.height!=owner.Design.y)throw new InvalidDataException("Growth design owner changed: "+owner.Rect.name);
            return owner.Rect.GetComponentsInChildren<RectTransform>(true).Where(r=>r!=owner.Rect&&!owner.Skip.Contains(r)&&Owned(r)&&Eligible(r)&&!Canonical(r)).ToArray();
        }
        static bool Owned(RectTransform rect)
        {
            var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
            string path=original?AssetDatabase.GetAssetPath(original):"";
            return path==""||path==HeroPath;
        }
        static bool Eligible(RectTransform rect)
        {
            var image=rect.GetComponent<Image>();var text=rect.GetComponent<GameText>();var button=rect.GetComponent<GameButton>();
            return (image||text||button)&&!rect.GetComponent<RawImage>()&&!rect.GetComponent<LayoutGroup>()&&!rect.GetComponent<LayoutElement>()&&
                !rect.GetComponent<ContentSizeFitter>()&&!rect.GetComponent<AspectRatioFitter>()&&!rect.parent.GetComponent<LayoutGroup>()&&
                (!image||image.type!=Image.Type.Filled)&&(!text||!text.enableAutoSizing);
        }
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool Axis(float min,float max)=>Near(min,max)&&(Near(min,0)||Near(min,.5f)||Near(min,1))||Near(min,0)&&Near(max,1);
        static bool Near(float a,float b)=>Mathf.Abs(a-b)<.00001f;
        static (Vector2 Position,Vector2 Size) Geometry(RectTransform rect)
        {
            var parent=(RectTransform)rect.parent;Vector2 size=rect.rect.size;
            if(parent.rect.width<=0||parent.rect.height<=0||size.x<=0||size.y<=0)throw new InvalidDataException("Growth parent/content is not positively sized.");
            Vector2 reference=rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot);
            return (rect.anchoredPosition+Vector2.Scale(reference-Vector2.one*.5f,parent.rect.size),size);
        }
        static void Center(RectTransform rect)
        {
            var geometry=Geometry(rect);rect.anchorMin=rect.anchorMax=Vector2.one*.5f;
            rect.sizeDelta=geometry.Size;rect.anchoredPosition=geometry.Position;
        }
        static string Vector(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        static string Local(Object value)
        {
            if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(HeroPath))
                throw new InvalidDataException("Growth target is not an owned persistent object.");return id.ToString(CultureInfo.InvariantCulture);
        }

        [MenuItem("Tools/UI/迁移成长固定面板锚点")]
        public static void GenerateGrowthRects()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_GENERATE");
            if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())
                throw new InvalidDataException("Use a new empty absolute ASTRAL_GROWTH_GENERATE directory.");
            byte[] before=File.ReadAllBytes(HeroPath),meta=File.ReadAllBytes(HeroPath+".meta");
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(HeroPath);var map=source.GetComponent<BindingMap>();
            var owners=Training(map.Require<BindingMap>("growth")).Concat(new[]{new Owner{
                Rect=(RectTransform)map.Require<BindingMap>("gearBrowser").Require<GameText>("manageQuoteBeforeTitle").transform.parent,
                Design=new Vector2(960,225),Skip=new HashSet<RectTransform>()}}).ToArray();
            var targets=owners.SelectMany(Candidates).ToArray();
            if(targets.Length!=0&&targets.Length!=103)throw new InvalidDataException("Growth static role closure changed: "+targets.Length);
            var commands=new Dictionary<string,Dictionary<string,string>>();
            var parents=new Dictionary<string,string>();
            var addresses=new Dictionary<string,int[]>();var saved=new GrowthRectPatch.SavedVectors(before);
            foreach(var rect in targets)
            {
                string id=Local(rect);var geometry=Geometry(rect);
                // Guard the current raw start, rather than an earlier sibling migration snapshot.
                saved.Require(id,"m_AnchorMin",rect.anchorMin.x,rect.anchorMin.y);
                saved.Require(id,"m_AnchorMax",rect.anchorMax.x,rect.anchorMax.y);
                saved.Require(id,"m_AnchoredPosition",rect.anchoredPosition.x,rect.anchoredPosition.y);
                saved.Require(id,"m_SizeDelta",rect.sizeDelta.x,rect.sizeDelta.y);
                commands.Add(id,new Dictionary<string,string>{{"m_AnchorMin","{x: 0.5, y: 0.5}"},{"m_AnchorMax","{x: 0.5, y: 0.5}"},
                    {"m_AnchoredPosition",Vector(geometry.Position)},{"m_SizeDelta",Vector(geometry.Size)}});
                parents.Add(id,Local(rect.parent));
                var address=new Stack<int>();for(var node=(Transform)rect;node!=source.transform;node=node.parent)address.Push(node.GetSiblingIndex());addresses.Add(id,address.ToArray());
            }
            byte[] after=GrowthRectPatch.Merge(before,commands);
            Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),before);
            File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),meta);
            File.WriteAllText(Path.Combine(output,"Commands.json"),JObject.FromObject(commands).ToString());
            if(commands.Count==0){Receipt("AlreadyCanonicalNoAssetWrite");return;}
            bool written=false;
            try
            {
                if(!File.ReadAllBytes(HeroPath).SequenceEqual(before)||!File.ReadAllBytes(HeroPath+".meta").SequenceEqual(meta))throw new IOException("Growth source changed during preflight.");
                File.WriteAllBytes(HeroPath,after);written=true;
                AssetDatabase.ImportAsset(HeroPath,ImportAssetOptions.ForceUpdate);
                if(!File.ReadAllBytes(HeroPath).SequenceEqual(after)||!File.ReadAllBytes(HeroPath+".meta").SequenceEqual(meta))throw new InvalidDataException("Import exceeded Growth raw boundary.");
                var updated=AssetDatabase.LoadAssetAtPath<GameObject>(HeroPath);var verified=new GrowthRectPatch.SavedVectors(after);
                foreach(var command in commands)
                {
                    var node=updated.transform;foreach(int index in addresses[command.Key])node=node.GetChild(index);var rect=(RectTransform)node;
                    if(Local(rect)!=command.Key||Local(rect.parent)!=parents[command.Key])throw new InvalidDataException("Growth identity or parent changed.");
                    verified.Require(command.Key,"m_AnchorMin",rect.anchorMin.x,rect.anchorMin.y);
                    verified.Require(command.Key,"m_AnchorMax",rect.anchorMax.x,rect.anchorMax.y);
                    verified.Require(command.Key,"m_AnchoredPosition",rect.anchoredPosition.x,rect.anchoredPosition.y);
                    verified.Require(command.Key,"m_SizeDelta",rect.sizeDelta.x,rect.sizeDelta.y);
                }
                Receipt("Growth103RectFieldsGenerated");
            }
            catch
            {
                if(written){File.WriteAllBytes(HeroPath,before);File.WriteAllBytes(HeroPath+".meta",meta);AssetDatabase.ImportAsset(HeroPath,ImportAssetOptions.ForceUpdate);}
                throw;
            }
            void Receipt(string status)=>File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=status,["targetCount"]=commands.Count,
                ["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["targetIds"]=new JArray(commands.Keys),
                ["boundary"]="Only four Vector2 values in current-start103 owned concrete Rect documents; all other bytes/parent/Map/alias/style preserved; no Unity prefab save or external ID table."}.ToString());
        }
        static string Hash(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    }
#endif

    internal static class GrowthRectPatch
    {
        static readonly Regex Docs=new Regex(@"(?ms)^--- !u!(\d+) &(-?\d+)([^\n]*)\n.*?(?=^--- !u!|\z)");
        static readonly string[] Fields={"m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta"};
        internal static byte[] Merge(byte[] before,IDictionary<string,Dictionary<string,string>> commands)
        {
            string text=Encoding.UTF8.GetString(before);var documents=Docs.Matches(text).Cast<Match>().ToDictionary(m=>m.Groups[2].Value);
            var spans=new List<(int Start,int Length,string Value)>();
            foreach(var command in commands)
            {
                if(!documents.TryGetValue(command.Key,out var doc)||doc.Groups[1].Value!="224"||doc.Groups[3].Value.Contains("stripped")||
                    !doc.Value.Contains("m_CorrespondingSourceObject: {fileID: 0}")||!doc.Value.Contains("m_PrefabInstance: {fileID: 0}"))
                    throw new InvalidDataException("Growth target is not a concrete owned Rect: "+command.Key);
                if(command.Value.Count!=4||!new HashSet<string>(command.Value.Keys).SetEquals(Fields))throw new InvalidDataException("Growth patch must contain exactly four declared Vector2 fields.");
                foreach(var field in command.Value)
                {
                    var value=Read(field.Value);
                    if((field.Key=="m_AnchorMin"||field.Key=="m_AnchorMax")&&(value.X!=.5f||value.Y!=.5f)||field.Key=="m_SizeDelta"&&(value.X<=0||value.Y<=0))
                        throw new InvalidDataException("Growth patch must center positive content.");
                    var match=Field(doc.Value,field.Key);var group=match.Groups[1];
                    spans.Add((doc.Index+group.Index,group.Length,field.Value));
                }
            }
            var result=new StringBuilder(text.Length);int previous=0;
            foreach(var span in spans.OrderBy(s=>s.Start))
            {
                if(span.Start<previous)throw new InvalidDataException("Growth value spans overlap.");
                result.Append(text,previous,span.Start-previous);result.Append(span.Value);previous=span.Start+span.Length;
            }
            result.Append(text,previous,text.Length-previous);return Encoding.UTF8.GetBytes(result.ToString());
        }
        internal sealed class SavedVectors
        {
            readonly Dictionary<string,Match> documents;
            internal SavedVectors(byte[] bytes){documents=Docs.Matches(Encoding.UTF8.GetString(bytes)).Cast<Match>().ToDictionary(m=>m.Groups[2].Value);}
            internal void Require(string id,string field,float x,float y)
            {
                if(!documents.TryGetValue(id,out var doc))throw new InvalidDataException("Missing Growth Rect: "+id);
                var value=Read(Field(doc.Value,field).Groups[1].Value);
                if(value.X!=x||value.Y!=y)throw new InvalidDataException("Live/saved Growth Vector2 differs: "+id+"/"+field);
            }
        }
        static Match Field(string doc,string field)
        {
            var matches=Regex.Matches(doc,@"(?m)^  "+Regex.Escape(field)+@": ([^\r\n]*)(?:\r?$)");
            if(matches.Count!=1)throw new InvalidDataException("Missing/duplicate Growth field: "+field);return matches[0];
        }
        static (float X,float Y) Read(string value)
        {
            var match=Regex.Match(value,@"\A\{x: ([-+0-9.eE]+), y: ([-+0-9.eE]+)\}\z");
            if(!match.Success||!float.TryParse(match.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float x)||
                !float.TryParse(match.Groups[2].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float y)||float.IsNaN(x)||float.IsNaN(y)||float.IsInfinity(x)||float.IsInfinity(y))
                throw new InvalidDataException("Invalid Growth Vector2.");return (x,y);
        }
    }
}
