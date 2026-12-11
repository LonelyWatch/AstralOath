using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
using File=global::AstralOath.Editor.NameFiles;
using Directory=global::AstralOath.Editor.NameDirs;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Dungeons;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.U2D;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    // Only seven pinned original PNG dependencies and the six independent flat stage prefabs.
    // The existing UI/Wave authors call these methods; no scenes or earlier prefabs are rewritten here.
    public static class DungeonBgAuthor
    {
        public const string Textures="Assets/Game/Common/Res/Textures/DungeonBackdrops/";
        public const string Stages="Assets/Game/Modules/BattleScene/Res/DungeonStages/Backdrops/";
        public const string CatalogPath=Stages+"BackdropStages.asset";
        static readonly string[] Types={"equipment","accessory","equipment_stone","accessory_stone","gold","penguin","spirit_flower"};

        public static void SynchronizeUi()
        {
            var source=ReadSource();
            var art=Load<DungeonUiArt>(DungeonUiAuthor.ArtPath);
            art.stageBackdrops=source["entries"].Select(row=>new DungeonUiArt.Entry {id=(string)row["id"],image=Sprite(row)}).ToArray();
            EditorUtility.SetDirty(art);
        }

        public static DungeonStageArt[] BuildStages()
        {
            var source=ReadSource();
            float pixel=(float)source["sourcePixel"],brightness=(float)source["combatBrightness"];
            var catalog=Asset<DungeonStageCatalog>(CatalogPath);
            // All seven pinned originals are fully opaque. Reuse the verified Sprite
            // material with its PMA-sRGB correction disabled; no second shader is needed.
            var shader=Load<Shader>(DungeonStageAuthor.Root+"DamedSprite.shader");
            var material=Asset<Material>(Stages+"BackdropMat.mat",()=>new Material(shader));
            material.shader=shader;material.color=Color.white;
            material.SetFloat("_PmaSrgb",0);material.SetFloat("_SrgbVertexTint",0);material.SetFloat("_PresentationBrightness",1);
            material.renderQueue=3000;EditorUtility.SetDirty(material);
            var stages=new List<DungeonStageArt>();
            foreach(var row in source["entries"].Where(r=>(bool)r["battle"]))
            {
                string name=(string)row["name"],id=(string)row["id"];
                var root=new GameObject(name+"Stage");
                try
                {
                    var child=new GameObject("Backdrop");child.transform.SetParent(root.transform,false);
                    var renderer=child.AddComponent<SpriteRenderer>();renderer.sprite=Sprite(row);renderer.sharedMaterial=material;
                    renderer.color=Color.white;renderer.sortingOrder=-100;
                    float scale=Framing(row,"battleScale",1,2),anchor=Framing(row,"battleAnchorY",0,1);
                    child.transform.localScale=Vector3.one*pixel*renderer.sprite.pixelsPerUnit*scale;
                    child.transform.localPosition=Vector3.up*(.5f-anchor)*(scale-1)*(int)row["height"]*pixel;
                    var prefab=PrefabUtility.SaveAsPrefabAsset(root,Stages+name+"Stage.prefab");
                    if(!prefab)throw new InvalidDataException("The original whole-image backdrop prefab could not be saved: "+id);
                    stages.Add(new DungeonStageArt {id=id,stageIds=row["stageIds"].Values<string>().ToArray(),stagePrefab=prefab,coverViewport=true,
                        sourcePixel=pixel,combatBrightness=brightness,runDistance=0,cameraOffset=Vector2.zero,referenceFrame=new Rect(0,0,1,1),
                        designSize=new Vector2((int)row["width"],(int)row["height"]),sourceLayers=Load<TextAsset>(Textures+"Source.json"),
                        layers=new[]{new DungeonStageLayer {path="Backdrop",parallax=0,speed=0,repeatWidth=0,sortingOrder=-100}},
                        assets=Array.Empty<BattleSkillPresentationAsset>()});
                }
                finally{Object.DestroyImmediate(root);}
            }
            catalog.stages=stages.ToArray();EditorUtility.SetDirty(catalog);global::UnityEditor.AssetDatabase.SaveAssets();
            return catalog.stages;
        }

        static JObject ReadSource()
        {
            var source=JObject.Parse(Load<TextAsset>(Textures+"Source.json").text);
            if((int?)source["schemaVersion"]!=1 || (string)source["sourceDirectory"]!="SevenEpicRaw" || (string)source["sourcePrefix"]!="story/bg")
                throw new InvalidDataException("The original whole-image backdrop source identity is missing.");
            float pixel=(float?)source["sourcePixel"]??float.NaN,brightness=(float?)source["combatBrightness"]??float.NaN;
            if(float.IsNaN(pixel)||float.IsInfinity(pixel)||pixel<=0||pixel>1 || float.IsNaN(brightness)||float.IsInfinity(brightness)||brightness<0||brightness>1)
                throw new InvalidDataException("The backdrop pixel scale and combat brightness must be explicit and bounded.");
            var rows=(JArray)source["entries"];
            if(rows==null || rows.Count!=7 || !rows.Select(r=>(string)r["id"]).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(Types.OrderBy(x=>x,StringComparer.Ordinal)))
                throw new InvalidDataException("Exactly one original backdrop per current dungeon type is required.");
            var hashes=new HashSet<string>(StringComparer.Ordinal);var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var stages=new HashSet<string>(StringComparer.Ordinal);
            foreach(var row in rows)
            {
                string id=(string)row["id"],name=(string)row["name"],file=(string)row["file"],hash=(string)row["outputSha256"];
                if(name==null || !Regex.IsMatch(name,"^[A-Z][A-Za-z0-9]{0,14}$") || file!=name+".png" || !names.Add(name) || hash==null || !Regex.IsMatch(hash,"^[0-9a-f]{64}$") || !hashes.Add(hash))
                    throw new InvalidDataException("Backdrop outputs must have unique bounded names and original hashes.");
                if((bool?)row["menu"]!=true || (bool?)row["battle"]!=(id!="equipment") || !row["alphaRange"].Values<int>().SequenceEqual(new[]{255,255}))
                    throw new InvalidDataException("The reviewed backdrop uses are seven opaque menus and six static battle scenes.");
                int width=(int)row["width"],height=(int)row["height"];
                if(width<=height || height<1 || width>8192 || height>8192)throw new InvalidDataException("Only whole original horizontal backgrounds are supported.");
                Framing(row,"battleScale",1,2);Framing(row,"battleAnchorY",0,1);
                if(row["stageIds"].Count()!=7 || row["stageIds"].Values<string>().Any(stage=>!stages.Add(stage)))throw new InvalidDataException("Difficulty bindings must be unique and preserve every category tier.");
                string path=Textures+file;
                using(var sha=SHA256.Create())
                {
                    string actual=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Native(path)))).Replace("-","").ToLowerInvariant();
                    if(actual!=hash || hash!=(string)row["sourceSha256"])throw new InvalidDataException("The whole original backdrop pixels changed: "+id);
                }
                var sprite=Sprite(row);
                if(sprite.rect!=new Rect(0,0,width,height) || sprite.texture.width!=width || sprite.texture.height!=height)
                    throw new InvalidDataException("The original backdrop was cropped or downsampled: "+id);
            }
            foreach(string guid in global::UnityEditor.AssetDatabase.FindAssets("t:SpriteAtlas",new[]{"Assets/Game"}))
            {
                var atlas=global::UnityEditor.AssetDatabase.LoadAssetAtPath<SpriteAtlas>(global::UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if(rows.Any(row=>atlas.CanBindTo(Sprite(row))))throw new InvalidDataException("Whole dungeon backgrounds must not belong to a UI small-image atlas: "+global::UnityEditor.AssetDatabase.GetAssetPath(atlas));
            }
            return source;
        }

        static Sprite Sprite(JToken row)=>Load<Sprite>(Textures+(string)row["file"]);
        static float Framing(JToken row,string key,float minimum,float maximum)
        {
            var token=row[key];
            if(token==null || token.Type!=JTokenType.Float && token.Type!=JTokenType.Integer)throw new InvalidDataException("Backdrop framing must be explicitly numeric: "+key);
            float value=(float)token;
            if(float.IsNaN(value)||float.IsInfinity(value)||value<minimum||value>maximum)throw new InvalidDataException("Backdrop framing exceeds its bounded project range: "+key);
            return value;
        }
        static T Load<T>(string path)where T:Object=>AssetDatabase.LoadAssetAtPath<T>(path)??throw new InvalidDataException("Required original backdrop dependency is not imported: "+path);
        static T Asset<T>(string path,Func<T> create=null)where T:Object
        {
            var found=AssetDatabase.LoadAssetAtPath<T>(path);if(found)return found;
            if(File.Exists(Native(path)))throw new InvalidDataException("Existing backdrop asset has another type; preserve and review its GUID: "+path);
            string folder=Path.GetDirectoryName(path).Replace('\\','/');
            if(!AssetDatabase.IsValidFolder(folder))
            {
                if(Directory.Exists(Native(folder)))AssetDatabase.ImportAsset(folder,ImportAssetOptions.ForceSynchronousImport);
                else AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\','/'),Path.GetFileName(folder));
                if(!AssetDatabase.IsValidFolder(folder))throw new InvalidDataException("Unity could not register the bounded backdrop output folder: "+folder);
            }
            var asset=create!=null?create():(T)(Object)ScriptableObject.CreateInstance(typeof(T));asset.name=Path.GetFileNameWithoutExtension(path);AssetDatabase.CreateAsset(asset,path);return asset;
        }
        static string Native(string path)=>Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName,path);
    }
}
