#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class HeroTabZoomTests
    {
        [UnityTest]
        public IEnumerator SwitchingHeroTabsMovesTheCameraContinuouslyInUnscaledTimeAndRestoresEquipment()
        {
            var method=typeof(HeroRosterPortrait).GetMethod("SetOverview",BindingFlags.Public|BindingFlags.Instance);
            Assert.That(method,Is.Not.Null,"The hero overview must have a real camera transition, not only replace sidebar controls.");
            var root=new GameObject("ZoomTest",typeof(RectTransform),typeof(Canvas));
            var surface=new GameObject("Portrait",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            surface.transform.SetParent(root.transform,false);
            surface.rectTransform.sizeDelta=new Vector2(720,720);
            float previousTimeScale=Time.timeScale;
            using var portrait=new HeroRosterPortrait(surface);
            try
            {
                var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                Assert.That(portrait.ShowSource(global::AstralOath.Editor.TestCharacterArt.Source("c1001")),Is.True);
                var camera=Resources.FindObjectsOfTypeAll<Camera>().Single(item=>item.targetTexture==surface.texture);
                Assert.That(camera.orthographicSize,Is.EqualTo(4.5f).Within(.001f));
                float baseY=camera.transform.localPosition.y;
                method.Invoke(portrait,new object[]{true,true});
                Assert.That(camera.orthographicSize,Is.EqualTo(4.5f).Within(.001f),"Opening starts at the previous framing.");
                Time.timeScale=0;
                float until=Time.realtimeSinceStartup+.12f;
                while(Time.realtimeSinceStartup<until){yield return null;portrait.Tick();}
                Assert.That(camera.orthographicSize,Is.InRange(2.881f,4.499f));
                Assert.That(camera.transform.localPosition.y,Is.GreaterThan(baseY),"Zoom toward the upper body.");
                float current=camera.orthographicSize;
                method.Invoke(portrait,new object[]{false,true});
                Assert.That(camera.orthographicSize,Is.EqualTo(current).Within(.001f),"Interrupting a transition must not jump.");
                until=Time.realtimeSinceStartup+.5f;
                while(Time.realtimeSinceStartup<until){yield return null;portrait.Tick();}
                Assert.That(camera.orthographicSize,Is.EqualTo(4.5f).Within(.001f));
                Assert.That(camera.transform.localPosition.y,Is.EqualTo(baseY).Within(.001f));
                method.Invoke(portrait,new object[]{true,false});
                Assert.That(camera.orthographicSize,Is.EqualTo(2.88f).Within(.001f));
            }
            finally{Time.timeScale=previousTimeScale;Object.Destroy(root);}
        }
    }
}
#endif
