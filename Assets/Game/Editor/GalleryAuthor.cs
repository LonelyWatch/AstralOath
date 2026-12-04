using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class GalleryAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/ArtifactInformation.prefab";
        const string Guid="779280de96672134a95dffb6623c601e";
        sealed class Role
        {
            internal readonly string Id,Path;
            internal readonly int Kind;
            internal Role(string id,string path,int kind){Id=id;Path=path;Kind=kind;}
        }
        // Centered content, top-width header, left icon, right label, and artwork/backdrop stretch.
        static readonly Role[] Roles={
            new Role("1505115421857943411","Painting/Oriented painting page/Gallery header",1),
            new Role("4063247490685926509","Painting/Oriented painting page/Gallery controls shadow",0),
            new Role("6008598308261809496","Painting/Oriented painting page/Rotate",0),
            new Role("3625695866448039362","Painting/Oriented painting page/Gesture hint/Information",0),
            new Role("3421669973904532624","Painting/Oriented painting page/Rotate/Rotate icon",2),
            new Role("2041802626187311291","Painting/Oriented painting page/Rotate/Label",3),
            new Role("2813415213346316971","Painting/Oriented painting page/Gesture hint/Instructions",0),
            new Role("8688796443302725948","Painting/Oriented painting page/Gesture hint",0),
            new Role("8451608348771344637","Painting/Oriented painting page/Full painting",4),
            new Role("6698437731315349779","Painting/Original gallery backdrop",4),
        };
        static Vector2[] Anchors(int kind)
        {
            if(kind==1)return new[]{new Vector2(0,1),Vector2.one};
            if(kind==2)return new[]{new Vector2(0,.5f),new Vector2(0,.5f)};
            if(kind==3)return new[]{new Vector2(1,0),Vector2.one};
            if(kind==4)return new[]{Vector2.zero,Vector2.one};
            return new[]{Vector2.one*.5f,Vector2.one*.5f};
        }
        static RectTransform Require(BindingMap map,Role role)
        {
            var rect=map.transform.Find(NodeLabel.Path(role.Path)) as RectTransform;
            if(!rect)throw new InvalidOperationException("Gallery role source path changed: "+role.Path);
            return rect;
        }
        internal static void ConfigureNew(BindingMap map)
        {
            // Convert only the saved authored rectangles. Runtime orientation later
            // recomputes these same semantic roles from each actual painting parent.
            EnhanceLayoutAuthor.WithFrame((RectTransform)map.transform,()=>
            {
                var changes=Roles.Select(role=>new{Rect=Require(map,role),Anchors=Anchors(role.Kind)}).ToDictionary(value=>value.Rect,value=>Geometry(value.Rect,value.Anchors));
                foreach(var pair in changes)
                {
                    pair.Key.anchorMin=pair.Value[0];pair.Key.anchorMax=pair.Value[1];
                    pair.Key.anchoredPosition=pair.Value[2];pair.Key.sizeDelta=pair.Value[3];
                }
            });
        }
        static Vector2[] Geometry(RectTransform rect,Vector2[] anchors)
        {
            var parent=rect.parent as RectTransform;
            if(!parent||parent.rect.width<=0||parent.rect.height<=0||rect.rect.width<=0||rect.rect.height<=0)throw new InvalidOperationException("Gallery requires actual positive authored parent/role dimensions: "+rect.name);
            var previous=rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot);
            var next=anchors[0]+Vector2.Scale(anchors[1]-anchors[0],rect.pivot);
            return new[]{anchors[0],anchors[1],rect.anchoredPosition+Vector2.Scale(previous-next,parent.rect.size),rect.rect.size-Vector2.Scale(anchors[1]-anchors[0],parent.rect.size)};
        }
        [MenuItem("Tools/游戏主页/更新神器画廊标准锚点")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_GALLERY_GENERATE");
            if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a new absolute gallery generation directory.");
            Directory.CreateDirectory(output);
            var assets=NameAssetDb.GetDependencies(Page).Where(path=>path.StartsWith("Assets/Game/",StringComparison.Ordinal)&&path.EndsWith(".prefab",StringComparison.Ordinal)).Append(AssetNamePaths.ResolveAsset(Page)).Distinct();
            var original=assets.SelectMany(path=>new[]{path,path+".meta"}).ToDictionary(path=>path,File.ReadAllBytes);
            string path=AssetNamePaths.ResolveAsset(Page);GameObject instance=null;
            var errors=new List<string>();Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};
            Application.logMessageReceived+=observe;
            try
            {
                if(NameAssetDb.AssetPathToGUID(Page)!=Guid)throw new InvalidOperationException("Gallery source GUID changed.");
                File.WriteAllBytes(Path.Combine(output,"BeforeGallery.prefab"),original[path]);File.WriteAllBytes(Path.Combine(output,"BeforeGallery.prefab.meta"),original[path+".meta"]);
                instance=(GameObject)PrefabUtility.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Page));var map=instance.GetComponent<BindingMap>();
                var targets=Roles.ToDictionary(role=>role.Id,role=>Require(map,role));
                foreach(var pair in targets)if(Id(pair.Value)!=pair.Key)throw new InvalidOperationException("Gallery original GUID/fileID/path closure changed: "+pair.Key);
                ConfigureNew(map);
                var changes=targets.ToDictionary(pair=>pair.Key,pair=>new[]{pair.Value.anchorMin,pair.Value.anchorMax,pair.Value.anchoredPosition,pair.Value.sizeDelta});
                if(changes.Count!=10)throw new InvalidOperationException("Gallery source closure must contain10 original Rects.");
                byte[] merged=EnhanceLayoutAuthor.MergeRects(original[path],changes);
                File.WriteAllBytes(path,merged);NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);
                foreach(var file in original)if(!File.ReadAllBytes(file.Key).SequenceEqual(file.Key==path?merged:file.Value))throw new InvalidOperationException("Gallery authoring changed undeclared raw bytes: "+file.Key);
                if(errors.Count!=0)throw new InvalidOperationException("Gallery authoring emitted Unity error: "+errors[0]);
                File.WriteAllBytes(Path.Combine(output,"CandidateGallery.prefab"),merged);
            }
            catch(Exception operationError)
            {
                var rollbackErrors=new List<Exception>();
                void Restore(){foreach(var file in original)try{File.WriteAllBytes(file.Key,file.Value);}catch(Exception error){rollbackErrors.Add(error);}}
                Restore();try{NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){rollbackErrors.Add(error);}Restore();
                if(rollbackErrors.Count!=0)throw new AggregateException("Gallery authoring and exact rollback failed.",new[]{operationError}.Concat(rollbackErrors));throw;
            }
            finally{if(instance)Object.DestroyImmediate(instance);Application.logMessageReceived-=observe;}
        }
        static string Id(RectTransform rect)
        {
            var source=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
            if(!source||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id)||guid!=Guid)throw new InvalidOperationException("Gallery persistent identity lost.");
            return id.ToString(CultureInfo.InvariantCulture);
        }
    }
}
