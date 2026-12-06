using System;
using System.Globalization;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    internal static class CommonMiniAuthor
    {
        const string Home="Assets/Game/Common/Res/Prefab/SingleItemReward.prefab",More="Assets/Game/Common/Res/Prefab/RewardNotice.prefab";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Standard(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static RectTransform[] Targets(BindingMap map,string asset,bool omitRootChildren)=>map.GetComponentsInChildren<RectTransform>(true).Where(r=>r!=map.transform&&(!omitRootChildren||r.parent!=map.transform)&&!Standard(r)&&Own(r,asset)).ToArray();
        static bool Own(RectTransform r,string asset){var s=PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);return !s||AssetDatabase.GetAssetPath(s)==asset;}
        internal static void ConfigureSingle(BindingMap map)=>Configure(map,Home,false,4);
        internal static void ConfigureReward(BindingMap map)=>Configure(map,More,false,3);
        static void Configure(BindingMap map,string asset,bool omitRootChildren,int count)
        {
            var targets=Targets(map,asset,omitRootChildren);if(targets.Length==0)return;if(targets.Length!=count)throw new InvalidDataException("Shared mini artwork role count changed.");
            foreach(var r in targets)
            {
                var parent=r.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0)throw new InvalidDataException("Fixed mini member lacks its measured positive parent: "+r.name);
                var size=r.rect.size;var reference=r.anchorMin+Vector2.Scale(r.anchorMax-r.anchorMin,r.pivot);var position=r.anchoredPosition+Vector2.Scale(reference-Vector2.one*.5f,parent.rect.size);
                r.anchorMin=r.anchorMax=Vector2.one*.5f;r.anchoredPosition=position;r.sizeDelta=size;
            }
        }
        [MenuItem("Tools/游戏主页/更新通用奖励固定内件锚点")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_COMMON_MINI_GEN");if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a fresh absolute output.");Directory.CreateDirectory(output);
            string[] paths={Home,More};var originals=paths.Select(File.ReadAllBytes).ToArray();var metas=paths.Select(p=>File.ReadAllBytes(p+".meta")).ToArray();var merged=new byte[2][];
            try
            {
                for(int i=0;i<paths.Length;i++)
                {
                    File.WriteAllBytes(Path.Combine(output,i==0?"BeforeSingle.prefab":"BeforeReward.prefab"),originals[i]);File.WriteAllBytes(Path.Combine(output,i==0?"BeforeSingle.prefab.meta":"BeforeReward.prefab.meta"),metas[i]);
                    var host=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]));
                    try
                    {
                        host.SetActive(true);var map=host.GetComponent<BindingMap>();var targets=Targets(map,paths[i],false);if(targets.Length!=(i==0?4:3))throw new InvalidDataException("Mini scope differs from measured source.");
                        Configure(map,paths[i],false,i==0?4:3);var changes=targets.ToDictionary(Id,r=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});merged[i]=EnhanceLayoutAuthor.MergeRects(originals[i],changes);
                    }
                    finally{Object.DestroyImmediate(host);}
                }
                for(int i=0;i<paths.Length;i++){File.WriteAllBytes(paths[i],merged[i]);AssetDatabase.ImportAsset(paths[i],ImportAssetOptions.ForceSynchronousImport);if(!File.ReadAllBytes(paths[i]).SequenceEqual(merged[i])||!File.ReadAllBytes(paths[i]+".meta").SequenceEqual(metas[i]))throw new InvalidDataException("Mini import changed undeclared bytes.");File.WriteAllBytes(Path.Combine(output,i==0?"CandidateSingle.prefab":"CandidateReward.prefab"),merged[i]);}
            }
            catch{for(int i=0;i<paths.Length;i++){File.WriteAllBytes(paths[i],originals[i]);File.WriteAllBytes(paths[i]+".meta",metas[i]);}throw;}
        }
        static string Id(RectTransform r){var s=PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);if(!s||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s,out string _,out long id))throw new InvalidDataException("Mini source identity missing.");return id.ToString(CultureInfo.InvariantCulture);}
    }
}
