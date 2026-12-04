using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    internal static class ReplayAnchorAuthor
    {
        const string Asset="Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab";
        internal static void Configure(BindingMap map){var owner=map.GetComponent<ReplayControlsLayout>()??map.gameObject.AddComponent<ReplayControlsLayout>();owner.Configure(map);}
        [MenuItem("Tools/游戏主页/更新回放控制栏锚点")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_REPLAY_ANCHOR_GEN");if(!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a fresh absolute directory.");Directory.CreateDirectory(output);byte[] before=File.ReadAllBytes(Asset),meta=File.ReadAllBytes(Asset+".meta");File.WriteAllBytes(Path.Combine(output,"Before.prefab"),before);File.WriteAllBytes(Path.Combine(output,"Before.prefab.meta"),meta);var frame=new GameObject("ReplayAuthor",typeof(RectTransform)).GetComponent<RectTransform>();frame.sizeDelta=new Vector2(1920,1080);frame.gameObject.SetActive(false);
            try
            {
                var host=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Asset),frame);var map=host.GetComponent<BindingMap>();Configure(map);var roles=host.GetComponent<ReplayControlsLayout>().OwnedRects();if(roles.Length!=14)throw new InvalidDataException("Replay scope changed.");var own=roles.Where(r=>AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(r))==Asset).ToArray();if(own.Length!=8)throw new InvalidDataException("Replay source role count changed.");var foreign=roles.Except(own).ToArray();if(foreign.Length!=6)throw new InvalidDataException("Replay consumer role count changed.");
                var changes=own.ToDictionary(Local,r=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});byte[] merged=EnhanceLayoutAuthor.MergeRects(before,changes);string raw=Encoding.UTF8.GetString(before);var plan=new JArray();
                foreach(var rect in foreign)
                {
                    // The binding map serializes the Button/Text aliases, not every nested Rect alias.
                    var references=new Object[]{map.Require<GameButton>("pause"),map.Require<GameButton>("speed"),map.Require<GameButton>("exit"),map.Require<GameText>("pauseLabel"),map.Require<GameText>("speedLabel"),map.Require<GameText>("exitLabel")};var reference=references.Single(c=>((Component)c).transform==rect);
                    string alias=Document(raw,Local(reference));string instance=Regex.Match(alias,@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}").Groups[1].Value;string doc=Document(raw,instance);string guid=Regex.Match(doc,@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}").Groups[1].Value;var source=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(rect,AssetDatabase.GUIDToAssetPath(guid));if(!source||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string sourceGuid,out long id)||sourceGuid!=guid)throw new InvalidDataException("Replay source-specific instance target missing.");
                    var values=new JObject();void Add(string key,Vector2 v){values[key+".x"]=v.x.ToString("R",CultureInfo.InvariantCulture);values[key+".y"]=v.y.ToString("R",CultureInfo.InvariantCulture);}Add("m_AnchorMin",rect.anchorMin);Add("m_AnchorMax",rect.anchorMax);Add("m_AnchoredPosition",rect.anchoredPosition);Add("m_SizeDelta",rect.sizeDelta);plan.Add(new JObject{["instance"]=instance,["guid"]=guid,["target"]=id.ToString(CultureInfo.InvariantCulture),["values"]=values});
                }
                merged=ReviewPlaceAuthor.Merge(merged,plan);merged=Append(merged,Local(host),Local(map));File.WriteAllText(Path.Combine(output,"Consumers.json"),plan.ToString());File.WriteAllBytes(Path.Combine(output,"Candidate.prefab"),merged);File.WriteAllBytes(Asset,merged);AssetDatabase.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);if(!File.ReadAllBytes(Asset).SequenceEqual(merged)||!File.ReadAllBytes(Asset+".meta").SequenceEqual(meta))throw new InvalidDataException("Replay import changed undeclared bytes.");
            }
            catch{File.WriteAllBytes(Asset,before);File.WriteAllBytes(Asset+".meta",meta);throw;}
            finally{Object.DestroyImmediate(frame.gameObject);}
        }
        static string Local(Object value){var source=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(value,Asset);if(!source||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Asset))throw new InvalidDataException("Replay local source alias missing.");return id.ToString(CultureInfo.InvariantCulture);}
        static string Document(string text,string id){var found=Regex.Matches(text,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(found.Count!=1)throw new InvalidDataException("Replay source document missing/duplicate.");return found[0].Value;}
        static byte[] Append(byte[] data,string go,string map)
        {
            const string id="9217422721735357893";string raw=Encoding.UTF8.GetString(data),old=Document(raw,go),nl=raw.Contains("\r\n")?"\r\n":"\n";if(raw.Contains("--- !u!114 &"+id)||!old.StartsWith("--- !u!1 &",StringComparison.Ordinal)||Regex.Matches(old,@"(?m)^  m_Layer:").Count!=1)throw new InvalidDataException("Replay owner schema changed.");raw=raw.Replace(old,Regex.Replace(old,@"(?m)^  m_Layer:","  - component: {fileID: "+id+"}"+nl+"  m_Layer:"));string guid=AssetDatabase.AssetPathToGUID("Assets/Game/Common/ReplayControlsLayout.cs");if(guid.Length!=32)throw new InvalidDataException("Replay layout script GUID missing.");raw+=string.Join(nl,new[]{"--- !u!114 &"+id,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+go+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+guid+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  bindings: {fileID: "+map+"}",""});return new UTF8Encoding(false).GetBytes(raw);
        }
    }
}
