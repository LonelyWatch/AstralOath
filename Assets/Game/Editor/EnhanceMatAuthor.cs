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
    public static class EnhanceMatAuthor
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab";
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Guid = "13c818b709820cb40b851e0c3ff4887d";
        internal static void ConfigureNew(BindingMap map)
        {
            var layout = map.GetComponent<EnhanceMatLayout>();
            if (!layout) layout = map.gameObject.AddComponent<EnhanceMatLayout>();
            layout.Configure(map);
            EnhanceLayoutAuthor.WithFrame((RectTransform)map.transform, () => { layout.SetLayoutHorizontal(); layout.SetLayoutVertical(); });
        }
        internal static void ConfigurePageNew(BindingMap map)
        {
            var layout = map.GetComponent<EnhanceMatLayout>();
            if (!layout) throw new InvalidOperationException("强化页面缺少已采用的材料布局owner。");
            layout.ConfigurePage(map);
            EnhanceLayoutAuthor.WithFrame((RectTransform)map.transform, () => { layout.SetLayoutHorizontal(); layout.SetLayoutVertical(); });
        }

        [MenuItem("Tools/游戏主页/更新强化材料布局")]
        public static void Generate() => GenerateCore(false);

        [MenuItem("Tools/游戏主页/更新强化页面布局")]
        public static void GeneratePage() => GenerateCore(true);

        static void GenerateCore(bool pageRoles)
        {
            var original = new[] { Page, Page + ".meta", Hero, Hero + ".meta" }.ToDictionary(AssetNamePaths.ResolveAsset,
                path => System.IO.File.ReadAllBytes(AssetNamePaths.ResolveAsset(path)));
            string path = AssetNamePaths.ResolveAsset(Page); byte[] merged = null;
            var errors = new List<string>();
            Application.LogCallback observe = (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message); };
            Application.logMessageReceived += observe;
            try
            {
                if (NameAssetDb.AssetPathToGUID(Page) != Guid) throw new InvalidOperationException("强化材料原预制GUID改变。");
                var persistent = NameAssetDb.LoadAssetAtPath<GameObject>(Page);
                var persistentRects = persistent.GetComponentsInChildren<RectTransform>(true);
                var root = NamePrefabs.LoadPrefabContents(Page);
                string rootId = Id(persistent), script, componentId;
                Dictionary<string, Vector2[]> changes;
                string[] allRoles;
                Exception contentError = null;
                try
                {
                    if (pageRoles) ConfigurePageNew(root.GetComponent<BindingMap>()); else ConfigureNew(root.GetComponent<BindingMap>());
                    var layout = root.GetComponent<EnhanceMatLayout>();
                    script = NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(layout)));
                    // Prefab contents are temporary scene objects. Obtain all original IDs
                    // from persistent source objects and sibling-qualified role paths.
                    var selected = pageRoles ? layout.PageRects : layout.OwnedRects;
                    string OriginalId(RectTransform rect) => Id(persistentRects.Single(value => PathOf(value, persistent.transform) == PathOf(rect, root.transform)));
                    changes = selected.ToDictionary(OriginalId,
                        rect => new[] { rect.anchorMin, rect.anchorMax, rect.anchoredPosition, rect.sizeDelta });
                    allRoles = layout.OwnedRects.Concat(layout.PageRects).Select(OriginalId).ToArray();
                    if (changes.Count != (pageRoles ? 47 : 48)) throw new InvalidOperationException("强化原Rect角色闭包不完整。");
                    if (!NamePrefabs.SaveAsPrefabAsset(root, Page)) throw new InvalidOperationException("强化材料候选保存失败。");
                }
                catch (Exception error) { contentError = error; throw; }
                finally
                {
                    try { NamePrefabs.UnloadPrefabContents(root); }
                    catch (Exception cleanupError) when (contentError != null)
                    {
                        throw new AggregateException("强化材料原操作失败且Prefab contents清理失败。", contentError, cleanupError);
                    }
                }
                var source = NameAssetDb.LoadAssetAtPath<GameObject>(Page); componentId = Id(source.GetComponent<EnhanceMatLayout>());
                byte[] candidate = System.IO.File.ReadAllBytes(path);
                // Reuse the existing four-Vector raw boundary. The one new layout document
                // and root component reference are the only structural additions.
                merged = EnhanceLayoutAuthor.MergeRects(original[path], changes);
                merged = AppendLayout(merged, candidate, rootId, componentId, script, allRoles, pageRoles ? changes.Keys : null);
                foreach (var file in original) System.IO.File.WriteAllBytes(file.Key, file.Key == path ? merged : file.Value);
                NameAssetDb.ImportAsset(Page, ImportAssetOptions.ForceSynchronousImport);
                foreach (var file in original)
                    if (!System.IO.File.ReadAllBytes(file.Key).SequenceEqual(file.Key == path ? merged : file.Value)) throw new InvalidOperationException("强化材料导入改写事务原文：" + file.Key);
                if (errors.Count != 0) throw new InvalidOperationException("强化材料生成出现Unity错误：" + errors[0]);
            }
            catch (Exception operationError)
            {
                var rollbackErrors = new List<Exception>();
                void Restore()
                {
                    foreach (var file in original)
                        try { System.IO.File.WriteAllBytes(file.Key, file.Value); }
                        catch (Exception error) { rollbackErrors.Add(error); }
                }
                Restore();
                try { NameAssetDb.ImportAsset(Page, ImportAssetOptions.ForceSynchronousImport); }
                catch (Exception error) { rollbackErrors.Add(error); }
                Restore();
                if (rollbackErrors.Count != 0) throw new AggregateException("强化材料操作失败且原文回滚出现错误。", new[] { operationError }.Concat(rollbackErrors));
                throw;
            }
            finally { Application.logMessageReceived -= observe; }
        }
        static string Id(UnityEngine.Object value)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source ? source : value, out string guid, out long id) || guid != Guid) throw new InvalidOperationException("强化材料原source身份丢失。");
            return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        static string PathOf(Transform value, Transform root) => value == root ? "" : PathOf(value.parent, root) + "/" + value.name + "[" + value.GetSiblingIndex() + "]";
        static string Doc(string text, string id) => Regex.Match(text, @"(?ms)^--- !u!\d+ &" + Regex.Escape(id) + @"(?: stripped)?\r?\n.*?(?=^---|\z)").Value;
        static byte[] AppendLayout(byte[] bytes, byte[] candidate, string owner, string id, string script, IEnumerable<string> roles, IEnumerable<string> pageRoles)
        {
            var utf8 = new UTF8Encoding(false, true); string text = utf8.GetString(bytes), proposed = utf8.GetString(candidate), layout = Doc(proposed, id);
            string[] References(string value) => Regex.Matches(value, @"(?m)^ +(?:- )?(?:[A-Za-z][A-Za-z0-9]*: )?\{fileID: (-?\d+)\}\r?$").Cast<Match>().Select(match => match.Groups[1].Value).Where(value => value != "0").ToArray();
            void Validate(string value, bool exactRoles)
            {
                if (!value.StartsWith("--- !u!114 &" + id + "\n", StringComparison.Ordinal) && !value.StartsWith("--- !u!114 &" + id + "\r\n", StringComparison.Ordinal)) throw new InvalidOperationException("强化材料组件不是唯一新114身份。");
                if (!Regex.IsMatch(value, @"(?m)^  m_GameObject: \{fileID: " + Regex.Escape(owner) + @"\}\r?$") ||
                    !Regex.IsMatch(value, @"(?m)^  m_Script: \{fileID: 11500000, guid: " + Regex.Escape(script) + @", type: 3\}\r?$") || !Regex.IsMatch(value, @"(?m)^  m_Enabled: 1\r?$")) throw new InvalidOperationException("强化材料组件owner/script/启用状态不一致。");
                if (exactRoles)
                {
                    var ids = References(value);
                    if (ids.Length != roles.Count() || ids.Distinct().Count() != ids.Length || !new HashSet<string>(ids).SetEquals(roles)) throw new InvalidOperationException("强化组件实际角色引用不一致。");
                }
            }
            Validate(layout, true); string oldLayout = Doc(text, id);
            if (oldLayout != "")
            {
                Validate(oldLayout, pageRoles == null);
                if (pageRoles == null) return bytes;
                // Extend only the existing owner's details field. Preserve every previous
                // row/slot and built-in component field byte-for-byte, even after Unity Save.
                var pattern = new Regex(@"(?ms)^  details:\r?\n.*?(?=^  [A-Za-z_]|^---|\z)");
                string section = pattern.Match(layout).Value;
                if (section == "" || !new HashSet<string>(References(section)).SetEquals(pageRoles) || References(section).Length != 47)
                    throw new InvalidOperationException("强化页面47新增角色字段不完整。");
                string updated = pattern.IsMatch(oldLayout) ? pattern.Replace(oldLayout, _ => section, 1) : oldLayout + section;
                Validate(updated, true);
                return utf8.GetBytes(text.Replace(oldLayout, updated));
            }
            if (pageRoles != null) throw new InvalidOperationException("强化页面迁移不能新增第二个owner。");
            string root = Doc(text, owner);
            var list = Regex.Match(root, @"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");
            if (list.Value == "" || !root.StartsWith("--- !u!1 &" + owner, StringComparison.Ordinal)) throw new InvalidOperationException("强化材料原GO组件列表缺失。");
            string newline = list.Value.EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            string replacement = root.Remove(list.Index, list.Length).Insert(list.Index, list.Value + "  - component: {fileID: " + id + "}" + newline);
            return utf8.GetBytes(text.Replace(root, replacement) + layout);
        }
    }
}
