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
    internal static class MailLetterAuthor
    {
        internal const string Page = "Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab";
        internal static readonly string[] Ids = {
            "2473715077994064181", "6871511787276053537", "7615327909860568835",
            "5258163069881310265", "5560531226363320946", "4608210875277021266",
            "6188904451938650729", "8565192273930380875", "381923306998534808", "5327864194022221206"
        };
        static bool Canonical(RectTransform rect) => rect.anchorMin == Vector2.one * .5f && rect.anchorMax == rect.anchorMin;

        internal static void ConfigureNew(RectTransform letter)
        {
            if (Vector2.Distance(letter.rect.size, new Vector2(1440, 765)) > .003f)
                throw new InvalidDataException("Mail letter must retain its fixed authored owner.");
            foreach (RectTransform child in letter)
            {
                if (Canonical(child)) continue;
                var size = child.rect.size;
                var reference = child.anchorMin + Vector2.Scale(child.anchorMax - child.anchorMin, child.pivot);
                var position = child.anchoredPosition + Vector2.Scale(reference - Vector2.one * .5f, letter.rect.size);
                child.anchorMin = child.anchorMax = Vector2.one * .5f;
                child.sizeDelta = size;
                child.anchoredPosition = position;
            }
        }

        [MenuItem("Tools/游戏主页/更新邮件信件锚点")]
        public static void Generate()
        {
            string path = AssetNamePaths.ResolveAsset(Page);
            byte[] before = File.ReadAllBytes(path), meta = File.ReadAllBytes(path + ".meta");
            string output = Environment.GetEnvironmentVariable("ASTRAL_MAIL_LETTER_GENERATE");
            if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) || Directory.Exists(output))
                throw new InvalidDataException("Use a new absolute generation directory.");
            Directory.CreateDirectory(output);
            File.WriteAllBytes(Path.Combine(output, "BeforeMail.prefab"), before);
            File.WriteAllBytes(Path.Combine(output, "BeforeMail.prefab.meta"), meta);
            GameObject instance = null;
            try
            {
                var source = NameAssetDb.LoadAssetAtPath<GameObject>(Page);
                instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
                instance.SetActive(false);
                var letter = instance.GetComponent<BindingMap>().Require<RectTransform>("detailPanel");
                var targets = letter.Cast<RectTransform>().ToDictionary(Id);
                if (!new HashSet<string>(targets.Keys).SetEquals(Ids))
                    throw new InvalidDataException("Mail letter direct-child identities changed.");
                ConfigureNew(letter);
                var commands = targets.ToDictionary(p => p.Key, p => Fields(p.Value));
                var merged = SummonRectPatch.Merge(before, commands);
                File.WriteAllBytes(path, merged);
                NameAssetDb.ImportAsset(Page, ImportAssetOptions.ForceSynchronousImport);
                if (!File.ReadAllBytes(path).SequenceEqual(merged) || !File.ReadAllBytes(path + ".meta").SequenceEqual(meta))
                    throw new InvalidDataException("Mail import changed data outside the declared vectors.");
                File.WriteAllBytes(Path.Combine(output, "CandidateMail.prefab"), merged);
            }
            catch
            {
                File.WriteAllBytes(path, before);
                File.WriteAllBytes(path + ".meta", meta);
                throw;
            }
            finally { if (instance) Object.DestroyImmediate(instance); }
        }
        static string Id(RectTransform rect)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
            if (!source || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string _, out long id) || AssetDatabase.GetAssetPath(source) != Page)
                throw new InvalidDataException("Mail letter source identity lost.");
            return id.ToString(CultureInfo.InvariantCulture);
        }
        static Dictionary<string, string> Fields(RectTransform rect)
        {
            string Value(Vector2 value) => "{x: " + value.x.ToString("R", CultureInfo.InvariantCulture) + ", y: " + value.y.ToString("R", CultureInfo.InvariantCulture) + "}";
            return new Dictionary<string, string> {
                ["m_AnchorMin"] = Value(rect.anchorMin), ["m_AnchorMax"] = Value(rect.anchorMax),
                ["m_AnchoredPosition"] = Value(rect.anchoredPosition), ["m_SizeDelta"] = Value(rect.sizeDelta)
            };
        }
    }
}
