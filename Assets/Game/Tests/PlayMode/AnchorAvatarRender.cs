#if UNITY_EDITOR
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorAvatarRender
    {
        const string Prefab="Assets/Game/Common/Res/Prefab/HeroAvatar.prefab";
        sealed class Sample
        {
            internal string Key;internal BindingMap Map;internal RectTransform Slot;
            internal bool Tower,Potion,FactoryDetails,FactoryStars;
        }

        [UnityTest]
        public IEnumerator AllConsumerFamiliesKeepActualGlyphsStarsAndClipPixelsAtFourRatios()
        {
            var original=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            Assert.That(original,Is.Not.Null);
            bool converted=original.GetComponent<AuthoredHeightLayout>();
            string folder=Environment.GetEnvironmentVariable("ASTRAL_AVATAR_ANCHOR_QA");
            if(string.IsNullOrWhiteSpace(folder))folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/anchor-review/Avatar/Render"));
            var baseline=AnchorRenderScope.Baseline(folder,converted);
            string output=Path.Combine(folder,converted?"After":"Before");
            var proof=new AnchorRenderScope.Proof{phase=converted?"AfterFixedArtwork":"BeforeFractionalArtwork",prefabGuid=AssetDatabase.AssetPathToGUID(Prefab),
                method="Real small HeroAvatar and real ShowStars/LevelBinder,16 source-consumer family slots plus3 clipped probes. Fixed slots84/108/126/129, actual square fitter input and dynamic Potion square. Height-match four viewports; actual source consumer identities counted separately from saved text. Fixture portraits/selection and clipping do not claim full Tower/Potion/Reward page reconstruction."};
            bool allFixed=true;
            var face=Load("Assets/Game/Modules/Arena/Res/Textures/LobbyControls/C1001AvatarRoom.png");
            var role=Load("Assets/Game/Common/Res/Textures/Formation/Controls/IconMenuWarrior.png");
            var levelFrame=Load("Assets/Game/Common/Res/Textures/Formation/Controls/BattlePvpHudBarBg.png");
            var element=Load("Assets/Game/Modules/Arena/Res/Textures/Tower/GameHudBarFire.png");
            try
            {
                foreach(var resolution in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024)})
                {
                    using var scope=new AnchorRenderScope(resolution);var samples=new List<Sample>();
                    // The real Tower list prefers1035 width under a .597*.78 column and162-high rows.
                    // This is an explicit fixture of those current owners, not an observed full page size.
                    float rowWidth=Mathf.Min(1035,resolution.x/(resolution.y/1080f)*.597f*.78f);
                    string[] keys={"Base","Reward","Winning0","Winning1","Winning2","Winning3","Defending0","Defending1","Defending2","Defending3","Captain","Defender0","Defender1","Defender2","Defender3","Potion"};
                    for(int i=0;i<keys.Length;i++)
                    {
                        bool fitter=i>=11&&i<15;float size=i>=2&&i<6?84:i>=6&&i<10?129:i==10?108:i==15?145*.87f:126;
                        var slot=AnchorRenderScope.Box(scope.Root.transform,keys[i]+"Slot",Vector2.one*size,new Vector2((i%4-1.5f)*190,(1.5f-i/4)*170-50));
                        RectTransform parent=slot;
                        if(fitter)
                        {
                            slot.sizeDelta=new Vector2(rowWidth*.122f,162*.778f);
                            parent=AnchorRenderScope.Box(slot,"Square",Vector2.zero,Vector2.zero);Fill(parent);
                            var fit=parent.gameObject.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fit.aspectRatio=1;
                        }
                        var instance=Object.Instantiate(original,parent,false);Fill((RectTransform)instance.transform);
                        var sample=new Sample{Key=keys[i],Map=instance.GetComponent<BindingMap>(),Slot=slot,Tower=i>=2&&i<15,Potion=i==15,
                            FactoryDetails=i<10||i>=11,FactoryStars=i<2||i==15};
                        if(i==15)
                        {
                            var outline=AnchorRenderScope.Box(slot,"Selected",Vector2.one*(145),Vector2.zero).gameObject.AddComponent<Image>();
                            outline.sprite=Load("Assets/Game/Common/Res/Textures/Select.png");outline.type=Image.Type.Sliced;outline.raycastTarget=false;
                            outline.transform.SetAsFirstSibling();
                        }
                        samples.Add(sample);
                    }
                    var viewport=AnchorRenderScope.Box(scope.Root.transform,"ClippedRow",new Vector2(650,96),new Vector2(0,410));
                    viewport.gameObject.AddComponent<RectMask2D>();
                    for(int i=0;i<3;i++)
                    {
                        var slot=AnchorRenderScope.Box(viewport,"ClipSlot"+i,Vector2.one*126,new Vector2((i-1)*180,22));
                        var instance=Object.Instantiate(original,slot,false);Fill((RectTransform)instance.transform);
                        samples.Add(new Sample{Key="Clip"+i,Map=instance.GetComponent<BindingMap>(),Slot=slot,FactoryDetails=true,FactoryStars=true});
                    }
                    scope.Layer();Canvas.ForceUpdateCanvases();yield return null;
                    int[] grades={3,6,4,1,5,2,0};
                    for(int state=0;state<grades.Length;state++)
                    {
                        foreach(var s in samples)
                        {
                            var map=s.Map;var root=(RectTransform)map.transform;
                            if(s.Potion)s.Slot.sizeDelta=Vector2.one*(state==4?118:state==5?174:145*.87f);
                            var portrait=map.Require<Image>("face");portrait.sprite=face;portrait.enabled=true;
                            var roleImage=map.Require<Image>("role");roleImage.sprite=role;roleImage.enabled=true;
                            roleImage.gameObject.SetActive(state==0?s.FactoryDetails:state!=3);
                            var level=map.Require<BindingMap>("level");level.gameObject.SetActive(state==0?s.FactoryStars:true);
                            var frame=level.Require<Image>("frame");frame.sprite=levelFrame;frame.enabled=true;
                            var plate=level.Require<Image>("element");plate.sprite=element;plate.enabled=true;
                            HeroLevelBadgeBinder.Show(level,state%3==0?1:state%3==1?9:60);
                            map.Require<GameObject>("stars").SetActive(state==0?s.FactoryStars:true);
                            float scale=s.Tower||state==2?1.115625f:1;
                            HeroAvatarBinder.ShowStars(map,grades[state],state%3==0?0:state%3==1?2:6,scale);
                            var rail=(RectTransform)map.Require<GameObject>("stars").transform;
                            allFixed&=Center(rail);
                            for(int i=0;i<6;i++)allFixed&=Center(map.Require<Image>("star"+i).rectTransform);
                            var levelRect=(RectTransform)level.transform;allFixed&=Center(levelRect);
                            // The existing geometric star-centering regression remains a behavior contract.
                            if(grades[state]>0)
                            {
                                var first=map.Require<Image>("star0").rectTransform;var last=map.Require<Image>("star"+(grades[state]-1)).rectTransform;
                                float left=root.InverseTransformPoint(first.TransformPoint(first.rect.min)).x;
                                float right=root.InverseTransformPoint(last.TransformPoint(last.rect.max)).x;
                                Assert.That((left+right)*.5f,Is.EqualTo(root.rect.center.x).Within(.02f),s.Key);
                            }
                        }
                        Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                        var row=new AnchorRenderScope.Frame{width=resolution.x,height=resolution.y,state="Grade"+grades[state]};proof.frames.Add(row);
                        foreach(var s in samples)
                        {
                            var map=s.Map;scope.Add(row,s.Key+"/Root",(RectTransform)map.transform);
                            var layout=map.GetComponent<AuthoredHeightLayout>();
                            if(layout)
                            {
                                Assert.That(layout.AuthoredHeight,Is.EqualTo(126));
                                var artwork=(RectTransform)map.Require<Image>("face").transform.parent;
                                Assert.That(artwork.rect.size,Is.EqualTo(Vector2.one*126));
                                Assert.That(artwork.localScale.x,Is.EqualTo(((RectTransform)map.transform).rect.height/126).Within(.0001f));
                                Assert.That(artwork.localScale.x,Is.EqualTo(artwork.localScale.y).Within(.0001f));
                            }
                            Add("Face",map.Require<Image>("face").rectTransform);Add("Class",map.Require<Image>("role").rectTransform);
                            Add("Rail",(RectTransform)map.Require<GameObject>("stars").transform);
                            for(int i=0;i<6;i++)Add("Star"+i,map.Require<Image>("star"+i).rectTransform);
                            var badge=map.Require<BindingMap>("level");Add("Level",(RectTransform)badge.transform);
                            Add("LevelFrame",badge.Require<Image>("frame").rectTransform);Add("Element",badge.Require<Image>("element").rectTransform);
                            var label=badge.Require<GameText>("value");Add("Value",label.rectTransform);
                            if(label.enabled&&label.gameObject.activeInHierarchy)scope.Glyphs(row,s.Key+"/Value",label);
                            void Add(string key,RectTransform rect)=>scope.Add(row,s.Key+"/"+key,rect);
                        }
                        scope.Add(row,"ClipViewport",viewport);
                        var prior=AnchorRenderScope.Prior(baseline,resolution,row.state);
                        row.crop=prior!=null?prior.crop:scope.Crop(row.quads.ConvertAll(q=>q.corners),8);
                        scope.Capture(row,output,prior);
                    }
                }
            }
            finally{AnchorRenderScope.Save(output,proof);}
            Assert.That(converted&&allFixed,Is.True,"Genuine original28 frames saved before requiring fixed inner artwork, nested level roots and runtime star rail anchors.");
        }

        static bool Center(RectTransform r)=>r.anchorMin==Vector2.one*.5f&&r.anchorMax==r.anchorMin;
        static void Fill(RectTransform r){r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.pivot=Vector2.one*.5f;r.offsetMin=r.offsetMax=Vector2.zero;}
        static Sprite Load(string path){var value=AssetDatabase.LoadAssetAtPath<Sprite>(path);Assert.That(value,Is.Not.Null,path);return value;}
    }
}
#endif
