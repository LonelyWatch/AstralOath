using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    internal static class CatalogRectAuthor
    {
        internal const string Page = "Assets/Game/Modules/Home/Res/Prefab/HeroInformation.prefab";
        static bool Axis(float min, float max) => min == max && (min == 0 || min == .5f || min == 1) || min == 0 && max == 1;
        static bool Standard(RectTransform rect) => Axis(rect.anchorMin.x, rect.anchorMax.x) && Axis(rect.anchorMin.y, rect.anchorMax.y);
        static bool Own(RectTransform rect)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
            return !source || AssetDatabase.GetAssetPath(source) == Page;
        }
        internal static void ConfigureNew(BindingMap map)
        {
            var body = (RectTransform)map.Require<GameText>("name").transform.parent;
            if (Vector2.Distance(body.rect.size, new Vector2(1224,915)) > .003f)
                throw new InvalidDataException("Hero information must retain its fixed authored body.");
            foreach (var rect in body.GetComponentsInChildren<RectTransform>(true).Where(r => r != body && Own(r) && !Standard(r)))
            {
                var parent = rect.parent as RectTransform;
                if (!parent || parent.rect.width <= 0 || parent.rect.height <= 0)
                    throw new InvalidDataException("Catalog fixed role has no positive owner: " + rect.name);
                var size = rect.rect.size;
                var reference = rect.anchorMin + Vector2.Scale(rect.anchorMax - rect.anchorMin, rect.pivot);
                var position = rect.anchoredPosition + Vector2.Scale(reference - Vector2.one * .5f, parent.rect.size);
                rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
                rect.sizeDelta = size;
                rect.anchoredPosition = position;
            }
        }
        [MenuItem("Tools/游戏主页/更新英雄说明固定锚点")]
        public static void Generate()
        {
            string path = AssetNamePaths.ResolveAsset(Page), output = Environment.GetEnvironmentVariable("ASTRAL_CATALOG_RECT_GENERATE");
            if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) || Directory.Exists(output))
                throw new InvalidDataException("Use a new absolute generation directory.");
            Directory.CreateDirectory(output);
            byte[] before = File.ReadAllBytes(path), meta = File.ReadAllBytes(path + ".meta");
            File.WriteAllBytes(Path.Combine(output,"BeforeCatalog.prefab"),before);
            File.WriteAllBytes(Path.Combine(output,"BeforeCatalog.prefab.meta"),meta);
            GameObject instance = null;
            try
            {
                instance = (GameObject)PrefabUtility.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Page));
                instance.SetActive(false);
                var targets = instance.GetComponentsInChildren<RectTransform>(true).Where(r => Own(r) && !Standard(r)).ToArray();
                if (targets.Length != 32) throw new InvalidDataException("Expected32 original fixed catalog roles, got " + targets.Length);
                ConfigureNew(instance.GetComponent<BindingMap>());
                var commands = targets.ToDictionary(Id, Fields);
                byte[] merged = SummonRectPatch.Merge(before,commands);
                File.WriteAllBytes(path,merged); NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);
                if (!File.ReadAllBytes(path).SequenceEqual(merged) || !File.ReadAllBytes(path + ".meta").SequenceEqual(meta))
                    throw new InvalidDataException("Catalog import changed fields outside the declared vectors.");
                File.WriteAllBytes(Path.Combine(output,"CandidateCatalog.prefab"),merged);
            }
            catch { File.WriteAllBytes(path,before); File.WriteAllBytes(path + ".meta",meta); throw; }
            finally { if (instance) Object.DestroyImmediate(instance); }
        }
        static string Id(RectTransform rect)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
            if (!source || AssetDatabase.GetAssetPath(source) != Page || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string _,out long id))
                throw new InvalidDataException("Catalog source identity lost.");
            return id.ToString(CultureInfo.InvariantCulture);
        }
        static Dictionary<string,string> Fields(RectTransform r)
        {
            string V(Vector2 p) => "{x: " + p.x.ToString("R",CultureInfo.InvariantCulture) + ", y: " + p.y.ToString("R",CultureInfo.InvariantCulture) + "}";
            return new Dictionary<string,string> { ["m_AnchorMin"]=V(r.anchorMin), ["m_AnchorMax"]=V(r.anchorMax), ["m_AnchoredPosition"]=V(r.anchoredPosition), ["m_SizeDelta"]=V(r.sizeDelta) };
        }
    }
}
