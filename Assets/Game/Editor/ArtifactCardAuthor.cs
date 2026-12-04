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
    public static class ArtifactCardAuthor
    {
        const string Card = "Assets/Game/Modules/Home/Res/Prefab/ArtifactInventoryCard.prefab";
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Guid = "35f96ec1b8b148a09f00b0b41639f72b";
        internal static void ConfigureNew(BindingMap map)
        {
            var layout = map.GetComponent<ArtifactCardLayout>();
            if (!layout) layout = map.gameObject.AddComponent<ArtifactCardLayout>();
            if (((RectTransform)map.transform).rect.width <= 0 || ((RectTransform)map.transform).rect.height <= 0) throw new InvalidOperationException("神器卡缺少实际正设计尺寸。");
            layout.Configure(map);
        }

        [MenuItem("Tools/游戏主页/更新神器卡布局")]
        public static void Generate()
        {
            // Unity may normalize nested caches while saving. Preserve dependencies and
            // the complete consumer Hero at entry bytes; only merge the Card25 scope.
            var assets = NameAssetDb.GetDependencies(Card).Where(path => path.StartsWith("Assets/Game/", StringComparison.Ordinal) && path.EndsWith(".prefab", StringComparison.Ordinal)).Append(AssetNamePaths.ResolveAsset(Card)).Append(AssetNamePaths.ResolveAsset(Hero)).Distinct();
            var original = assets.SelectMany(path => new[] { path, path + ".meta" }).ToDictionary(path => path, System.IO.File.ReadAllBytes);
            string path = AssetNamePaths.ResolveAsset(Card); byte[] merged;
            var errors = new List<string>();
            Application.LogCallback observe = (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message); };
            Application.logMessageReceived += observe;
            try
            {
                if (NameAssetDb.AssetPathToGUID(Card) != Guid) throw new InvalidOperationException("神器卡原Card GUID改变。");
                var persistent = NameAssetDb.LoadAssetAtPath<GameObject>(Card);
                var originals = persistent.GetComponentsInChildren<RectTransform>(true);
                string owner = Id(persistent);
                var root = NamePrefabs.LoadPrefabContents(Card);
                Dictionary<string, Vector2[]> changes;
                Exception contentError = null;
                try
                {
                    var page = root.GetComponent<BindingMap>();
                    ConfigureNew(page);
                    changes = page.GetComponent<ArtifactCardLayout>().OwnedRects.ToDictionary(rect => Id(originals.Single(value => PathOf(value, persistent.transform) == PathOf(rect, root.transform))),
                        rect => new[] { rect.anchorMin, rect.anchorMax, rect.anchoredPosition, rect.sizeDelta });
                    if (changes.Count != 25) throw new InvalidOperationException("神器卡25原角色闭包不完整。");
                    if (!NamePrefabs.SaveAsPrefabAsset(root, Card)) throw new InvalidOperationException("神器卡候选保存失败。");
                }
                catch (Exception error) { contentError = error; throw; }
                finally
                {
                    try { NamePrefabs.UnloadPrefabContents(root); }
                    catch (Exception cleanupError) when (contentError != null) { throw new AggregateException("神器卡操作与Prefab清理均失败。", contentError, cleanupError); }
                }
                var source = NameAssetDb.LoadAssetAtPath<GameObject>(Card).GetComponent<ArtifactCardLayout>();
                string component = Id(source), script = NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(source)));
                merged = EnhanceLayoutAuthor.MergeRects(original[path], changes);
                merged = AppendOwner(merged, System.IO.File.ReadAllBytes(path), owner, component, script, changes.Keys);
                foreach (var file in original) System.IO.File.WriteAllBytes(file.Key, file.Key == path ? merged : file.Value);
                NameAssetDb.ImportAsset(Card, ImportAssetOptions.ForceSynchronousImport);
                foreach (var file in original)
                    if (!System.IO.File.ReadAllBytes(file.Key).SequenceEqual(file.Key == path ? merged : file.Value)) throw new InvalidOperationException("神器卡导入改写事务原文：" + file.Key);
                if (errors.Count != 0) throw new InvalidOperationException("神器卡生成出现Unity错误：" + errors[0]);
            }
            catch (Exception operationError)
            {
                var rollbackErrors = new List<Exception>();
                void Restore() { foreach (var file in original) try { System.IO.File.WriteAllBytes(file.Key, file.Value); } catch (Exception error) { rollbackErrors.Add(error); } }
                Restore();
                try { NameAssetDb.ImportAsset(Card, ImportAssetOptions.ForceSynchronousImport); } catch (Exception error) { rollbackErrors.Add(error); }
                Restore();
                if (rollbackErrors.Count != 0) throw new AggregateException("神器卡操作及原文回滚失败。", new[] { operationError }.Concat(rollbackErrors));
                throw;
            }
            finally { Application.logMessageReceived -= observe; }
        }
        static string Id(UnityEngine.Object value)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source ? source : value, out string guid, out long id) || guid != Guid) throw new InvalidOperationException("神器卡Card原身份丢失。");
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
                    !Regex.IsMatch(value, @"(?m)^  m_Script: \{fileID: 11500000, guid: " + Regex.Escape(script) + @", type: 3\}\r?$") || !Regex.IsMatch(value, @"(?m)^  m_Enabled: 1\r?$")) throw new InvalidOperationException("神器卡唯一布局owner身份无效。");
                var references = Regex.Matches(value, @"(?m)^ +(?:- )?(?:[A-Za-z][A-Za-z0-9]*: )?\{fileID: (-?\d+)\}\r?$").Cast<Match>().Select(match => match.Groups[1].Value).ToArray();
                if (references.Length != 25 || references.Distinct().Count() != 25 || !new HashSet<string>(references).SetEquals(roles)) throw new InvalidOperationException("神器卡owner必须精确引用原25角色。");
            }
            Validate(layout);
            string old = Doc(text, id);
            if (old != "") { Validate(old); if (old != layout) throw new InvalidOperationException("神器卡既有owner发生未声明配置变化。"); return bytes; }
            string root = Doc(text, owner);
            var list = Regex.Match(root, @"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");
            if (list.Value == "" || !root.StartsWith("--- !u!1 &" + owner, StringComparison.Ordinal)) throw new InvalidOperationException("神器卡原page GO组件列表缺失。");
            string newline = list.Value.EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            string updated = root.Remove(list.Index, list.Length).Insert(list.Index, list.Value + "  - component: {fileID: " + id + "}" + newline);
            return utf8.GetBytes(text.Replace(root, updated) + layout);
        }
    }
}
