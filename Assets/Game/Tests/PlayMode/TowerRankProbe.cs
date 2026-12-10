#if UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using TestArt = global::AstralOath.Editor.TestCharacterArt;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class TowerRankProbe
    {
        [UnityTest,Timeout(45000)]
        public IEnumerator ExistingFormationFooterRendersTheProfileRankAtThreeRatios()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_RANK_TOWER_QA");
            if(string.IsNullOrWhiteSpace(output))Assert.Ignore("Set a fresh absolute RankFix screenshot directory.");
            Assert.That(Path.IsPathRooted(output),Is.True);
            Assert.That(Directory.Exists(output),Is.False,"Preserve earlier captures.");
            Directory.CreateDirectory(output);
            var frames=new JArray();
            var report=new JObject{["status"]="Running",["method"]="Full saved ArenaTower prefab, existing semantic layout owners and actual PaintFormationFooter. Only read DTO fields are supplied; no request/economic callbacks or models/audio. This is a footer presentation fixture, not an interactive live account test.",["frames"]=frames};
            void Save()=>File.WriteAllText(Path.Combine(output,"Receipt.json"),report.ToString());
            Save();
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var original=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab");
            foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(1280,1024)})
            {
                using var render=new AnchorRenderScope(size);
                using var life=new BindingScope(default);
                using var windows=new WindowCoordinator(life.Token);
                var root=Object.Instantiate(original,render.Root.transform,false);
                try
                {
                    root.SetActive(true);
                    foreach(var item in root.GetComponentsInChildren<Behaviour>(true))
                        if(item is AudioSource||item is Animator||item is Animation||item is RawImage)item.enabled=false;
                    foreach(var particles in root.GetComponentsInChildren<ParticleSystem>(true))particles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                    var map=root.GetComponent<BindingMap>();
                    var overlay=map.Require<GameObject>("overlay");overlay.SetActive(true);
                    var ui=overlay.GetComponent<BindingMap>();
                    ui.Require<GameObject>("scene").SetActive(true);ui.Require<GameObject>("history").SetActive(false);
                    foreach(var group in new[]{root.GetComponent<CanvasGroup>(),overlay.GetComponent<CanvasGroup>()})if(group)group.alpha=1;
                    var view=new ArenaTower();
                    typeof(UIBaseView).GetMethod("Attach",flags).Invoke(view,new object[]{root});
                    var labels=(ILocaleService)Activator.CreateInstance(typeof(ThumbnailRefCapture).GetNestedType("Labels",BindingFlags.NonPublic),true);
                    Task Forbidden()=>throw new InvalidOperationException("The rank fixture cannot invoke navigation or economic callbacks.");
                    var binder=new ArenaTowerBinder(view,labels,windows,_=>throw new InvalidOperationException(),(_,__)=>throw new InvalidOperationException(),
                        _=>throw new InvalidOperationException(),(_,__,___)=>throw new InvalidOperationException(),TestArt.Open(life),Forbidden,Forbidden,Forbidden,_=>throw new InvalidOperationException());
                    var data=new TowerPageDto{playerName="RankArtwork",rankId="master",flags=5,winStreak=2};
                    typeof(ArenaTowerBinder).GetField("pageData",flags).SetValue(binder,data);
                    var paint=typeof(ArenaTowerBinder).GetMethod("PaintFormationFooter",flags);
                    render.Layer();
                    foreach(int rank in new[]{2,70,150})
                    {
                        data.playerRank=rank;data.opponentRank=rank;
                        paint.Invoke(binder,new object[]{ui,new TowerStageDto{stage=3,reward=20}});
                        Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                        var frame=new AnchorRenderScope.Frame{width=size.x,height=size.y,state="Rank"+rank,crop=new Rect(0,0,size.x,size.y)};
                        foreach(string key in new[]{"playerRank","opponentRank"})
                        {
                            var value=ui.Require<GameText>(key);
                            Assert.That(value.text,Is.EqualTo(rank.ToString(CultureInfo.InvariantCulture)));
                            render.Add(frame,key,value.rectTransform);render.Glyphs(frame,key,value);
                            var prefix=ui.Require<Image>(key+"Prefix");render.Add(frame,key+"Prefix",prefix.rectTransform);
                            var digits=frame.quads.Where(q=>q.key.StartsWith(key+"/Glyph",StringComparison.Ordinal)).ToArray();
                            Assert.That(digits.Length,Is.EqualTo(rank.ToString(CultureInfo.InvariantCulture).Length));
                            var prefixPoints=render.Corners(prefix.rectTransform);
                            float left=digits.Min(q=>q.corners.Min(v=>v.x));
                            Assert.That(prefixPoints.Max(v=>v.x),Is.LessThanOrEqualTo(left+2),key+" prefix must precede the actual digit geometry.");
                            foreach(var point in prefixPoints.Concat(digits.SelectMany(q=>q.corners)))
                            {Assert.That(point.x,Is.InRange(-1f,size.x+1f));Assert.That(point.y,Is.InRange(-1f,size.y+1f));}
                        }
                        render.Capture(frame,output,null);
                        frames.Add(new JObject{["width"]=frame.width,["height"]=frame.height,["state"]=frame.state,["image"]=frame.image,
                            ["crop"]=new JObject{["x"]=frame.crop.x,["y"]=frame.crop.y,["width"]=frame.crop.width,["height"]=frame.crop.height},
                            ["quads"]=new JArray(frame.quads.Select(quad=>new JObject{["key"]=quad.key,["fontGuid"]=quad.fontGuid,
                                ["logicalSize"]=new JObject{["x"]=quad.logicalSize.x,["y"]=quad.logicalSize.y},
                                ["localScale"]=new JObject{["x"]=quad.localScale.x,["y"]=quad.localScale.y,["z"]=quad.localScale.z},
                                ["corners"]=new JArray(quad.corners.Select(point=>new JObject{["x"]=point.x,["y"]=point.y}))}))});Save();
                    }
                }
                finally{Object.Destroy(root);}
                yield return null;
            }
            report["status"]="Passed";Save();
        }
    }
}
#endif
