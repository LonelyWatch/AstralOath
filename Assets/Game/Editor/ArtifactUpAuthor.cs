using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class ArtifactUpAuthor
    {
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Guid = "5df659e978850ac4abd5aaa2b21c121a";
        internal static void ConfigureNew(BindingMap map)
        {
            var layout = map.GetComponent<ArtifactUpLayout>();
            if (!layout) layout = map.gameObject.AddComponent<ArtifactUpLayout>();
            EnhanceLayoutAuthor.WithFrame((RectTransform)map.transform, () => layout.Configure(map));
        }

        [MenuItem("Tools/游戏主页/更新神器强化布局")]
        public static void Generate()
        {
            // Saving a complete Hero can also normalize nested prefab caches. Keep every
            // prefab dependency at its entry bytes and merge only the declared Hero scope.
            var assets = NameAssetDb.GetDependencies(Hero).Where(path => path.StartsWith("Assets/Game/", StringComparison.Ordinal) && path.EndsWith(".prefab", StringComparison.Ordinal)).Append(AssetNamePaths.ResolveAsset(Hero)).Distinct();
            var original = assets.SelectMany(path => new[] { path, path + ".meta" }).ToDictionary(path => path, System.IO.File.ReadAllBytes);
            string path = AssetNamePaths.ResolveAsset(Hero); byte[] merged;
            var errors = new List<string>();
            Application.LogCallback observe = (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message); };
            Application.logMessageReceived += observe;
            try
            {
                if (NameAssetDb.AssetPathToGUID(Hero) != Guid) throw new InvalidOperationException("神器强化原Hero GUID改变。");
                var persistent = NameAssetDb.LoadAssetAtPath<GameObject>(Hero);
                var originals = persistent.GetComponentsInChildren<RectTransform>(true);
                string owner = Id(persistent.GetComponent<BindingMap>().Require<BindingMap>("artifactEnhancement").gameObject);
                var root = NamePrefabs.LoadPrefabContents(Hero);
                Dictionary<string, Vector2[]> changes;
                Exception contentError = null;
                try
                {
                    var page = root.GetComponent<BindingMap>().Require<BindingMap>("artifactEnhancement");
                    ConfigureNew(page);
                    changes = page.GetComponent<ArtifactUpLayout>().OwnedRects.ToDictionary(rect => Id(originals.Single(value => PathOf(value, persistent.transform) == PathOf(rect, root.transform))),
                        rect => new[] { rect.anchorMin, rect.anchorMax, rect.anchoredPosition, rect.sizeDelta });
                    if (changes.Count != 76) throw new InvalidOperationException("神器强化76原角色闭包不完整。");
                    if (!NamePrefabs.SaveAsPrefabAsset(root, Hero)) throw new InvalidOperationException("神器强化候选保存失败。");
                }
                catch (Exception error) { contentError = error; throw; }
                finally
                {
                    try { NamePrefabs.UnloadPrefabContents(root); }
                    catch (Exception cleanupError) when (contentError != null) { throw new AggregateException("神器强化操作与Prefab清理均失败。", contentError, cleanupError); }
                }
                var source = NameAssetDb.LoadAssetAtPath<GameObject>(Hero).GetComponent<BindingMap>().Require<BindingMap>("artifactEnhancement").GetComponent<ArtifactUpLayout>();
                string component = Id(source), script = NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(source)));
                merged = EnhanceLayoutAuthor.MergeRects(original[path], changes);
                merged = AppendOwner(merged, System.IO.File.ReadAllBytes(path), owner, component, script, changes.Keys);
                foreach (var file in original) System.IO.File.WriteAllBytes(file.Key, file.Key == path ? merged : file.Value);
                NameAssetDb.ImportAsset(Hero, ImportAssetOptions.ForceSynchronousImport);
                foreach (var file in original)
                    if (!System.IO.File.ReadAllBytes(file.Key).SequenceEqual(file.Key == path ? merged : file.Value)) throw new InvalidOperationException("神器强化导入改写事务原文：" + file.Key);
                if (errors.Count != 0) throw new InvalidOperationException("神器强化生成出现Unity错误：" + errors[0]);
            }
            catch (Exception operationError)
            {
                var rollbackErrors = new List<Exception>();
                void Restore() { foreach (var file in original) try { System.IO.File.WriteAllBytes(file.Key, file.Value); } catch (Exception error) { rollbackErrors.Add(error); } }
                Restore();
                try { NameAssetDb.ImportAsset(Hero, ImportAssetOptions.ForceSynchronousImport); } catch (Exception error) { rollbackErrors.Add(error); }
                Restore();
                if (rollbackErrors.Count != 0) throw new AggregateException("神器强化操作及原文回滚失败。", new[] { operationError }.Concat(rollbackErrors));
                throw;
            }
            finally { Application.logMessageReceived -= observe; }
        }
        static string Id(UnityEngine.Object value)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source ? source : value, out string guid, out long id) || guid != Guid) throw new InvalidOperationException("神器强化Hero原身份丢失。");
            return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        static string PathOf(Transform value, Transform root) => value == root ? "" : PathOf(value.parent, root) + "/" + value.name + "[" + value.GetSiblingIndex() + "]";
        static string Doc(string text, string id) => Regex.Match(text, @"(?ms)^--- !u!\d+ &" + Regex.Escape(id) + @"(?: stripped)?\r?\n.*?(?=^---|\z)").Value;
        static byte[] AppendOwner(byte[] bytes, byte[] candidate, string owner, string id, string script, IEnumerable<string> roles)
        {
            var utf8 = new UTF8Encoding(false, true); string text = utf8.GetString(bytes), proposed = utf8.GetString(candidate), layout = Doc(proposed, id);
            void Validate(string value)
            {
                if (!Regex.IsMatch(value, @"\A--- !u!114 &" + Regex.Escape(id) + @"\r?\n") ||
                    !Regex.IsMatch(value, @"(?m)^  m_GameObject: \{fileID: " + Regex.Escape(owner) + @"\}\r?$") ||
                    !Regex.IsMatch(value, @"(?m)^  m_Script: \{fileID: 11500000, guid: " + Regex.Escape(script) + @", type: 3\}\r?$") || !Regex.IsMatch(value, @"(?m)^  m_Enabled: 1\r?$")) throw new InvalidOperationException("神器强化唯一布局owner身份无效。");
                var references = Regex.Matches(value, @"(?m)^ +(?:- )?(?:[A-Za-z][A-Za-z0-9]*: )?\{fileID: (-?\d+)\}\r?$").Cast<Match>().Select(match => match.Groups[1].Value).ToArray();
                if (references.Length != 76 || references.Distinct().Count() != 76 || !new HashSet<string>(references).SetEquals(roles)) throw new InvalidOperationException("神器强化owner必须精确引用原76角色。");
            }
            Validate(layout);
            string old = Doc(text, id);
            if (old != "") { Validate(old); return bytes; }
            string root = Doc(text, owner);
            var list = Regex.Match(root, @"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");
            if (list.Value == "" || !root.StartsWith("--- !u!1 &" + owner, StringComparison.Ordinal)) throw new InvalidOperationException("神器强化原page GO组件列表缺失。");
            string newline = list.Value.EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            string updated = root.Remove(list.Index, list.Length).Insert(list.Index, list.Value + "  - component: {fileID: " + id + "}" + newline);
            return utf8.GetBytes(text.Replace(root, updated) + layout);
        }
    }
}
