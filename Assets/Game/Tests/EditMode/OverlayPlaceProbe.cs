#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    public sealed class OverlayPlaceProbe
    {
        static readonly string[] Assets={"Assets/Game/Modules/Arena/Res/Prefab/ArenaDirectory.prefab","Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab","Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab","Assets/Game/Modules/BattleScene/Res/Prefab/BattleResult.prefab"};
        static RectTransform[] Roles(GameObject root,int index)
        {
            var map=root.GetComponent<BindingMap>();
            if(index==0)return new[]{map.Require<GameObject>("choice").GetComponent<BindingMap>().Require<RectTransform>("body")};
            if(index==1)return new[]{(RectTransform)map.Require<GameText>("confirmTitle").GetComponentInParent<BindingMap>(true).transform};
            if(index==2)return new[]{(RectTransform)map.Require<BindingMap>("confirmation").transform};
            return new[]{map.Require<RectTransform>("emblem"),(RectTransform)root.transform.Find("EmblemBand")};
        }
        [Test]public void FiveOverlayPlacementsUseStandardAxes()
        {
            int count=0;for(int i=0;i<Assets.Length;i++)foreach(var rect in Roles(AssetDatabase.LoadAssetAtPath<GameObject>(Assets[i]),i)){count++;Assert.That(Axis(rect.anchorMin.x,rect.anchorMax.x)&&Axis(rect.anchorMin.y,rect.anchorMax.y),Is.True,Assets[i]+"/"+rect.name);}Assert.That(count,Is.EqualTo(5));
        }
        [Test]public void ActualOverlayParentsAndAllChildrenKeepTheirRectangles()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_OVERLAY_PLACE_PROBE");Assert.That(Path.IsPathRooted(folder),Is.True);Assert.That(Directory.Exists(folder),Is.False);var rows=new JArray();
            foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1080)})
            {
                float scale=viewport.y/1080f;var frame=new GameObject("OverlayFrame",typeof(RectTransform)).GetComponent<RectTransform>();frame.sizeDelta=new Vector2(viewport.x/scale,1080);frame.localScale=new Vector3(scale,scale,1);frame.gameObject.SetActive(false);
                try{for(int i=0;i<Assets.Length;i++)
                {
                    var root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Assets[i]),frame);
                    try
                    {
                        foreach(var layout in root.GetComponents<ILayoutController>()){layout.SetLayoutHorizontal();layout.SetLayoutVertical();}
                        if(i==3)
                        {
                            var type=typeof(UIBaseView).Assembly.GetType("AstralOath.Client.Common.UIBaseView");
                            var resultType=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("AstralOath.Client.BattleScene.BattleResult")).First(t=>t!=null);
                            var view=Activator.CreateInstance(resultType);
                            type.GetMethod("Attach",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(view,new object[]{root});
                        }
                        var roles=Roles(root,i);foreach(var role in roles)
                        {
                            Assert.That(role,Is.Not.Null);var parent=(RectTransform)role.parent;Assert.That(parent.rect.width,Is.GreaterThan(0));Assert.That(parent.rect.height,Is.GreaterThan(0));
                            var nodes=new JArray();foreach(var node in role.GetComponentsInChildren<RectTransform>(true))nodes.Add(new JObject{["path"]=PathOf(role,node),["rect"]=Rect(node),["active"]=node.gameObject.activeSelf,["types"]=new JArray(node.GetComponents<Component>().Select(c=>c.GetType().FullName))});
                            rows.Add(new JObject{["asset"]=Assets[i],["viewport"]=new JArray(viewport.x,viewport.y),["path"]=PathOf(root.transform,role),["parent"]=Rect(parent),["nodes"]=nodes});
                        }
                    }finally{Object.DestroyImmediate(root);}
                }}finally{Object.DestroyImmediate(frame.gameObject);}
            }
            Assert.That(rows.Count,Is.EqualTo(20));Directory.CreateDirectory(folder);var data=new JObject{["rows"]=rows,["scope"]="Five original overlay roots and complete child subtrees at four real height-scaled RectTransform parents. Inactive source instances with existing layout controllers; no model/audio/animation/interaction acceptance. Battle emblem is an intentional zero-size origin and its positive parent is measured."};File.WriteAllText(Path.Combine(folder,"Geometry.json"),data.ToString());string before=Environment.GetEnvironmentVariable("ASTRAL_OVERLAY_PLACE_BEFORE");if(!string.IsNullOrEmpty(before)){Equal(JObject.Parse(File.ReadAllText(before)),data,"root");File.WriteAllText(Path.Combine(folder,"Passed.txt"),"All20 roles/parent/child rectangles <=.003px; scale/pivot/rotation/state exact.");}
        }
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static string PathOf(Transform root,Transform node)=>root==node?"Root":PathOf(root,node.parent)+"/"+node.GetSiblingIndex();
        static JObject Rect(RectTransform r){var points=new Vector3[4];r.GetWorldCorners(points);return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["corners"]=new JArray(points.Select(p=>new JArray(p.x,p.y,p.z))),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["pivot"]=new JArray(r.pivot.x,r.pivot.y),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w)};}
        static void Equal(JToken a,JToken b,string path)
        {
            if(path.EndsWith("/size")||path.Contains("/corners/")){Assert.That(a.Count(),Is.EqualTo(b.Count()),path);float squared=0;for(int i=0;i<a.Count();i++){float d=(float)a[i]-(float)b[i];squared+=d*d;}Assert.That(Mathf.Sqrt(squared),Is.LessThanOrEqualTo(.003f),path);return;}
            if(a is JObject obj){Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),path);foreach(var p in obj.Properties())Equal(p.Value,b[p.Name],path+"/"+p.Name);}
            else if(a is JArray){Assert.That(a.Count(),Is.EqualTo(b.Count()),path);for(int i=0;i<a.Count();i++)Equal(a[i],b[i],path+"/"+i);}
            else if(a.Type==JTokenType.Integer||a.Type==JTokenType.Float)Assert.That((float)b,Is.EqualTo((float)a),path);
            else Assert.That(JToken.DeepEquals(a,b),Is.True,path);
        }
    }
}
#endif
