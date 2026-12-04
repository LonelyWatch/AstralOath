using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class TooltipPlaceAuthor
    {
        const string Page="Assets/Game/Common/Res/Prefab/ItemTooltip.prefab";
        static readonly string[] Consumers={"Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab","Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab","Assets/Game/Modules/Home/Res/Prefab/MerurinAttendance.prefab"};
        static RectTransform[] Roles(BindingMap map)
        {
            var owned=map.Require<GameText>("tooltipOwned").rectTransform;
            var divider=owned.parent.Find(NodeLabel.Path("Original divider")) as RectTransform;
            if(!divider)throw new InvalidDataException("Original tooltip divider binding missing.");
            return new[]{map.Require<RectTransform>("tooltipPanel"),owned,divider};
        }
        internal static void ConfigureNew(RectTransform panel,RectTransform owned,RectTransform divider)
        {
            if(!panel||!owned||!divider||owned.parent!=divider.parent||!owned.IsChildOf(panel))throw new InvalidDataException("Tooltip three original role relationships changed.");
            var parent=owned.parent as RectTransform;
            if(!parent||Vector2.Distance(parent.rect.size,new Vector2(426,61))>.003f)throw new InvalidDataException("Tooltip footer requires its actual fixed426x61 parent.");
            // This hidden authoring default is never read by Show. The existing
            // native Show owns every visible position, scale, margin and clamp.
            // Do not infer a position from the detached source root's zero size.
            panel.anchorMin=panel.anchorMax=Vector2.one*.5f;panel.anchoredPosition=Vector2.zero;
            AvatarPlaceAuthor.CenterFixed(owned);AvatarPlaceAuthor.CenterFixed(divider);
        }
        [MenuItem("Tools/公共界面/更新物品提示布局")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_TOOLTIP_PLACE_GEN");
            if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use fresh absolute ASTRAL_TOOLTIP_PLACE_GEN.");
            Directory.CreateDirectory(output);
            var paths=NameAssetDb.GetDependencies(Page).Where(path=>path.StartsWith("Assets/Game/",StringComparison.Ordinal)&&path.EndsWith(".prefab",StringComparison.Ordinal)).Concat(Consumers).Append(Page).Distinct();
            var before=paths.SelectMany(path=>new[]{path,path+".meta"}).ToDictionary(path=>path,File.ReadAllBytes);
            var errors=new List<string>();Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                File.WriteAllBytes(Path.Combine(output,"BeforeTooltip.prefab"),before[Page]);File.WriteAllBytes(Path.Combine(output,"BeforeTooltip.prefab.meta"),before[Page+".meta"]);
                var source=NameAssetDb.LoadAssetAtPath<GameObject>(Page);var actual=Roles(source.GetComponent<BindingMap>());var ids=actual.Select(rect=>{if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect,out string guid,out long id)||guid!=NameAssetDb.AssetPathToGUID(Page))throw new InvalidDataException("Tooltip original sourceRect identity missing.");return id.ToString(System.Globalization.CultureInfo.InvariantCulture);}).ToArray();
                var changes=new Dictionary<string,Vector2[]>();GameObject clone=null;
                try
                {
                    clone=(GameObject)PrefabUtility.InstantiatePrefab(source);clone.SetActive(false);var roles=Roles(clone.GetComponent<BindingMap>());ConfigureNew(roles[0],roles[1],roles[2]);
                    for(int i=0;i<roles.Length;i++){var rect=roles[i];changes.Add(ids[i],new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});}
                }
                finally{if(clone)Object.DestroyImmediate(clone);}
                foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))throw new InvalidDataException("Tooltip planning changed persistent bytes: "+item.Key);
                if(errors.Count!=0)throw new InvalidDataException("Tooltip planning emitted Unity error: "+errors[0]);
                byte[] merged=EnhanceLayoutAuthor.MergeRects(before[Page],changes);
                if(!EnhanceLayoutAuthor.MergeRects(merged,changes).SequenceEqual(merged))throw new InvalidDataException("Tooltip raw merge is not idempotent.");
                File.WriteAllBytes(Page,merged);NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);
                foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Key==Page?merged:item.Value))throw new InvalidDataException("Tooltip import changed undeclared bytes: "+item.Key);
                File.WriteAllBytes(Path.Combine(output,"CandidateTooltip.prefab"),merged);
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["path"]=Page,["originalRectIDs"]=new JArray(ids),["changedScalarAxes"]=24,["consumersUntouched"]=new JArray(Consumers),["newDocs"]=0,["geometry"]=new JObject(changes.Select(pair=>new JProperty(pair.Key,new JArray(pair.Value.Select(vector=>new JArray(vector.x,vector.y))))))}.ToString());
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();void Restore(){foreach(var item in before)try{if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))File.WriteAllBytes(item.Key,item.Value);}catch(Exception error){failures.Add(error);}}
                Restore();try{NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}Restore();
                if(failures.Count!=0)throw new AggregateException("Tooltip raw rollback failed.",new[]{operation}.Concat(failures));throw;
            }
            finally{Application.logMessageReceived-=observe;}
        }
    }
}
