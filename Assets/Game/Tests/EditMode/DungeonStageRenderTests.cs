using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Skeletons;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonStageRenderTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [TestCase(2348,1320,2)]
        [TestCase(2560,1080,2)]
        [TestCase(1280,960,2)]
        [TestCase(2348,1320,1)]
        [TestCase(2560,1080,10)]
        public void WholeBackdropsAdvanceDuringBothRunsAndStayStillInCombat(int width,int height,int waves)
        {
            var wave=AssetDatabase.LoadAssetAtPath<DungeonWaveArt>("Assets/Game/Modules/BattleScene/Configs/DungeonWaveArt.asset");
            var stages=wave.stages.Where(s=>s.coverViewport).ToArray();
            Assert.That(stages,Has.Length.EqualTo(6));
            foreach(var art in stages)CheckTravel(art,width,height,waves);
        }

        static void CheckTravel(DungeonStageArt art,int width,int height,int waves)
        {
            var cameraRoot=new GameObject("StageRunCamera",typeof(Camera));
            var camera=cameraRoot.GetComponent<Camera>();
            camera.orthographic=true;camera.orthographicSize=3.6f;
            var viewport=cameraRoot.AddComponent<BattlePreviewViewport>();
            typeof(BattlePreviewViewport).GetMethod("OnEnable",Members).Invoke(viewport,null);
            typeof(BattlePreviewViewport).GetMethod("ApplyScreen",Members).Invoke(viewport,
                new object[]{new Vector2Int(width,height),new Rect(0,0,width,height)});
            float halfHeight=(float)typeof(BattlePreviewViewport).GetProperty("BaselineSize",Members).GetValue(viewport);
            float halfWidth=halfHeight*camera.aspect;
            var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonStage",true);
            System.IDisposable stage=null;GameObject root=null;
            try
            {
                stage=(System.IDisposable)System.Activator.CreateInstance(type,Members,null,new object[]{art,camera,null,waves},null);
                root=(GameObject)type.GetProperty("Background",Members).GetValue(stage);
                var image=root.GetComponentsInChildren<SpriteRenderer>().Single();
                Assert.That(image.sprite,Is.SameAs(art.stagePrefab.GetComponentInChildren<SpriteRenderer>().sprite));
                Assert.That(image.transform.lossyScale.x,Is.EqualTo(image.transform.lossyScale.y).Within(.0001f));
                var entry=type.GetMethod("SetEntryRunProgress",Members);
                var advance=type.GetMethod("SetWavePosition",Members);
                var tick=type.GetMethod("Tick",Members);
                float start=0,previous=0;
                var motion=new MaterialPropertyBlock();
                float prevGround=0;
                for(int step=0;step<=waves*8;step++)
                {
                    float progress=step/8f;
                    if(step<=8)entry.Invoke(stage,new object[]{progress});
                    else advance.Invoke(stage,new object[]{progress-1});
                    var bounds=image.bounds;
                    Assert.That(bounds.min.x,Is.LessThanOrEqualTo(-halfWidth+.0001f),art.id);
                    Assert.That(bounds.max.x,Is.GreaterThanOrEqualTo(halfWidth-.0001f),art.id);
                    Assert.That(bounds.min.y,Is.LessThanOrEqualTo(-halfHeight+.0001f),art.id);
                    Assert.That(bounds.max.y,Is.GreaterThanOrEqualTo(halfHeight-.0001f),art.id);
                    if(step==0)start=bounds.center.x;
                    else Assert.That(bounds.center.x,Is.LessThan(previous),art.id+" stopped or reversed at run "+progress);
                    previous=bounds.center.x;
                    tick.Invoke(stage,new object[]{.5f});
                    Assert.That(image.bounds.center.x,Is.EqualTo(previous).Within(.0001f),art.id+" drifted while stationary");
                    image.GetPropertyBlock(motion);
                    float ground=bounds.center.x-motion.GetVector("_RunUv").x*bounds.size.x;
                    if(step>0)
                    {
                        // The reference ground moves 58-59 pixels per 1/15s at 1320px high.
                        float seconds=(step<=8?2f:3.2f)/8;
                        float pixels=(prevGround-ground)*1320/(2*halfHeight*seconds);
                        Assert.That(pixels,Is.InRange(855f,905f),art.id+" ground slipped against the runners");
                    }
                    prevGround=ground;
                }
                // Two registered Damed combat frames differ by 231 px at 2348 wide.
                Assert.That((start-previous)/(2*halfWidth),Is.EqualTo(Mathf.Min(2,waves)*231f/2348f).Within(.001f),art.id);
                advance.Invoke(stage,new object[]{0f});
                Assert.That(image.bounds.center.x,Is.EqualTo(start+(previous-start)/waves).Within(.0001f),art.id+" wave-one seek");
            }
            finally
            {
                if(root)Object.DestroyImmediate(root);
                stage?.Dispose();Object.DestroyImmediate(cameraRoot);
            }
        }

        [Test]
        public void OriginalStaticForegroundMistStaysInTheLowFloorBand()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonStageCatalog>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageArt.asset");
            Assert.That(catalog,Is.Not.Null);var art=catalog.stages.Single(stage=>stage.id=="damed");
            var mist=art.stagePrefab.transform.Find("Layer20").GetComponentsInChildren<SpriteRenderer>()[0].bounds;
            Assert.That(mist.max.y,Is.LessThanOrEqualTo(-1.8f),"Original damed6 is a frontmost mist sprite, not the already-calibrated Layer23 Spine fog. Its current high source pivot masks actor torsos.");
            Assert.That(mist.min.y,Is.LessThan(-3.6f));
        }

        [Test]
        public void OriginalBattleRockRegistrationKeepsItsMeasuredSourceScaleAndHorizon()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonStageCatalog>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageArt.asset");
            Assert.That(catalog,Is.Not.Null);
            var art=catalog.stages.Single(stage=>stage.id=="damed");
            var floor=art.stagePrefab.transform.Find("Layer18").GetComponentsInChildren<SpriteRenderer>()[0].bounds;
            // Two original battle frames (12:00 and 12:40), registered against different
            // real damed0 patches, measure 3.55..3.58 screen px/source px at 1320px high.
            // This checks the corresponding project projection, not the different 14:00
            // result camera or an invented full-image similarity score.
            Assert.That(floor.size.y,Is.InRange(7.5f,7.8f),"The actual rock remains about half its original battle size.");
            Assert.That(floor.max.y,Is.InRange(3.3f,3.95f),"The original main-rock skyline belongs at the top edge, not halfway down the frame.");
        }

        [Test]
        public void OriginalForegroundFogDoesNotCoverTheUpperActorBodies()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonStageCatalog>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageArt.asset");
            Assert.That(catalog,Is.Not.Null);var art=catalog.stages.Single(stage=>stage.id=="damed");
            var layer=art.layers.Single(item=>item.path=="Layer23");var input=art.assets.Single(item=>item.source==layer.skeletonSource);
            var instance=Object.Instantiate(art.stagePrefab);ISkeletonPlayer player=null;
            try
            {
                var pages=input.pageNames.Select((name,i)=>(name,i)).ToDictionary(item=>item.name,item=>input.pages[item.i]);
                player=new SkeletonPlayerFactory().Create(new SkeletonPlayerSource(input.document.text,input.atlas.text,pages,input.premultipliedAlpha,art.sourcePixel),instance.transform.Find(layer.path));
                player.Play("idle",true);player.Tick(.9f);
                var mesh=player.Root.GetComponent<MeshFilter>().sharedMesh;Assert.That(mesh.vertexCount,Is.GreaterThan(0));
                var bounds=player.Root.GetComponent<MeshRenderer>().bounds;
                // Original 12:00/12:40 foreground mist is confined to the low floor/feet
                // band. Its deliberately negative source bones must not be normalized
                // mechanically into a new rectangle across the middle of the actors.
                Assert.That(bounds.max.y,Is.LessThanOrEqualTo(-1.8f),"The source fog was reanchored over the upper actor bodies.");
                Assert.That(bounds.min.y,Is.LessThan(-3.6f));
            }
            finally{player?.Dispose();Object.DestroyImmediate(instance);}
        }

        [TestCase(5, "bg/thunder2.scsp")]
        [TestCase(19, "bg/front_bush1.scsp")]
        public void ReferencedDynamicLayerHasActualNativeGeometryInsideTheStageView(int layerNumber, string source)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<DungeonStageCatalog>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageArt.asset");
            Assert.That(catalog, Is.Not.Null);
            var art = catalog.stages.Single(stage => stage.id == "damed");
            var layer = art.layers.Single(item => item.path == "Layer" + layerNumber.ToString("00"));
            Assert.That(layer.skeletonSource, Is.EqualTo(source));
            var input = art.assets.Single(item => item.source == source);
            var instance = Object.Instantiate(art.stagePrefab);
            ISkeletonPlayer player = null;
            try
            {
                var pages = input.pageNames.Select((name, i) => (name, i)).ToDictionary(item => item.name, item => input.pages[item.i]);
                var native = new SkeletonPlayerSource(input.document.text, input.atlas.text, pages, input.premultipliedAlpha, art.sourcePixel);
                player = new SkeletonPlayerFactory().Create(native, instance.transform.Find(layer.path));
                player.Play(layer.animation, true); player.Tick(.9f);
                var mesh = player.Root.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.vertexCount, Is.GreaterThan(0), "The source rig must produce real native geometry.");
                var bounds = player.Root.GetComponent<MeshRenderer>().bounds;
                float halfWidth = art.designSize.x * art.sourcePixel * .5f;
                float halfHeight = art.designSize.y * art.sourcePixel * .5f;
                Assert.That(bounds.min.y, Is.LessThan(halfHeight), "The original dynamic layer is entirely above the camera.");
                Assert.That(bounds.max.y, Is.GreaterThan(-halfHeight), "The original dynamic foreground is entirely below the camera.");
                Assert.That(bounds.min.x, Is.LessThan(halfWidth));
                Assert.That(bounds.max.x, Is.GreaterThan(-halfWidth));
            }
            finally { player?.Dispose(); Object.DestroyImmediate(instance); }
        }

        [Test]
        public void OriginalSkyCoversTheReferenceViewportInsteadOfExposingTheOldCameraClearColor()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<DungeonStageCatalog>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageArt.asset");
            Assert.That(catalog, Is.Not.Null);
            var art = catalog.stages.Single(stage => stage.id == "damed");
            var sky = art.stagePrefab.transform.Find("Layer01");
            Assert.That(sky, Is.Not.Null);
            var renderers = sky.GetComponentsInChildren<SpriteRenderer>();
            Assert.That(renderers.Length, Is.GreaterThan(0));
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            float halfHeight = art.designSize.y * art.sourcePixel * art.referenceFrame.height * .5f;
            Assert.That(bounds.max.y, Is.GreaterThanOrEqualTo(halfHeight),
                "The source sky stops inside the frame; the large cyan region comes from the old camera clear color.");
            Assert.That(bounds.min.y, Is.LessThanOrEqualTo(-halfHeight));
        }

        [Test]
        public void MainOriginalGroundCoversTheExistingActorFeetBand()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<DungeonStageCatalog>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageArt.asset");
            Assert.That(catalog, Is.Not.Null, "Build the actual layered stage before checking its floor.");
            var art = catalog.stages.Single(stage => stage.id == "damed");
            var ground = art.stagePrefab.transform.Find("Layer18");
            Assert.That(ground, Is.Not.Null);
            var renders = ground.GetComponentsInChildren<SpriteRenderer>();
            Assert.That(renders.Length, Is.GreaterThan(0));
            var bounds = renders[0].bounds;
            foreach (var renderer in renders.Skip(1)) bounds.Encapsulate(renderer.bounds);
            // Existing battle formation uses source foot Y 167..297 in its 720-pixel
            // design. Compare in this prefab's source-pixel units before viewport scaling.
            float rearFoot = (167f - art.designSize.y * .5f) * art.sourcePixel;
            float upperFoot = (297f - art.designSize.y * .5f) * art.sourcePixel;
            Assert.That(bounds.min.y, Is.LessThanOrEqualTo(rearFoot), "The original land is above the actors, leaving their feet on an empty sky band.");
            Assert.That(bounds.max.y, Is.GreaterThanOrEqualTo(upperFoot));
        }

        [Test]
        public void ForegroundRemainsBeforeTheNormalBattleHudAndAfterActors()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<DungeonStageCatalog>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageArt.asset");
            Assert.That(catalog, Is.Not.Null);
            var layers = catalog.stages.Single(stage => stage.id == "damed").layers;
            var foreground = layers.Where(layer => int.Parse(layer.path.Substring(5)) >= 19).ToArray();
            Assert.That(foreground.Length, Is.EqualTo(7));
            Assert.That(foreground.All(layer => layer.sortingOrder > 55 && layer.sortingOrder < 100), Is.True,
                "Original foreground must not draw above the normal battle Canvas (order 100).");
            Assert.That(foreground.Select(layer => layer.sortingOrder), Is.Ordered);
        }

        [Test]
        public void GoldBackdropWrapMatchesUninterruptedSourceAtTheJoin()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("A real GPU is required.");
            var art = AssetDatabase.LoadAssetAtPath<DungeonWaveArt>("Assets/Game/Modules/BattleScene/Configs/DungeonWaveArt.asset")
                .stages.Single(stage => stage.id == "gold");
            var source = art.stagePrefab.GetComponentInChildren<SpriteRenderer>();
            Assert.That(source.sprite.texture.width, Is.EqualTo(960));
            Assert.That(source.sharedMaterial.HasProperty("_RunUv"), Is.True);
            // The 2348 x 1320 two-wave camera sees a 2810px-wide sprite. At zero scroll,
            // the 10% join falls between columns 280 and 281, inside one GPU derivative pair.
            const int width = 2348 + 2 * 231, height = 1580, join = width / 10, readWidth = join + 3;
            var root = new GameObject("GoldWrapProbe");
            var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var image = new Texture2D(readWidth, height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            var commands = new CommandBuffer();
            try
            {
                var renderer = root.AddComponent<SpriteRenderer>();
                renderer.sprite = source.sprite;
                renderer.sharedMaterial = source.sharedMaterial;
                var bounds = source.sprite.bounds;
                root.transform.localScale = new Vector3(2f / bounds.size.x, 2f / bounds.size.y, 1f);
                root.transform.position = -Vector3.Scale(bounds.center, root.transform.localScale);
                Color32[] Draw(bool wrap)
                {
                    var props = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(props);
                    props.SetVector("_RunUv", new Vector4(0, wrap ? 1 : 0, 0, 0));
                    renderer.SetPropertyBlock(props);
                    commands.Clear();
                    commands.SetRenderTarget(target);
                    commands.ClearRenderTarget(false, true, Color.clear);
                    commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.identity);
                    commands.DrawRenderer(renderer, renderer.sharedMaterial);
                    Graphics.ExecuteCommandBuffer(commands);
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, readWidth, height), 0, 0);
                    image.Apply();
                    return image.GetPixels32();
                }

                var original = Draw(false);
                var wrapped = Draw(true);
                int maxError = 0, worst = 0, changed = 0;
                for (int y = 1; y < height - 1; y++)
                {
                    int row = y * readWidth;
                    if (Mathf.Abs(original[row + 8].r - wrapped[row + 8].r) > 10) changed++;
                    // The smoothstep left of the join is within 0.0001 of the original,
                    // and the right side uses the original coordinates directly.
                    for (int x = join - 2; x <= join + 1; x++)
                    {
                        int i = row + x;
                        var a = original[i]; var b = wrapped[i];
                        int error = Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
                        if (error > maxError) { maxError = error; worst = i; }
                    }
                }
                Assert.That(changed, Is.GreaterThan(100), "The real desert must blend at the start of the overlap.");
                Assert.That(maxError, Is.LessThanOrEqualTo(2), $"Wrap at ({worst % readWidth},{worst / readWidth}): " +
                    $"original {original[worst]}, moving {wrapped[worst]}, anisotropy {QualitySettings.anisotropicFiltering}");
            }
            finally
            {
                RenderTexture.active = previous; commands.Release(); RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(root); Object.DestroyImmediate(image);
            }
        }

        [Test]
        public void StaticStageSpriteKeepsNeutralOriginalAtlasColor()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("A real GPU is required.");
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageMat.mat");
            Assert.That(material, Is.Not.Null, "Build the actual Damed author before this rendering regression.");
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * .5f, 1f, 0, SpriteMeshType.FullRect);
            var root = new GameObject("DamedColorProbe");
            var target = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var image = new Texture2D(16, 16, TextureFormat.RGBA32, false, true);
            var previous = RenderTexture.active;
            var commands = new CommandBuffer();
            try
            {
                texture.SetPixels(new[] { new Color(.25f, .25f, .25f, 1f), new Color(.25f, .25f, .25f, 1f),
                    new Color(.25f, .25f, .25f, 1f), new Color(.25f, .25f, .25f, 1f) });
                texture.Apply();
                var renderer = root.AddComponent<SpriteRenderer>(); renderer.sprite = sprite; renderer.sharedMaterial = material;
                commands.SetRenderTarget(target); commands.ClearRenderTarget(false, true, Color.black);
                commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.identity);
                commands.DrawRenderer(renderer, material); Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, 16, 16), 0, 0); image.Apply();
                var actual = image.GetPixel(8, 8);
                Assert.That(actual.r, Is.EqualTo(.25f).Within(.018f), "A grey original rock texel must remain grey on the actual SpriteRenderer.");
                Assert.That(actual.g, Is.EqualTo(.25f).Within(.018f), "The world sprite must not read Spine's second tint channel.");
                Assert.That(actual.b, Is.EqualTo(.25f).Within(.018f));
            }
            finally
            {
                RenderTexture.active = previous; commands.Release(); RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(root); Object.DestroyImmediate(sprite); Object.DestroyImmediate(texture); Object.DestroyImmediate(image);
            }
        }
    }
}
