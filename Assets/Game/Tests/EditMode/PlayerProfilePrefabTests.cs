using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using File = global::AstralOath.Editor.NameFiles;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using ProfileView=AstralOath.Client.PlayerProfile.PlayerProfile;
namespace AstralOath.Client.Tests
{
    public sealed class PlayerProfilePrefabTests
    {
        [Test] public void PageReceivesScopedCharacterArt()
        {
            var parameters = typeof(AstralOath.Client.PlayerProfile.PlayerProfileBinder).GetConstructors().Single().GetParameters();
            Assert.That(parameters.Any(parameter => parameter.Name == "characterArt" &&
                parameter.ParameterType.FullName == "AstralOath.Client.CharacterPresentation.CharacterUiArt"), Is.True);
        }
        [Test] public void AccountAvatarReusesTheCommonMaskedFaceAndKeepsTheProfileRing()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var map = prefab.GetComponent<BindingMap>();
            var face = map.Require<Image>("avatar");
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(face);
            Assert.That(AssetDatabase.GetAssetPath(source), Is.EqualTo("Assets/Game/Common/Res/Prefab/PlayerAvatar.prefab"));
            var avatar = map.Require<GameObject>("avatarRoot");
            Assert.That(face, Is.SameAs(avatar.GetComponent<BindingMap>().Require<Image>("portrait")));
            var clip = face.GetComponentInParent<Mask>(true);
            Assert.That(clip, Is.Not.Null);
            Assert.That(clip.showMaskGraphic, Is.False);
            Assert.That(((RectTransform)avatar.transform).sizeDelta, Is.EqualTo(Vector2.one * 180f));
            var frame = avatar.GetComponent<BindingMap>().Require<Image>("frame");
            Assert.That(AssetDatabase.GetAssetPath(frame.sprite),
                Is.EqualTo("Assets/Game/Common/Res/Textures/HeroRoster/PortraitFrame.png"));
        }

        [Test] public void ProfileRankUsesTheHomePrefixSpriteAndSharedBitmapDigits()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var map = prefab.GetComponent<BindingMap>();
            var rank = map.Require<GameText>("rank");
            Assert.That(AssetDatabase.GetAssetPath(rank.font), Is.EqualTo("Assets/Game/Common/Res/Fonts/HeroLevelDigits.asset"));
            Assert.That(rank.fontSharedMaterial, Is.SameAs(rank.font.material));
            Assert.That(rank.fontSize, Is.EqualTo(33.75f));
            var prefix = map.Require<Image>("rankPrefix");
            Assert.That(AssetDatabase.GetAssetPath(prefix.sprite), Is.EqualTo("Assets/Game/Modules/Home/Res/Textures/Header/HeroRank.png"));
            Assert.That(prefix.rectTransform.sizeDelta, Is.EqualTo(new Vector2(94.5f, 33.75f)));
            Assert.That(map.Require<GameText>("rankUnknown").text, Is.EqualTo("—"));
        }

        [Test] public void ProfileRankOccupiesItsOwnRowBetweenNicknameAndFriends()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var map = prefab.GetComponent<BindingMap>();
            var content = (RectTransform)map.Require<GameObject>("profileContent").transform;
            var nickname = (RectTransform)map.Require<GameText>("displayName").transform.parent;
            var friends = (RectTransform)map.Require<GameText>("friends").transform.parent;
            var prefix = map.Require<Image>("rankPrefix").rectTransform;
            var known = (RectTransform)map.Require<GameText>("rank").transform.parent;
            var unknown = (RectTransform)map.Require<GameText>("rankUnknown").transform.parent;

            // In the 02-15-36 footage at 02:36, Rank occupies rows 168–194
            // and the count sits above the change-name button at rows 209–234.
            Assert.That(content.rect.yMax-Edge(prefix,true), Is.EqualTo(112).Within(3));
            Assert.That(content.rect.yMax-Edge(friends,true), Is.EqualTo(151).Within(3));
            Assert.That(Edge(nickname, false) - Edge(prefix, true), Is.GreaterThan(8f));
            Assert.That(Edge(prefix, false), Is.GreaterThan(Edge(friends, true)));
            Assert.That(Edge(known, true), Is.EqualTo(Edge(prefix, true)).Within(.01f));
            Assert.That(Edge(unknown, true), Is.EqualTo(Edge(prefix, true)).Within(.01f));

            float Edge(RectTransform rect, bool top)
            {
                float y = top ? rect.rect.yMax : rect.rect.yMin;
                return content.InverseTransformPoint(rect.TransformPoint(new Vector3(0, y, 0))).y;
            }
        }

        [Test] public void OtherActionsUseTheCommonButtonBelowTheReadOnlyGreeting()
        {
            var map = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab").GetComponent<BindingMap>();
            var content = (RectTransform)map.Require<GameObject>("profileContent").transform;
            var actions = map.Require<GameObject>("otherActions");
            var button = map.Require<GameButton>("friendAction");
            Assert.That(actions.activeSelf, Is.False);
            Assert.That(button.transform.IsChildOf(actions.transform), Is.True);
            Assert.That(PrefabUtility.GetCorrespondingObjectFromOriginalSource(button), Is.Not.Null);
            var local = content.InverseTransformPoint(((RectTransform)button.transform).TransformPoint(((RectTransform)button.transform).rect.center));
            // The active green portion is x=1389–1651, y=872–950 at 1080p in 01-50-26, 12:35.
            Assert.That(local.x-content.rect.xMin, Is.EqualTo(1295).Within(5));
            Assert.That(content.rect.yMax-local.y, Is.EqualTo(857).Within(4));
            Assert.That(map.Require<GameText>("friendActionLabel").richText, Is.False);
            Assert.That(map.Require<GameText>("lastActive").richText, Is.False);
            Assert.That(map.Require<GameText>("otherGreeting").richText, Is.False);
        }

        [Test] public void UsesOriginalFixedProfileCardAndPlainTextContract()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            Assert.That(prefab,Is.Not.Null);UIViewRegistry.ValidatePrefab<ProfileView>(prefab);var map=prefab.GetComponent<BindingMap>();
            Assert.That(map.Require<RawImage>("portrait").rectTransform.rect.width,Is.EqualTo(map.Require<RawImage>("portrait").rectTransform.rect.height).Within(.1));
            Assert.That(prefab.GetComponentsInChildren<GameText>(true).All(t=>!t.richText),Is.True);
            Assert.That(prefab.GetComponentsInChildren<MonoBehaviour>(true).Any(c=>c&&c.GetType()==typeof(ProfileView)),Is.False);
            var frame=prefab.GetComponentsInChildren<Image>(true).Single(x=>x.name==global::AstralOath.Client.Core.NodeLabel.Format("Original profile frame"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(frame.sprite),Is.EqualTo("ProfileFrame"));Assert.That(frame.sprite.border,Is.EqualTo(new Vector4(54,54,54,54)));Assert.That(frame.type,Is.EqualTo(Image.Type.Sliced));
            Assert.That(frame.rectTransform.sizeDelta,Is.EqualTo(new Vector2(1470,946.5f)));
            Assert.That(map.Require<TMP_InputField>("greetingInput").richText,Is.False);
            foreach(string key in new[]{"nicknameSave","greetingSave"})Assert.That(PrefabUtility.GetCorrespondingObjectFromOriginalSource(map.Require<GameButton>(key)),Is.Not.Null,"复用Common按钮嵌套");
        }

        [Test] public void NicknameContentsUseCsbCoordinatesInsideTheVisibleSourceFrame()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var map=prefab.GetComponent<BindingMap>();
            var frame=prefab.GetComponentsInChildren<Image>(true).Single(i=>i.name==global::AstralOath.Client.Core.NodeLabel.Format("nickname source frame"));
            Assert.That(frame.sprite.border,Is.EqualTo(new Vector4(44,48,48,44)),"保留原框capInsets；白线在源PNG内约32px处");
            var title=frame.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Title")).GetComponent<RectTransform>();
            Assert.That(title.anchorMin,Is.EqualTo(new Vector2(0,1)),"按CSB的像素坐标摆放，不以包括源透明边的全框百分比代替");
            Assert.That(title.anchoredPosition.y,Is.EqualTo(-82.83f).Within(.1f));
            var cancel=(RectTransform)map.Require<GameButton>("nicknameCancel").transform;
            var save=(RectTransform)map.Require<GameButton>("nicknameSave").transform;
            Assert.That(cancel.anchoredPosition,Is.EqualTo(new Vector2(127.5f,-417f)));
            Assert.That(cancel.sizeDelta,Is.EqualTo(new Vector2(229.5f,97.5f)));
            Assert.That(save.anchoredPosition,Is.EqualTo(new Vector2(357f,-417f)));
            Assert.That(save.sizeDelta,Is.EqualTo(new Vector2(372f,97.5f)));
            // Source opaque white lower edge is ~544.5 within the 600-high sliced frame.
            Assert.That(-cancel.anchoredPosition.y+cancel.sizeDelta.y,Is.LessThan(544.5f));
            Assert.That(-save.anchoredPosition.y+save.sizeDelta.y,Is.LessThan(544.5f));
        }

        [Test] public void PortraitUsesRecordingCropAndRetainsSquareRenderSurface()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var portrait=prefab.GetComponent<BindingMap>().Require<RawImage>("portrait").rectTransform;
            var card=(RectTransform)portrait.parent;
            Assert.That(card.GetComponent<RectMask2D>(),Is.Not.Null);
            Assert.That(portrait.rect.width,Is.EqualTo(portrait.rect.height).Within(.01));
            Assert.That(portrait.rect.height/card.rect.height,Is.EqualTo(1.3f).Within(.001),"原13s人物下半身越过森林视口，由窗口裁切；不把整个人物缩入卡片");
            Assert.That(portrait.anchoredPosition.y,Is.EqualTo(-31f).Within(.01));
            Assert.That(portrait.anchoredPosition.x+portrait.rect.width*.5f,Is.EqualTo(card.rect.width*.5f).Within(.01));
        }

        [Test] public void GreetingEditorUsesZInputFrameEqualButtonsAndTopAlignedText()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var map=prefab.GetComponent<BindingMap>();
            var frame=prefab.GetComponentsInChildren<Image>(true).Single(i=>i.name==global::AstralOath.Client.Core.NodeLabel.Format("greeting source frame")).rectTransform;
            Assert.That(frame.sizeDelta,Is.EqualTo(new Vector2(834,609)),"_z_input.csb原frame556×406乘1.5");
            Assert.That(frame.anchoredPosition,Is.EqualTo(new Vector2(321,-265.5f)));
            foreach(string key in new[]{"greetingCancel","greetingSave"})
            {var rect=(RectTransform)map.Require<GameButton>(key).transform;Assert.That(rect.sizeDelta,Is.EqualTo(new Vector2(288,91.5f)));Assert.That(rect.anchoredPosition.y,Is.EqualTo(-472.5f));}
            Assert.That(map.Require<TMP_InputField>("greetingInput").textComponent.alignment,Is.EqualTo(TextAlignmentOptions.TopLeft));
        }

        [Test] public void RecordRegionRestoresOriginalWhiteBackplateShadowAndRotatedSourceRule()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var images=prefab.GetComponentsInChildren<Image>(true);
            var backing=images.SingleOrDefault(i=>i.name==global::AstralOath.Client.Core.NodeLabel.Format("Original record backing"));
            Assert.That(backing,Is.Not.Null,"user_profile.csb bg 使用原_white tint黑 opacity63，不能遗漏记录区共享底");
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(backing.sprite),Is.EqualTo("RecordWhite"));
            Assert.That(backing.color,Is.EqualTo(new Color(0,0,0,1-Mathf.GammaToLinearSpace(192f/255))),"原黑底63的sRGB透射应先转Linear，直接alpha63会把主页漏进记录区");
            Assert.That(backing.rectTransform.anchoredPosition,Is.EqualTo(new Vector2(653.8785f,-289.5f)));
            Assert.That(backing.rectTransform.sizeDelta,Is.EqualTo(new Vector2(805.5f,307.5f)));
            var lower=images.Single(i=>i.name==global::AstralOath.Client.Core.NodeLabel.Format("Original record lower rule"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(lower.sprite),Is.EqualTo("RecordWhite"));
            Assert.That(lower.color.a,Is.EqualTo(Mathf.GammaToLinearSpace(25f/255f)).Within(.00001f),"原白线25先映射线性覆盖率，不变成亮白边");
            Assert.That(lower.rectTransform.anchoredPosition,Is.EqualTo(new Vector2(653.25f,-596.25f)));
            var column=images.Single(i=>i.name==global::AstralOath.Client.Core.NodeLabel.Format("Original record column rule"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(column.sprite),Is.EqualTo("RecordColumnRule"));
            Assert.That(column.sprite.border,Is.EqualTo(new Vector4(32,1,31,1)),"本页CSB的专用cap，不能挪用装备管理页5/1/5/1");
            Assert.That(column.rectTransform.sizeDelta,Is.EqualTo(new Vector2(277.5f,6)));
            Assert.That(column.rectTransform.anchoredPosition,Is.EqualTo(new Vector2(1053,-303)));
            Assert.That(Mathf.DeltaAngle(column.rectTransform.localEulerAngles.z,-90),Is.EqualTo(0).Within(.01f));
            var shade=images.Single(i=>i.name==global::AstralOath.Client.Core.NodeLabel.Format("Original right-side source shade"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(shade.sprite),Is.EqualTo("RecordShade"));
            Assert.That(shade.color,Is.EqualTo(Color.white),"源tint8/14/23与opacity76已折入用途PNG，不能再由Image重复相乘");
        }

        [Test] public void SourceWhiteDividersBakeNodeOpacityBeforeLinearCoverageConversion()
        {
            // PNG alpha is not sRGB decoded by the GPU. Fold the authored node127 first:
            // opaque star255 ->54 linear alpha; source line128 ->13. Original file stays read only.
            var title=ReadPixels("Divider");
            Assert.That(title.Max(p=>p.a),Is.EqualTo(54),"白色星点 source255*node127 不能仍是255或只用普通UI alpha127");
            Assert.That(title.Any(p=>p.a==13),Is.True,"源线128*node127折合sRGB约64，线性alpha约13");
            var greeting=ReadPixels("GreetingDivider");Assert.That(greeting.Max(p=>p.a),Is.EqualTo(54));
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var frame=prefab.GetComponentsInChildren<Image>(true).Single(i=>i.name==global::AstralOath.Client.Core.NodeLabel.Format("greeting source frame"));
            var rule=frame.GetComponentsInChildren<Image>().Single(i=>i.name==global::AstralOath.Client.Core.NodeLabel.Format("Original title rule"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(rule.sprite),Is.EqualTo("GreetingDivider"));Assert.That(rule.sprite.border,Is.EqualTo(new Vector4(32,4,32,4)));
            Assert.That(rule.color.a,Is.EqualTo(1),"节点127已烘入用途纹理，不得二次乘透明度");
            var column=ReadPixels("RecordColumnRule");
            Assert.That(column.Where(p=>p.r==255&&p.g==255&&p.b==255).Max(p=>p.a),Is.EqualTo(18),"z_tile_bar源白点255*node76后的线性覆盖率；黑色阴影保留自己的有效alpha");
        }

        [Test] public void ProfileGradientBlocksUnderlyingHeroWithoutReplacingItsSourceColors()
        {
            // Independent source samples: img/renew_popup_bg_alpha.png, native x183.
            // In Cocos sRGB, alpha230 exposes only25/255 of backdrop contrast. Direct
            // alpha230 in Linear exposes71-83 display levels through this blue gradient.
            var pixels=ReadPixels("ProfileFrame");
            foreach(var sample in new[]{(60,new Color32(7,14,21,230)),(289,new Color32(12,31,54,230)),(518,new Color32(22,66,121,230))})
            {
                var pixel=pixels[(578-1-sample.Item1)*366+183];
                Assert.That(new[]{pixel.r,pixel.g,pixel.b},Is.EqualTo(new[]{sample.Item2.r,sample.Item2.g,sample.Item2.b}),"保留原深蓝渐变RGB，不用纯色板遮人物");
                float alpha=pixel.a/255f,red=Mathf.GammaToLinearSpace(pixel.r/255f);
                float backdropContrast=255*(Mathf.LinearToGammaSpace(alpha*red+1-alpha)-Mathf.LinearToGammaSpace(alpha*red));
                Assert.That(backdropContrast,Is.LessThan(45),"原暗底需要恢复sRGB透射；主页人物不能穿透成另一张大立绘，sourceY="+sample.Item1);
            }
        }

        [Test] public void OutsideDismissUsesOriginalVignetteWithLinearDarkCoverage()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var close=prefab.GetComponent<BindingMap>().Require<GameButton>("close");
            var dim=close.targetGraphic as Image;
            Assert.That(dim,Is.Not.Null);
            Assert.That(dim.sprite,Is.Not.Null,"user_profile.csb dim_img使用完整img/_dim.png，不可省掉原渐变而只用纯黑alpha.60");
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(dim.sprite),Is.EqualTo("ProfileDim"));
            Assert.That(dim.color,Is.EqualTo(Color.white),"源_dim和opacity255已经折入用途纹理");
            var pixels=ReadPixels("ProfileDim");
            var center=pixels[(90-1-45)*160+80];
            Assert.That(new[]{center.r,center.g,center.b},Is.EqualTo(new byte[]{25,25,25}),"保留原_dim灰色径向渐变");
            Assert.That(center.a,Is.EqualTo(202),"原中心alpha141在Linear直用会显著漏光；白参考覆盖率应为202");
        }

        private static Color32[] ReadPixels(string name)
        {
            string path="Assets/Game/Modules/PlayerProfile/Res/Textures/"+name+".png";
            Assert.That(File.Exists(path),Is.True,"缺少最小源纹理用途副本："+name);
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
            try{Assert.That(texture.LoadImage(File.ReadAllBytes(path)),Is.True);return texture.GetPixels32();}
            finally{Object.DestroyImmediate(texture);}
        }
    }
}
