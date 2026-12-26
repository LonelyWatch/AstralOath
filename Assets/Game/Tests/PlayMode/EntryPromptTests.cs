#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Shared.Updates;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class EntryPromptTests
    {
        const string Evidence="D:/UnityProjects/AstralOath/.artifacts/entry-filter-review/TitlePromptFix";
        const float GlowPeakAlpha = 165f / 255;
        [Serializable] sealed class GlyphRow {public string character,fontAsset,fontGuid,sourceFont,sourceFontGuid;public int unicode;public uint glyphIndex;}
        [Serializable] sealed class FontProof {public string scope="Actual Editor EntryScreen prompt after ForceMeshUpdate; no claim of Native or CN font override match.";public string fontStyle,primary;public GlyphRow[] glyphs;}
        sealed class Fixture:IDisposable
        {
            public readonly GameObject Canvas;
            public readonly TMP_FontAsset Font;
            public readonly IDisposable Screen;
            public readonly CancellationTokenSource Cancel=new CancellationTokenSource();
            readonly Type type;
            public Task Pending;
            public Fixture()
            {
                Canvas=new GameObject("PromptCanvas",typeof(RectTransform),typeof(UnityEngine.Canvas),typeof(CanvasScaler));
                Canvas.GetComponent<UnityEngine.Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
                var scaler=Canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
                var template=new GameObject("PromptTemplate",typeof(RectTransform),typeof(GameText));template.transform.SetParent(Canvas.transform,false);
                Font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
                template.GetComponent<GameText>().font=Font;template.SetActive(false);
                type=typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryScreen");
                Screen=(IDisposable)Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{Canvas.transform,template.GetComponent<GameText>()},null);
                var background=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Entry/N26HalloweenBg.jpg");
                Pending=(Task)type.GetMethod("WaitForStartAsync").Invoke(Screen,new object[]{background,Cancel.Token});
            }
            public T Find<T>(string name)where T:Component=>Canvas.GetComponentsInChildren<T>(true).FirstOrDefault(x=>x.name==global::AstralOath.Client.Core.NodeLabel.Format(name));
            public GameText Hint=>Find<GameText>("Start prompt");
            public void Hide()=>type.GetMethod("Hide").Invoke(Screen,null);
            public void Dispose(){Screen.Dispose();Cancel.Dispose();Object.DestroyImmediate(Canvas);}
        }

        // 无参数、无返回值。确认本地工作与联网进度分别显示，换阶段不会遗留上一阶段的百分比和速率。
        [Test]
        public void LocalProgressAndNetworkProgressUseSeparateCounters()
        {
            using var fixture = new Fixture();
            var render = fixture.Screen.GetType().GetMethod("ShowContentProgress");
            Assert.That(render, Is.Not.Null);
            // stage（ContentProgressStage）为当前工作类型，done（long）为已完成字节数。无返回值，同一进度条展示各阶段。
            void Show(ContentProgressStage stage, long done)
            {
                render.Invoke(fixture.Screen, new object[] { stage, done, 4096L, 1024d });
            }
            Show(ContentProgressStage.Checking, 1024);
            var label = fixture.Find<GameText>("Download status");
            var amount = fixture.Find<GameText>("Download throughput");
            var percent = fixture.Find<GameText>("Download percentage");
            Assert.That(label.text, Does.Contain("检查本地资源"));
            Assert.That(percent.text, Is.EqualTo("25%"));
            Assert.That(amount.text, Does.Not.Contain("/s"));
            Show(ContentProgressStage.Reusing, 2048);
            Assert.That(label.text, Does.Contain("整理本地资源"));
            Assert.That(percent.text, Is.EqualTo("50%"));
            Assert.That(amount.text, Does.Not.Contain("/s"));
            Show(ContentProgressStage.Download, 3072);
            Assert.That(label.text, Does.Contain("下载资源"));
            Assert.That(amount.text, Does.Contain("/s"));
            Show(ContentProgressStage.Download, 4096);
            Assert.That(label.text, Does.Contain("校验资源"));
            Assert.That(percent.text, Is.Empty);
            Assert.That(amount.text, Is.Empty);
            Show(ContentProgressStage.Verifying, 0);
            Assert.That(label.text, Does.Contain("校验资源"));
            Assert.That(percent.text, Is.EqualTo("0%"));
            Assert.That(amount.text, Does.Not.Contain("/s"));
            Show(ContentProgressStage.Verifying, 2048);
            Assert.That(percent.text, Is.EqualTo("50%"));
            Show(ContentProgressStage.Verifying, 4096);
            Assert.That(label.text, Does.Contain("加载资源"));
            Assert.That(percent.text, Is.Empty);
        }

        [UnityTest]
        public IEnumerator RegularWhiteSourceGlyphsUseDarkBlueOutlineWithoutSyntheticGlow()
        {
            using var fixture=new Fixture();var hint=fixture.Hint;Canvas.ForceUpdateCanvases();hint.ForceMeshUpdate(true,true);
            var rows=hint.textInfo.characterInfo.Take(hint.textInfo.characterCount).Select(c=>new GlyphRow{
                character=c.character.ToString(),unicode=c.character,glyphIndex=c.textElement?.glyph?.index??0,
                fontAsset=c.fontAsset?c.fontAsset.name:null,fontGuid=c.fontAsset?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(c.fontAsset)):null,
                sourceFont=c.fontAsset&&c.fontAsset.sourceFontFile?c.fontAsset.sourceFontFile.name:null,
                sourceFontGuid=c.fontAsset&&c.fontAsset.sourceFontFile?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(c.fontAsset.sourceFontFile)):null}).ToArray();
            Directory.CreateDirectory(Evidence);
            var proof=new FontProof{fontStyle=hint.fontStyle.ToString(),primary=hint.font.name,glyphs=rows};
            File.WriteAllText(Path.Combine(Evidence,hint.fontStyle==FontStyles.Normal?"RuntimeAfter.json":"RuntimeBefore.json"),JsonUtility.ToJson(proof,true));
            Assert.That(rows.Length,Is.EqualTo(6));Assert.That(rows.All(x=>x.glyphIndex!=0),Is.True);
            Assert.That(hint.fontStyle,Is.EqualTo(FontStyles.Normal),"The original TTF is Regular; do not synthesize Bold to imitate the outline.");
            Assert.That(rows.All(x=>x.sourceFontGuid=="34a0c5df9db215242bd6fafaa2956cea"),Is.True,"Record and investigate actual per-character fallback before claiming the original face.");
            Assert.That(hint.color.r,Is.EqualTo(1).Within(.001));Assert.That(hint.color.g,Is.EqualTo(1).Within(.001));Assert.That(hint.color.b,Is.EqualTo(1).Within(.001));
            Assert.That(hint.enableAutoSizing,Is.False);Assert.That(hint.fontSize,Is.EqualTo(28.5f).Within(.001));
            var ink=hint.fontSharedMaterial;Assert.That(ink.IsKeywordEnabled("UNDERLAY_ON")||ink.IsKeywordEnabled("UNDERLAY_INNER"),Is.False);
            Color outline=new Color32(13,90,117,255);if(QualitySettings.activeColorSpace==ColorSpace.Linear)outline=outline.linear;
            var actual=ink.GetColor("_OutlineColor");Assert.That(actual.r,Is.EqualTo(outline.r).Within(.00001));Assert.That(actual.g,Is.EqualTo(outline.g).Within(.00001));Assert.That(actual.b,Is.EqualTo(outline.b).Within(.00001));
            Assert.That(ink.IsKeywordEnabled("OUTLINE_ON"),Is.True);
            Assert.That(Resources.Load<Material>("Entry/StartPromptInk"),Is.Not.Null,"The AOT Resources preset keeps the required outline shader variant.");
            Assert.That(ink.GetFloat("_OutlineWidth"),Is.GreaterThan(0));Assert.That(ink.GetFloat("_FaceDilate"),Is.EqualTo(ink.GetFloat("_OutlineWidth")).Within(.001));
            Assert.That(fixture.Pending.IsCompleted,Is.False);yield return null;
        }

        [UnityTest]
        public IEnumerator BlueEllipseIsAnIndependentOriginalSpriteBelowThePrompt()
        {
            using var fixture=new Fixture();var glow=fixture.Find<Image>("StartGlow");Assert.That(glow,Is.Not.Null,"Text Underlay cannot replace the original broad blue ellipse.");
            Assert.That(glow.sprite,Is.Not.Null);Assert.That(AssetDatabase.GetAssetPath(glow.sprite),Is.EqualTo("Assets/Game/Bootstrap/Resources/Entry/StartGlow.png"));
            Assert.That(glow.sprite.rect.size,Is.EqualTo(new Vector2(480,180)));Assert.That(glow.raycastTarget,Is.False);
            Assert.That(glow.material.shader.name,Is.EqualTo("AstralOath/UI/SourceOverlay"));Assert.That(glow.material.GetFloat("_GammaPremulFilter"),Is.EqualTo(1));
            var hint=fixture.Hint;Assert.That(glow.transform.parent,Is.SameAs(hint.transform.parent));Assert.That(glow.transform.GetSiblingIndex(),Is.LessThan(hint.transform.GetSiblingIndex()));
            Assert.That(glow.rectTransform.anchorMin,Is.EqualTo(new Vector2(.5f,0)));Assert.That(glow.rectTransform.anchorMax,Is.EqualTo(glow.rectTransform.anchorMin));
            Assert.That(glow.rectTransform.anchoredPosition,Is.EqualTo(new Vector2(0,187.5f)));
            Assert.That(glow.rectTransform.sizeDelta,Is.EqualTo(new Vector2(720,270)));Assert.That(glow.color.a,Is.EqualTo(GlowPeakAlpha).Within(.001));
            yield return null;
        }

        [UnityTest]
        public IEnumerator FittedPulseReachesInvisibleHoldAtTimeScaleZeroAndMovesTextWithGlow()
        {
            using var fixture=new Fixture();float previous=Time.timeScale;
            try
            {
                Time.timeScale=0;yield return new WaitForSecondsRealtime(.75f);
                Assert.That(fixture.Hint.alpha,Is.LessThan(.03f),"The original sequence has an invisible hold; a .56 minimum cosine is not that sequence.");
                var glow=fixture.Find<Image>("StartGlow");Assert.That(glow,Is.Not.Null);Assert.That(glow.color.a,Is.EqualTo(fixture.Hint.alpha*GlowPeakAlpha).Within(.005));
                Assert.That(fixture.Pending.IsCompleted,Is.False,"A pulse does not admit Home or complete the gesture.");
            }
            finally{Time.timeScale=previous;}
        }

        [UnityTest]
        public IEnumerator CancellationAndTheActualTapStillOwnAdmissionAndHiddenPulseIsGone()
        {
            using var fixture=new Fixture();Assert.That(fixture.Pending.IsCompleted,Is.False);fixture.Cancel.Cancel();yield return null;
            Assert.That(fixture.Pending.IsCanceled,Is.True);fixture.Hide();yield return null;
            Assert.That(fixture.Canvas.GetComponentsInChildren<GameButton>(),Is.Empty);
            using var tapped=new Fixture();Assert.That(tapped.Pending.IsCompleted,Is.False);tapped.Find<GameButton>("Tap to start").onClick.Invoke();yield return null;
            Assert.That(tapped.Pending.IsCompletedSuccessfully,Is.True);tapped.Hide();yield return null;
            Assert.That(tapped.Canvas.GetComponentsInChildren<GameText>(),Is.Empty);
        }
    }
}
#endif
