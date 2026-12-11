using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
using File=global::AstralOath.Editor.NameFiles;
using Directory=global::AstralOath.Editor.NameDirs;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    // Only the new Damed stage container, atlas-region subassets, material and world prefab.
    // The coordinator adopts these stages into the existing WaveArt; this author never edits a scene.
    public static class DungeonStageAuthor
    {
        public const string Root="Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/";
        public const string CatalogPath=Root+"DamedStageArt.asset";
        [MenuItem("Tools/AstralOath/Build Dungeon Stage")]
        public static void BuildMenu()=>Build();
        public static DungeonStageArt[] Build()
        {
            var source=JObject.Parse(File.ReadAllText(Native(Root+"Source.json")));
            var settings=(JObject)source["presentation"];
            if((string)source["id"]!="damed" || source["sourceLayers"].Count()!=25)
                throw new InvalidDataException("The reviewed twenty-five original Damed layers are required.");
            var catalog=Asset<DungeonStageCatalog>(CatalogPath);
            var page=Load<Texture2D>(Root+"DamedPage.png");
            float pixel=Number(settings,"sourcePixel",.01f);
            if(!(settings["cameraOrigin"] is JObject))throw new InvalidDataException("The stage needs its explicit project camera-origin calibration.");
            var cameraOrigin=new Vector2(Number(settings["cameraOrigin"],"x"),Number(settings["cameraOrigin"],"y"));
            float projection=Number(settings,"projectionScale");
            if(projection<=0||projection>4)throw new InvalidDataException("Invalid calibrated stage projection.");
            if(settings["combatBrightness"]==null)throw new InvalidDataException("The stage needs its explicit combat brightness calibration.");
            float combatBrightness=Number(settings,"combatBrightness");
            if(combatBrightness<0||combatBrightness>1)throw new InvalidDataException("Combat brightness must be in zero to one.");
            var profiles=new Dictionary<string,JToken>(StringComparer.Ordinal);
            foreach(var profile in settings["sourceProjections"])
                foreach(string id in profile["sources"].Values<string>())
                    if(!profiles.TryAdd(id,profile))throw new InvalidDataException("Duplicate source projection: "+id);
            if((string)settings["anchorMode"]!="SetupBounds")throw new InvalidDataException("The reviewed fixed setup-bounds anchor policy is required.");
            var viewportFill=settings["viewportFillLayers"].Values<int>().ToArray();
            if(!viewportFill.SequenceEqual(new[]{1}))throw new InvalidDataException("Only the original far gradient may fill the viewport.");
            var art=new DungeonStageArt {id="damed",stageIds=source["stageIds"].Values<string>().ToArray(),sourcePixel=pixel,combatBrightness=combatBrightness,
                referenceFrame=new Rect(Number(settings["referenceFrame"],"x"),Number(settings["referenceFrame"],"y"),Number(settings["referenceFrame"],"width",1),Number(settings["referenceFrame"],"height",1)),
                designSize=new Vector2(Number(settings["designSize"],"x",1280),Number(settings["designSize"],"y",720)),runDistance=Number(settings,"runDistance",160),
                cameraOffset=new Vector2(Number(settings["cameraOffset"],"x"),Number(settings["cameraOffset"],"y")),sourceLayers=Load<TextAsset>(Root+(string)source["layersFile"])};
            art.assets=source["assets"].Where(x=>(string)x["kind"]=="spine" || (string)x["kind"]=="cfx").Select(row=>
            {
                var result=new BattleSkillPresentationAsset {source=(string)row["source"],document=Load<TextAsset>(Root+(string)row["file"])};
                if((string)row["kind"]=="spine")
                {
                    result.atlas=Load<TextAsset>(Root+(string)row["atlasFile"]);result.pageNames=row["pageNames"].Values<string>().ToArray();
                    result.pages=row["pageFiles"].Values<string>().Select(path=>Load<Texture2D>(Root+path)).ToArray();
                    result.premultipliedAlpha=(bool)row["premultipliedAlpha"];result.scale=pixel;
                }
                return result;
            }).ToArray();
            if(art.assets.Count(x=>x.source.EndsWith(".scsp",StringComparison.Ordinal))!=17 || art.assets.Count(x=>x.source.EndsWith(".cfx",StringComparison.Ordinal))!=3)
                throw new InvalidDataException("The original background rigs and spark effect closure changed.");
            // SpriteRenderer has no Spine second-color stream. Keep its material on the
            // single-tint Sprite contract while all dynamic rigs use the normal Spine player.
            var spriteShader=Load<Shader>(Root+"DamedSprite.shader");
            var material=Asset<Material>(Root+"DamedStageMat.mat",()=>new Material(spriteShader));
            material.shader=spriteShader;material.SetFloat("_PmaSrgb",QualitySettings.activeColorSpace==ColorSpace.Linear?1:0);
            material.mainTexture=page;material.SetFloat("_SrgbVertexTint",0); // SpriteRenderer already converts its authored tint once.
            material.renderQueue=3000;EditorUtility.SetDirty(material);
            var originalLayers=JObject.Parse(art.sourceLayers.text);var ambient=Color.white;
            if(!ColorUtility.TryParseHtmlString("#"+(string)originalLayers["ambient"],out ambient))throw new InvalidDataException("Invalid original stage ambient tint.");
            var root=new GameObject("DamedStage");var layers=new List<DungeonStageLayer>();
            var setupBounds=new Dictionary<string,Bounds>(StringComparer.Ordinal);
            try
            {
                foreach(var row in source["sourceLayers"])
                {
                    int order=(int)Number(row,"layer");string path="Layer"+order.ToString("00",CultureInfo.InvariantCulture);
                    var node=new GameObject(path).transform;node.SetParent(root.transform,false);
                    string spr=(string)row["spr"];
                    string sourceId=spr.EndsWith(".cfx",StringComparison.Ordinal)?"effect/"+spr:"bg/"+spr;
                    JToken profile=null;if(sourceId!=null)profiles.TryGetValue(sourceId,out profile);
                    float layerProjection=profile!=null?Number(profile,"projectionScale",projection):projection;
                    float cameraY=profile!=null?Number(profile,"cameraOriginY",cameraOrigin.y):cameraOrigin.y;
                    string anchorMode=profile!=null?(string)profile["anchorMode"]:(string)settings["anchorMode"];
                    // Per-axis parallax belongs to the original layers. cameraOrigin is
                    // an explicit project mapping into the centered battle world, not
                    // a claim that the original engine's camera formula was recovered.
                    node.localPosition=new Vector3((Number(row,"x")-cameraOrigin.x*Number(row,"per_x",1))*pixel*layerProjection,
                        (Number(row,"y")-cameraY*Number(row,"per_y",1))*pixel*layerProjection,0);
                    float scale=Number(row,"scale",1)*layerProjection;node.localScale=new Vector3(scale,scale,1);
                    // Actors are order 55 and the normal battle HUD is order 100.
                    // Preserve the source foreground order between those two owners.
                    int sorting=((string)row["type"]=="fg"?60:-100)+order;
                    var layer=new DungeonStageLayer {path=path,animation="idle",loop=true,timeScale=Number(row,"time_scale",1),parallax=Number(row,"per_x",1)*layerProjection,sortingOrder=sorting,
                        speed=-Number(row,"scroll")*pixel*Number(settings,"scrollScale",1)*layerProjection,repeatWidth=Number(row,"width")*layerProjection};
                    if(spr.EndsWith(".png",StringComparison.Ordinal))
                    {
                        string regionName=Path.GetFileNameWithoutExtension(spr);var region=source["atlasRegions"][regionName]??throw new InvalidDataException("Missing original stage region: "+regionName);
                        bool rotated=(bool)region["rotate"];float w=(float)region["width"],h=(float)region["height"];
                        var rect=new Rect((float)region["x"],page.height-(float)region["y"]-(rotated?w:h),rotated?h:w,rotated?w:h);
                        string spriteName=char.ToUpperInvariant(regionName[0])+regionName.Substring(1);
                        var sprite=global::UnityEditor.AssetDatabase.LoadAllAssetsAtPath(CatalogPath).OfType<Sprite>().FirstOrDefault(s=>s.name==spriteName);
                        if(sprite==null)
                        {
                            sprite=Sprite.Create(page,rect,new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);sprite.name=spriteName;
                            global::UnityEditor.AssetDatabase.AddObjectToAsset(sprite,catalog);
                        }
                        else if(sprite.texture!=page || sprite.rect!=rect)
                            throw new InvalidDataException("Existing source Sprite geometry changed; review its subasset identity before reauthoring: "+spriteName);
                        float interval=layer.repeatWidth>0?layer.repeatWidth:w*scale;
                        if(interval<=0)throw new InvalidDataException("A source background strip needs a finite repeat interval.");
                        layer.repeatWidth=interval;
                        int copies=Mathf.CeilToInt((art.designSize.x*.5f+art.runDistance*Mathf.Abs(layer.parallax)+Mathf.Abs(art.cameraOffset.x))/interval)+1;
                        if(copies>32)throw new InvalidDataException("The configured stage view exceeds the bounded repeat budget.");
                        for(int index=-copies;index<=copies;index++)
                        {
                            var child=new GameObject("Art"+(index+copies).ToString("00",CultureInfo.InvariantCulture)).transform;child.SetParent(node,false);
                            child.localPosition=new Vector3(index*interval*pixel/scale,(.5f-Number(row,"anchor_y",.5f))*h*pixel,0);
                            var spriteScale=Vector3.one*(pixel/.01f);
                            if(viewportFill.Contains(order))
                            {
                                // This original region is a small, opaque gradient. Its explicit
                                // project policy fills the view instead of exposing the old stage's
                                // clear color; no atlas pixels or other art dimensions are changed.
                                float center=(art.referenceFrame.center.y-.5f)*art.designSize.y*pixel;
                                float height=art.designSize.y*pixel*art.referenceFrame.height+2*Mathf.Abs(art.cameraOffset.y);
                                float stretch=height/(h*pixel*scale);
                                child.localPosition=new Vector3(child.localPosition.x,(center-node.localPosition.y)/scale,0);
                                if(rotated)spriteScale.x*=stretch;else spriteScale.y*=stretch;
                            }
                            child.localScale=spriteScale;child.localRotation=Quaternion.Euler(0,0,rotated?-90:0);
                            var renderer=child.gameObject.AddComponent<SpriteRenderer>();renderer.sprite=sprite;renderer.sharedMaterial=material;renderer.sortingOrder=sorting;
                            renderer.color=new Color(Number(row,"r",255)/255f*ambient.r,Number(row,"g",255)/255f*ambient.g,Number(row,"b",255)/255f*ambient.b,Number(row,"opacity",255)/255f);
                            renderer.flipX=(string)row["flip_h"]=="y";renderer.flipY=(string)row["flip_v"]=="y";
                        }
                    }
                    else if(spr.EndsWith(".scsp",StringComparison.Ordinal))
                    {
                        layer.skeletonSource="bg/"+spr;
                        if(anchorMode=="SetupBounds")AnchorVisual(node,SetupBounds(layer.skeletonSource,art,setupBounds),Number(row,"anchor_y",.5f),scale);
                        else if(anchorMode!="SourceOrigin")throw new InvalidDataException("Unknown source anchor policy: "+anchorMode);
                    }
                    else if(spr.EndsWith(".cfx",StringComparison.Ordinal))
                    {
                        layer.cfxSource="effect/"+spr;
                        if(anchorMode=="SetupBounds")AnchorVisual(node,EffectBounds(layer.cfxSource,art,setupBounds),Number(row,"anchor_y",.5f),scale);
                        else if(anchorMode!="SourceOrigin")throw new InvalidDataException("Unknown source anchor policy: "+anchorMode);
                    }
                    else throw new InvalidDataException("Unsupported original stage layer: "+spr);
                    layers.Add(layer);
                }
                art.layers=layers.ToArray();
                art.stagePrefab=PrefabUtility.SaveAsPrefabAsset(root,Root+"DamedStage.prefab");
                if(!art.stagePrefab)throw new InvalidDataException("The original stage prefab could not be saved.");
                catalog.stages=new[]{art};EditorUtility.SetDirty(catalog);global::UnityEditor.AssetDatabase.SaveAssets();
                return catalog.stages;
            }
            finally{Object.DestroyImmediate(root);}
        }
        static void AnchorVisual(Transform node,Bounds bounds,float anchorY,float layerScale)
        {
            if(anchorY<0||anchorY>1)throw new InvalidDataException("The source anchor is outside its visual bounds.");
            node.localPosition-=new Vector3(bounds.center.x,bounds.min.y+bounds.size.y*anchorY,0)*layerScale;
        }
        static Bounds SetupBounds(string id,DungeonStageArt art,Dictionary<string,Bounds> cache)
        {
            if(cache.TryGetValue(id,out var cached))return cached;
            var input=art.assets.Single(item=>item.source==id);
            var pages=input.pageNames.Select((name,index)=>(name,index)).ToDictionary(item=>item.name,item=>input.pages[item.index],StringComparer.Ordinal);
            var source=new SkeletonPlayerSource(input.document.text,input.atlas.text,pages,input.premultipliedAlpha,art.sourcePixel);
            var probe=new GameObject("StageBoundsProbe"){hideFlags=HideFlags.HideAndDontSave};
            try
            {
                using var player=new SkeletonPlayerFactory().Create(source,probe.transform);
                var mesh=player.Root.GetComponent<MeshFilter>().sharedMesh;
                if(!mesh||mesh.vertexCount==0)throw new InvalidDataException("The original stage rig has no native setup geometry: "+id);
                var bounds=mesh.bounds;
                if(bounds.size.x<=0||bounds.size.y<=0)throw new InvalidDataException("The original stage rig has empty setup bounds: "+id);
                cache.Add(id,bounds);return bounds;
            }
            finally{Object.DestroyImmediate(probe);}
        }
        static Bounds EffectBounds(string id,DungeonStageArt art,Dictionary<string,Bounds> cache)
        {
            var input=art.assets.Single(item=>item.source==id);var parts=(JArray)JObject.Parse(input.document.text)["primitive"];
            bool first=true;Bounds result=default;
            foreach(var part in parts)
            {
                if((string)part["format"]!="spine")throw new InvalidDataException("Unsupported stage visual bounds primitive: "+id);
                var box=SetupBounds("effect/"+(string)part["source"]+".scsp",art,cache);
                var x=Range(part,"x",0);var y=Range(part,"y",0);var scale=Range(part,"scale",1);var rotation=Range(part,"rotate",0);
                if(scale.x<=0||rotation.y-rotation.x>720)throw new InvalidDataException("Unbounded stage primitive transform: "+id);
                foreach(float px in new[]{box.min.x,box.max.x})foreach(float py in new[]{box.min.y,box.max.y})
                {
                    var angles=new List<float>{-rotation.y,-rotation.x};
                    foreach(float critical in new[]{Mathf.Atan2(-py,px)*Mathf.Rad2Deg,Mathf.Atan2(px,py)*Mathf.Rad2Deg})
                        for(int turn=Mathf.CeilToInt((-rotation.y-critical)/180);turn<=Mathf.FloorToInt((-rotation.x-critical)/180);turn++)angles.Add(critical+180*turn);
                    foreach(float angle in angles)foreach(float size in new[]{scale.x,scale.y})
                    {
                        float radians=angle*Mathf.Deg2Rad;
                        var point=new Vector3((px*Mathf.Cos(radians)-py*Mathf.Sin(radians))*size,(px*Mathf.Sin(radians)+py*Mathf.Cos(radians))*size,0);
                        foreach(float dx in new[]{x.x,x.y})foreach(float dy in new[]{y.x,y.y})
                        {
                            var translated=point+new Vector3(dx,dy,0)*art.sourcePixel;
                            if(first){result=new Bounds(translated,Vector3.zero);first=false;}else result.Encapsulate(translated);
                        }
                    }
                }
            }
            if(first)throw new InvalidDataException("The original stage CFX has no visual bounds: "+id);return result;
        }
        static Vector2 Range(JToken value,string key,float fallback)
        {
            string raw=(string)value[key];if(string.IsNullOrEmpty(raw))return Vector2.one*fallback;
            var fields=raw.Split('~');if(fields.Length<1||fields.Length>2)throw new InvalidDataException("Invalid source range: "+key);
            float Parse(string text)
            {
                if(!float.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out float number)||float.IsNaN(number)||float.IsInfinity(number))throw new InvalidDataException("Invalid source range: "+key);
                return number;
            }
            float min=Parse(fields[0]),max=fields.Length==1?min:Parse(fields[1]);
            if(max<min)throw new InvalidDataException("Reversed source range: "+key);return new Vector2(min,max);
        }
        static float Number(JToken value,string key,float fallback=0)
        {
            string raw=(string)value[key];if(string.IsNullOrEmpty(raw))return fallback;
            if(!float.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out float result) || float.IsNaN(result) || float.IsInfinity(result))
                throw new InvalidDataException("Non-finite original stage field: "+key);
            return result;
        }
        static T Load<T>(string path)where T:Object=>AssetDatabase.LoadAssetAtPath<T>(path)??throw new InvalidDataException("Required original stage dependency is not imported: "+path);
        static T Asset<T>(string path,Func<T> create=null)where T:Object
        {
            var found=AssetDatabase.LoadAssetAtPath<T>(path);if(found)return found;
            if(File.Exists(Native(path)))throw new InvalidDataException("An existing stage asset has a different type; preserve and review its GUID: "+path);
            Directory.CreateDirectory(Native(Path.GetDirectoryName(path)));var asset=create!=null?create():(T)(Object)ScriptableObject.CreateInstance(typeof(T));
            asset.name=Path.GetFileNameWithoutExtension(path);AssetDatabase.CreateAsset(asset,path);return asset;
        }
        static string Native(string path)=>Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName,path);
    }
}
