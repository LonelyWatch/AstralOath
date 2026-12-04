#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorBadgeRender
    {
        const string Path="Assets/Game/Common/Res/Prefab/NotificationBadge.prefab";

        [UnityTest]
        public IEnumerator FixedEnhancementAndUnreadVariantKeepTheirGlyphsAndPixelsAtFourRatios()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var source=prefab.GetComponent<BindingMap>().Require<GameText>("label").rectTransform;
            bool converted=source.anchorMin==Vector2.one*.5f&&source.anchorMax==source.anchorMin;
            string folder=AnchorRenderScope.Folder("ASTRAL_BADGE_ANCHOR_QA","BadgeRender");
            var before=AnchorRenderScope.Baseline(folder,converted);string output=System.IO.Path.Combine(folder,converted?"After":"Before");
            var proof=new AnchorRenderScope.Proof{phase=converted?"AfterFixed":"BeforeProportional",prefabGuid=AssetDatabase.AssetPathToGUID(Path),
                method="Real small shared badge and actual ChatEntry unread child. Height-match offscreen fixture at four viewports; EquipmentItemCard52.245x37.41 and EquipmentSlot46.5x45 source slots plus two stress sizes. Only geometry/font/glyph/pixel preservation; no full live equipment/mail page claim."};
            var entry=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/ChannelChat/Res/Prefab/ChatEntry.prefab");
            var unread=entry.GetComponent<BindingMap>().Require<BindingMap>("unreadBadge").gameObject;
            bool allFixed=true;
            try
            {
                foreach(var resolution in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024)})
                {
                    using var scope=new AnchorRenderScope(resolution);
                    var panel=AnchorRenderScope.Box(scope.Root.transform,"BadgeSamples",new Vector2(800,330),Vector2.zero);
                    var maps=new List<BindingMap>();var labels=new List<GameText>();
                    var sizes=new[]{new Vector2(52.245f,37.41f),new Vector2(46.5f,45),new Vector2(32,27),new Vector2(80,61.5f),new Vector2(57,45)};
                    for(int column=0;column<sizes.Length;column++)
                        for(int row=0;row<3;row++)
                        {
                            var instance=Object.Instantiate(column==4?unread:prefab,panel,false);instance.name="Badge"+column+row;instance.SetActive(true);
                            var rect=(RectTransform)instance.transform;rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                            rect.sizeDelta=sizes[column];rect.anchoredPosition=new Vector2((column-2)*145,90-row*90);
                            var map=instance.GetComponent<BindingMap>();maps.Add(map);var label=map.Require<GameText>("label");labels.Add(label);
                            map.Require<Image>("mark").gameObject.SetActive(column==4);
                            map.Require<Image>("normalPlate").gameObject.SetActive(column!=4&&row<2);
                            map.Require<Image>("maximumPlate").gameObject.SetActive(column!=4&&row==2);
                            label.enabled=true;label.text=column==4?(row==0?"0":row==1?"9":"15"):(row==0?"+0":row==1?"+9":"+15");
                        }
                    scope.Layer();Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                    var frame=new AnchorRenderScope.Frame{width=resolution.x,height=resolution.y,state="Badge"};proof.frames.Add(frame);
                    for(int i=0;i<maps.Count;i++)
                    {
                        var map=maps[i];var label=labels[i];var group=map.Require<RectTransform>("sourceGroup");
                        Assert.That(group.rect.size,Is.EqualTo(new Vector2(66,45)));
                        float expected=((RectTransform)map.transform).rect.height/45;
                        Assert.That(group.localScale.x,Is.EqualTo(expected).Within(.0001f));Assert.That(group.localScale.y,Is.EqualTo(expected).Within(.0001f));
                        if(i<12)allFixed&=label.rectTransform.anchorMin==Vector2.one*.5f&&label.rectTransform.anchorMax==label.rectTransform.anchorMin;
                        else allFixed&=label.rectTransform.anchorMin==Vector2.zero&&label.rectTransform.anchorMax==Vector2.one&&Vector2.Distance(label.rectTransform.rect.size,new Vector2(66,45))<.001f;
                        scope.Add(frame,"Badge"+i+"/Group",group);scope.Add(frame,"Badge"+i+"/Text",label.rectTransform);
                        scope.Glyphs(frame,"Badge"+i,label);
                    }
                    var prior=AnchorRenderScope.Prior(before,resolution,"Badge");
                    frame.crop=prior!=null?prior.crop:scope.Crop(frame.quads.ConvertAll(quad=>quad.corners),10);
                    scope.Capture(frame,output,prior);
                }
            }
            finally{AnchorRenderScope.Save(output,proof);}
            Assert.That(converted&&allFixed,Is.True,"Actual original badge captures saved. Base enhancement and unread override must both use their declared fixed group rectangles.");
        }
    }
}
#endif
