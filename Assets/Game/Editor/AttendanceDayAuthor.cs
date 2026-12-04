using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    public static class AttendanceDayAuthor
    {
        const string Day = "Assets/Game/Modules/Home/Res/Prefab/MerurinAttendanceDay.prefab";
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/MerurinAttendance.prefab";

        internal static void Configure(BindingMap map)
        {
            var layout = map.GetComponent<AttendanceDayLayout>();
            if (!layout) layout = map.gameObject.AddComponent<AttendanceDayLayout>();
            layout.Configure(map);
        }

        [MenuItem("Tools/游戏主页/更新签到日格布局")]
        public static void Generate()
        {
            var original = new[] { Day,Day+".meta",Page,Page+".meta" }.ToDictionary(AssetNamePaths.ResolveAsset,
                path => System.IO.File.ReadAllBytes(AssetNamePaths.ResolveAsset(path)));
            var expected = new Dictionary<string,byte[]>();
            var errors = new List<string>();
            Application.LogCallback observe = (message,stack,type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message); };
            Application.logMessageReceived += observe;
            try
            {
                var source = NameAssetDb.LoadAssetAtPath<GameObject>(Day);
                var scope = new RawScope { Guid = NameAssetDb.AssetPathToGUID(Day), RootGo = LocalId(source) };
                foreach (var role in Roles(source.GetComponent<BindingMap>())) scope.Roles.Add(role.Key,LocalId(role.Value));
                if (scope.Roles.Count != 5 || scope.Roles.Values.Distinct().Count() != 5) throw new InvalidOperationException("签到5角色身份不完整。");
                var calendar = NameAssetDb.LoadAssetAtPath<GameObject>(Page).GetComponent<BindingMap>();
                var cells = Enumerable.Range(1,28).Select(i => calendar.Require<BindingMap>("day"+i)).ToArray();
                if (cells.Distinct().Count() != 28 || cells.Any(map => NamePrefabs.GetCorrespondingObjectFromOriginalSource(map.gameObject) != source))
                    throw new InvalidOperationException("签到28原日格入口不完整。");
                var root = NamePrefabs.LoadPrefabContents(Day);
                try
                {
                    Configure(root.GetComponent<BindingMap>());
                    scope.Script = NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(root.GetComponent<AttendanceDayLayout>())));
                    if (!NamePrefabs.SaveAsPrefabAsset(root,Day)) throw new InvalidOperationException("签到源保存失败。");
                }
                finally { NamePrefabs.UnloadPrefabContents(root); }
                Commit(Day,scope,true,original,expected);
                root = NamePrefabs.LoadPrefabContents(Page);
                try
                {
                    var map = root.GetComponent<BindingMap>();
                    foreach (int i in Enumerable.Range(1,28)) foreach (var rect in Roles(map.Require<BindingMap>("day"+i)).Values)
                        foreach (string field in Fields)
                        {
                            var property = new SerializedObject(rect).FindProperty(field);
                            if (property.prefabOverride) PrefabUtility.RevertPropertyOverride(property,InteractionMode.AutomatedAction);
                        }
                    if (!NamePrefabs.SaveAsPrefabAsset(root,Page)) throw new InvalidOperationException("签到页面保存失败。");
                }
                finally { NamePrefabs.UnloadPrefabContents(root); }
                Commit(Page,scope,false,original,expected);
                if (errors.Count != 0) throw new InvalidOperationException("签到布局事务出现Unity错误："+errors[0]);
                foreach (var file in expected) if (!System.IO.File.ReadAllBytes(file.Key).SequenceEqual(file.Value)) throw new InvalidOperationException("签到导入改写原文。");
            }
            catch
            {
                foreach (var file in original) System.IO.File.WriteAllBytes(file.Key,file.Value);
                try { foreach (string path in new[] { Day,Page }) NameAssetDb.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport); }
                finally { foreach (var file in original) System.IO.File.WriteAllBytes(file.Key,file.Value); }
                throw;
            }
            finally { Application.logMessageReceived -= observe; }
        }

        static void Commit(string asset,RawScope scope,bool source,Dictionary<string,byte[]> original,Dictionary<string,byte[]> expected)
        {
            string path = AssetNamePaths.ResolveAsset(asset);
            byte[] merged = Merge(original[path],System.IO.File.ReadAllBytes(path),scope,source);
            System.IO.File.WriteAllBytes(path,merged); expected.Add(path,merged);
            foreach (var file in original.Where(pair => pair.Key.EndsWith(".meta",StringComparison.Ordinal)))
                if (!System.IO.File.ReadAllBytes(file.Key).SequenceEqual(file.Value)) throw new InvalidOperationException("签到meta被更改。");
            NameAssetDb.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
            if (!System.IO.File.ReadAllBytes(path).SequenceEqual(merged)) throw new InvalidOperationException("签到导入改写事务原文。");
        }
        static Dictionary<string,RectTransform> Roles(BindingMap map)
        {
            var stamp = map.Require<GameObject>("stamp").transform;
            return new Dictionary<string,RectTransform> { { "date",(RectTransform)map.Require<GameText>("day").transform.parent },
                { "reward",(RectTransform)map.Require<GameButton>("inspect").transform },{ "icon",map.Require<Image>("rewardIcon").rectTransform },
                { "quantity",map.Require<GameText>("quantity").rectTransform },
                { "check",stamp.GetComponentsInChildren<Image>(true).Single(image => image.transform != stamp).rectTransform } };
        }
        static string LocalId(UnityEngine.Object value)
        {
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id) || guid != NameAssetDb.AssetPathToGUID(Day))
                throw new InvalidOperationException("签到原源身份缺失。");
            return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // Pure attendance merge. IDs are supplied by actual source bindings, never an artifact table.
        sealed class RawScope
        {
            public string Guid,RootGo,Script,LayoutId;
            public Dictionary<string,string> Roles = new Dictionary<string,string>();
        }
        static readonly string[] Fields = { "m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta","m_Pivot" };
        static readonly Regex Header = new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        static readonly Regex Modification = new Regex(@"^    - target: \{fileID: (-?\d+), guid: ([a-f0-9]{32}), type: 3\}\r?\n      propertyPath: ([^\r\n]+)\r?\n      value: ?([^\r\n]*)\r?\n      objectReference: \{([^\r\n]*)\}\r?\n",RegexOptions.Multiline);
        static Dictionary<string,string> Documents(string text,out string[] order)
        {
            var parts = Regex.Split(text,@"(?=^---)",RegexOptions.Multiline);
            if (!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z")) throw new InvalidOperationException("签到YAML头无效。");
            var docs = new Dictionary<string,string> { { "Header",parts[0] } }; var ids = new List<string> { "Header" };
            foreach (string part in parts.Skip(1))
            {
                var match = Header.Match(part);
                if (!match.Success || docs.ContainsKey(match.Groups[2].Value)) throw new InvalidOperationException("签到文档ID重复或无效。");
                docs.Add(match.Groups[2].Value,part); ids.Add(match.Groups[2].Value);
            }
            order = ids.ToArray(); return docs;
        }
        static string RootList(string doc) => Regex.Match(doc,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+").Value;
        static byte[] Merge(byte[] beforeBytes,byte[] candidateBytes,RawScope scope,bool source)
        {
            var utf8 = new UTF8Encoding(false,true); var before = Documents(utf8.GetString(beforeBytes),out var order); var after = Documents(utf8.GetString(candidateBytes),out _);
            string extra = "";
            if (source)
            {
                bool IsLayout(KeyValuePair<string,string> doc) => Header.Match(doc.Value).Groups[1].Value == "114" &&
                    Regex.IsMatch(doc.Value,@"(?m)^  m_GameObject: \{fileID: "+Regex.Escape(scope.RootGo)+@"\}\r?$") &&
                    Regex.IsMatch(doc.Value,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+Regex.Escape(scope.Script)+@", type: 3\}\r?$");
                var owners = after.Where(IsLayout).ToArray(); var oldOwners = before.Where(IsLayout).ToArray();
                if (owners.Length != 1 || oldOwners.Length > 1 || oldOwners.Length == 1 && owners[0].Key != oldOwners[0].Key)
                    throw new InvalidOperationException("签到布局组件身份不唯一或更改。");
                scope.LayoutId = owners[0].Key; string layout = owners[0].Value;
                foreach (var role in scope.Roles)
                    if (!Regex.IsMatch(layout,@"(?m)^  "+Regex.Escape(role.Key)+@": \{fileID: "+Regex.Escape(role.Value)+@"\}\r?$")) throw new InvalidOperationException("签到角色引用改变："+role.Key);
                if (before.ContainsKey(scope.LayoutId))
                {
                    if (oldOwners.Length != 1) throw new InvalidOperationException("签到新组件覆盖旧身份。");
                    before[scope.LayoutId] = layout;
                }
                else extra = layout;
                string oldList = RootList(before[scope.RootGo]);
                if (oldList == "" || !after.ContainsKey(scope.RootGo) || !RootList(after[scope.RootGo]).Contains("{fileID: "+scope.LayoutId+"}"))
                    throw new InvalidOperationException("签到原根组件引用缺失。");
                if (!oldList.Contains("{fileID: "+scope.LayoutId+"}"))
                {
                    string newline = oldList.EndsWith("\r\n",StringComparison.Ordinal) ? "\r\n" : "\n";
                    before[scope.RootGo] = before[scope.RootGo].Replace(oldList,oldList+"  - component: {fileID: "+scope.LayoutId+"}"+newline);
                }
                foreach (string id in scope.Roles.Values)
                {
                    if (!before.ContainsKey(id) || !after.ContainsKey(id) || Header.Match(before[id]).Groups[1].Value != "224" || Header.Match(after[id]).Groups[1].Value != "224")
                        throw new InvalidOperationException("签到五角色Rect身份改变。");
                    foreach (string field in Fields)
                    {
                        var a = Regex.Match(before[id],@"(?m)^  "+field+@": [^\r\n]*(\r?\n|$)"); var b = Regex.Match(after[id],@"(?m)^  "+field+@": ([^\r\n]*)(?:\r?\n|$)");
                        if (!a.Success || !b.Success) throw new InvalidOperationException("签到角色缺少布局字段。");
                        string newline = a.Value.EndsWith("\r\n",StringComparison.Ordinal) ? "\r\n" : "\n";
                        before[id] = before[id].Remove(a.Index,a.Length).Insert(a.Index,"  "+field+": "+b.Groups[1].Value+newline);
                    }
                }
            }
            else foreach (string id in order.Where(id => Header.Match(before[id]).Groups[1].Value == "1001"))
            {
                // Only remove five day-role geometry overrides. Retain every outer-root,
                // sprite, font, active and unrelated cache entry byte-for-byte from Before.
                string previous = before[id];
                before[id] = Modification.Replace(previous,entry => entry.Groups[2].Value == scope.Guid && scope.Roles.Values.Contains(entry.Groups[1].Value) &&
                    Regex.IsMatch(entry.Groups[3].Value,@"^m_(AnchorMin|AnchorMax|AnchoredPosition|SizeDelta|Pivot)\.[xy]$") ? "" : entry.Value);
                if (before[id] != previous && !Regex.IsMatch(before[id],@"(?m)^    - target:")) before[id] = Regex.Replace(before[id],@"(?m)^    m_Modifications:(?: \[\])?(\r?\n)","    m_Modifications: []$1");
            }
            return utf8.GetBytes(string.Concat(order.Select(id => before[id]))+extra);
        }
        // End pure attendance merge.
    }
}
