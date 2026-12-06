using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    internal static class ProfileRectAuthor
    {
        const string Page="Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Standard(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool Own(RectTransform r){var s=PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);return !s||AssetDatabase.GetAssetPath(s)==Page;}
        static RectTransform[] Targets(BindingMap map)=>map.GetComponentsInChildren<RectTransform>(true).Where(r=>r!=map.transform&&Own(r)&&!Standard(r)).ToArray();
        internal static void ConfigureNew(BindingMap map, int expected = 16)
        {
            var targets=Targets(map);if(targets.Length==0)return;if(targets.Length!=expected)throw new InvalidDataException($"Expected {expected} measured fixed-parent profile roles.");
            foreach(var r in targets)
            {
                var parent=r.parent as RectTransform;
                if(!parent||parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0)throw new InvalidDataException("Profile role has no positive fixed owner: "+r.name);
                var size=r.rect.size;var reference=r.anchorMin+Vector2.Scale(r.anchorMax-r.anchorMin,r.pivot);
                var position=r.anchoredPosition+Vector2.Scale(reference-Vector2.one*.5f,parent.rect.size);
                r.anchorMin=r.anchorMax=Vector2.one*.5f;r.anchoredPosition=position;r.sizeDelta=size;
            }
        }
        [MenuItem("Tools/游戏主页/更新玩家资料固定内件锚点")]
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Page),output=Environment.GetEnvironmentVariable("ASTRAL_PROFILE_ANCHOR_GENERATE");
            if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a fresh absolute output.");
            Directory.CreateDirectory(output);byte[] before=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");
            File.WriteAllBytes(Path.Combine(output,"BeforeProfile.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeProfile.prefab.meta"),meta);
            GameObject instance=null;
            try
            {
                instance=(GameObject)PrefabUtility.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Page));instance.SetActive(false);
                var map=instance.GetComponent<BindingMap>();var targets=Targets(map);if(targets.Length!=16)throw new InvalidDataException("Profile16 identity changed.");
                ConfigureNew(map);var commands=targets.ToDictionary(Id,r=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                byte[] merged=EnhanceLayoutAuthor.MergeRects(before,commands);File.WriteAllBytes(path,merged);NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);
                if(!File.ReadAllBytes(path).SequenceEqual(merged)||!File.ReadAllBytes(path+".meta").SequenceEqual(meta))throw new InvalidDataException("Profile import changed undeclared bytes.");
                File.WriteAllBytes(Path.Combine(output,"CandidateProfile.prefab"),merged);
            }
            catch{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);throw;}
            finally{if(instance)Object.DestroyImmediate(instance);}
        }
        static string Id(RectTransform r)
        {
            var s=PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);
            if(!s||AssetDatabase.GetAssetPath(s)!=Page||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s,out string _,out long id))throw new InvalidDataException("Profile source identity lost.");
            return id.ToString(CultureInfo.InvariantCulture);
        }
    }
}
