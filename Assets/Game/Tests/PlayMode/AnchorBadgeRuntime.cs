#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorBadgeRuntime
    {
        const string Path="Assets/Game/Common/Res/Prefab/NotificationBadge.prefab";

        [UnityTest]
        public IEnumerator RealBadgeBinderKeepsNumberDotAndHiddenStatesAtFourRatios()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var original=prefab.GetComponent<BindingMap>().Require<GameText>("label").rectTransform;
            bool converted=original.anchorMin==Vector2.one*.5f&&original.anchorMax==original.anchorMin;
            string folder=AnchorRenderScope.Folder("ASTRAL_BADGE_RUNTIME_QA","BadgeRuntime");
            var before=AnchorRenderScope.Baseline(folder,converted);
            string output=System.IO.Path.Combine(folder,converted?"After":"Before");
            var proof=new AnchorRenderScope.Proof{phase=converted?"AfterFixed":"BeforeProportional",prefabGuid=AssetDatabase.AssetPathToGUID(Path),
                method="Real NotificationBadgeBinder.Set: normal+9, maximum+15, notification dot and zero hidden. Four height-match offscreen viewports and the same two source slots plus two adaptation probes; preserves existing runtime right-edge geometry, not a full equipment page."};
            try
            {
                foreach(var resolution in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024)})
                {
                    using var scope=new AnchorRenderScope(resolution);
                    var panel=AnchorRenderScope.Box(scope.Root.transform,"RuntimeSamples",new Vector2(660,420),Vector2.zero);
                    var maps=new List<BindingMap>();
                    var sizes=new[]{new Vector2(52.245f,37.41f),new Vector2(46.5f,45),new Vector2(32,27),new Vector2(80,61.5f)};
                    for(int column=0;column<sizes.Length;column++)
                        for(int row=0;row<4;row++)
                        {
                            var instance=Object.Instantiate(prefab,panel,false);instance.name="Runtime"+column+row;
                            var rect=(RectTransform)instance.transform;rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                            rect.sizeDelta=sizes[column];rect.anchoredPosition=new Vector2((column-1.5f)*150,135-row*90);
                            var map=instance.GetComponent<BindingMap>();maps.Add(map);
                            var binder=new NotificationBadgeBinder(map);
                            // Exercise both directions across the cached Set state before the target state.
                            binder.Set(true,15,15);binder.Set(false,9,15);
                            binder.Set(row==2,row==0?9:row==1?15:0,15);
                            var label=map.Require<GameText>("label");var mark=map.Require<Image>("mark");
                            Assert.That(instance.activeSelf,Is.EqualTo(row!=3));
                            Assert.That(label.enabled,Is.EqualTo(row<2));
                            Assert.That(label.text,Is.EqualTo(row==0?"+9":row==1?"+15":string.Empty));
                            Assert.That(label.rectTransform.anchorMin,Is.EqualTo(new Vector2(1,.5f)));
                            Assert.That(label.rectTransform.anchorMax,Is.EqualTo(label.rectTransform.anchorMin));
                            Assert.That(mark.rectTransform.localScale,Is.EqualTo(row<2?Vector3.one:new Vector3(.48f,.48f,1)));
                            if(row<2)Assert.That(mark.sprite,Is.SameAs(map.Require<Image>(row==0?"normalPlate":"maximumPlate").sprite));
                        }
                    scope.Layer();Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                    var frame=new AnchorRenderScope.Frame{width=resolution.x,height=resolution.y,state="Runtime"};proof.frames.Add(frame);
                    for(int i=0;i<maps.Count;i++)
                    {
                        var map=maps[i];var group=map.Require<RectTransform>("sourceGroup");var label=map.Require<GameText>("label");
                        Assert.That(group.rect.size,Is.EqualTo(new Vector2(66,45)));
                        float expected=((RectTransform)map.transform).rect.height/45;
                        Assert.That(group.localScale.x,Is.EqualTo(expected).Within(.0001f));Assert.That(group.localScale.y,Is.EqualTo(expected).Within(.0001f));
                        scope.Add(frame,"Runtime"+i+"/Group",group);scope.Add(frame,"Runtime"+i+"/Mark",map.Require<Image>("mark").rectTransform);
                        scope.Add(frame,"Runtime"+i+"/Text",label.rectTransform);
                        if(label.enabled&&label.gameObject.activeInHierarchy)scope.Glyphs(frame,"Runtime"+i,label);
                    }
                    var prior=AnchorRenderScope.Prior(before,resolution,"Runtime");
                    frame.crop=prior!=null?prior.crop:scope.Crop(frame.quads.ConvertAll(quad=>quad.corners),10);
                    scope.Capture(frame,output,prior);
                }
            }
            finally{AnchorRenderScope.Save(output,proof);}
            Assert.That(converted,Is.True,"Genuine original runtime states saved before failing the base fixed-text contract.");
        }
    }
}
#endif
