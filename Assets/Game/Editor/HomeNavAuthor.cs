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
    internal static class HomeNavAuthor
    {
        const string Home="Assets/Game/Modules/Home/Res/Prefab/HomeWindow.prefab",More="Assets/Game/Modules/Home/Res/Prefab/HomeMoreMenu.prefab";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Standard(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static RectTransform[] Targets(BindingMap map,string asset,bool omitRootChildren)=>map.GetComponentsInChildren<RectTransform>(true).Where(r=>r!=map.transform&&(!omitRootChildren||r.parent!=map.transform)&&!Standard(r)&&Own(r,asset)).ToArray();
        static bool Own(RectTransform r,string asset){var s=PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);return !s||AssetDatabase.GetAssetPath(s)==asset;}
        // Only unavailable main links add a fixed lock. Existing prefabs can still have
        // the legacy battle lock, while newly generated ones no longer include it.
        static int FixedLinkLocks(BindingMap map)
        {
            var name=Client.Core.NodeLabel.Format("Unavailable source lock");
            return Client.Home.HomeFeatureLabels.Main.Count(id =>
                map.Require<GameButton>("feature."+id).transform.Find(name) != null);
        }
        internal static void ConfigureHome(BindingMap map)=>Configure(map,Home,true,3+FixedLinkLocks(map));
        internal static void ConfigureMore(BindingMap map)=>Configure(map,More,false,6+FixedLinkLocks(map));
        static void Configure(BindingMap map,string asset,bool omitRootChildren,int count)
        {
            var targets=Targets(map,asset,omitRootChildren);if(targets.Length==0)return;if(targets.Length!=count)throw new InvalidDataException("Home fixed navigation role count changed.");
            foreach(var r in targets)
            {
                var parent=r.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0)throw new InvalidDataException("Fixed navigation member lacks its measured positive parent: "+r.name);
                var size=r.rect.size;var reference=r.anchorMin+Vector2.Scale(r.anchorMax-r.anchorMin,r.pivot);var position=r.anchoredPosition+Vector2.Scale(reference-Vector2.one*.5f,parent.rect.size);
                r.anchorMin=r.anchorMax=Vector2.one*.5f;r.anchoredPosition=position;r.sizeDelta=size;
            }
        }
        [MenuItem("Tools/游戏主页/更新主页固定内件锚点")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_HOME_NAV_GEN");if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a fresh absolute output.");Directory.CreateDirectory(output);
            string[] paths={Home,More};var originals=paths.Select(File.ReadAllBytes).ToArray();var metas=paths.Select(p=>File.ReadAllBytes(p+".meta")).ToArray();var merged=new byte[2][];
            try
            {
                for(int i=0;i<paths.Length;i++)
                {
                    File.WriteAllBytes(Path.Combine(output,i==0?"BeforeHome.prefab":"BeforeMore.prefab"),originals[i]);File.WriteAllBytes(Path.Combine(output,i==0?"BeforeHome.prefab.meta":"BeforeMore.prefab.meta"),metas[i]);
                    var host=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]));
                    try
                    {
                        host.SetActive(true);
                        var map=host.GetComponent<BindingMap>();
                        var targets=Targets(map,paths[i],i==0);
                        int expected=(i==0?3:6)+FixedLinkLocks(map);
                        if(targets.Length!=expected)throw new InvalidDataException("Navigation scope differs from measured source.");
                        Configure(map,paths[i],i==0,expected);
                        var changes=targets.ToDictionary(Id,r=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                        merged[i]=EnhanceLayoutAuthor.MergeRects(originals[i],changes);
                    }
                    finally{Object.DestroyImmediate(host);}
                }
                for(int i=0;i<paths.Length;i++){File.WriteAllBytes(paths[i],merged[i]);AssetDatabase.ImportAsset(paths[i],ImportAssetOptions.ForceSynchronousImport);if(!File.ReadAllBytes(paths[i]).SequenceEqual(merged[i])||!File.ReadAllBytes(paths[i]+".meta").SequenceEqual(metas[i]))throw new InvalidDataException("Navigation import changed undeclared bytes.");File.WriteAllBytes(Path.Combine(output,i==0?"CandidateHome.prefab":"CandidateMore.prefab"),merged[i]);}
            }
            catch{for(int i=0;i<paths.Length;i++){File.WriteAllBytes(paths[i],originals[i]);File.WriteAllBytes(paths[i]+".meta",metas[i]);}throw;}
        }
        static string Id(RectTransform r){var s=PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);if(!s||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s,out string _,out long id))throw new InvalidDataException("Navigation source identity missing.");return id.ToString(CultureInfo.InvariantCulture);}
    }
}
