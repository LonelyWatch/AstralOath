using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string PanelScriptGuid="d9d82809db594648adb794c232042ad7";
        private const string PanelScriptId="9217422721735357724";
        private const string CaptionScriptGuid="958a8a53a1d04a11ac3672b38e909c8b";
        private const string CaptionScriptId="9217422721735357725";

        private static RosterPanelLayout ConfigureRosterPanel(BindingMap filter,RosterPanelLayout.PanelProfile profile)
        {
            var panel=filter.Require<RectTransform>("panel");
            var layout=panel.GetComponent<RosterPanelLayout>()??panel.gameObject.AddComponent<RosterPanelLayout>();
            var ability=filter.Require<GameButton>("showAbility");
            var follower=ability.GetComponent<CaptionIconLayout>()??ability.gameObject.AddComponent<CaptionIconLayout>();
            follower.Configure(filter.Require<GameText>("abilityCaption"),filter.Require<Image>("abilityPower"));
            var root=(RectTransform)filter.transform;
            GameObject reference=null;var parent=root.parent;int sibling=root.GetSiblingIndex();
            var state=(Min:root.anchorMin,Max:root.anchorMax,Pivot:root.pivot,Size:root.sizeDelta,Position:root.anchoredPosition3D,Scale:root.localScale,Rotation:root.localRotation);
            bool inherited=NamePrefabs.GetCorrespondingObjectFromOriginalSource(layout);
            layout.Configure(filter,profile);
            try
            {
                if(root.rect.width<=0||root.rect.height<=0)
                {
                    // Authoring-only explicit reference, not an inferred zero parent or a saved wrapper.
                    reference=new GameObject("RosterReference",typeof(RectTransform));
                    ((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
                    root.SetParent(reference.transform,false);
                }
                layout.Configure(filter,profile);layout.SetLayoutHorizontal();layout.SetLayoutVertical();
                if(inherited)
                {
                    // The profile owns these slots. Clear legacy instance rectangles rather
                    // than saving a second per-node rectangle table over the shared owner.
                    foreach(var rect in layout.OwnedRects().Concat(layout.RemainingRects()).Concat(layout.BoundaryRects()))
                    {
                        var serialized=new UnityEditor.SerializedObject(rect);
                        foreach(string field in new[]{"m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta"})
                            UnityEditor.PrefabUtility.RevertPropertyOverride(serialized.FindProperty(field),UnityEditor.InteractionMode.AutomatedAction);
                    }
                    layout.SetLayoutHorizontal();layout.SetLayoutVertical();
                    NamePrefabs.RecordPrefabInstancePropertyModifications(layout);
                    if(NamePrefabs.GetCorrespondingObjectFromOriginalSource(follower))NamePrefabs.RecordPrefabInstancePropertyModifications(follower);
                }
            }
            finally
            {
                if(reference)
                {
                    root.SetParent(parent,false);root.SetSiblingIndex(sibling);
                    root.anchorMin=state.Min;root.anchorMax=state.Max;root.pivot=state.Pivot;root.sizeDelta=state.Size;
                    root.anchoredPosition3D=state.Position;root.localScale=state.Scale;root.localRotation=state.Rotation;
                    Object.DestroyImmediate(reference);
                }
            }
            return layout;
        }

        public static void GeneratePanelAnchors()
        {
            var source=Load<GameObject>(RosterFilterPath);var bindings=source.GetComponent<BindingMap>();
            var home=Load<GameObject>(HeroInventoryPrefabPath);var picker=home.GetComponent<BindingMap>().Require<BindingMap>("bagPotionPicker");
            var existing=bindings.Require<RectTransform>("panel").GetComponent<RosterPanelLayout>();
            if(existing)
            {
                foreach(var item in new[]{(bindings,0),(picker.Require<BindingMap>("filter"),1),(picker.Require<BindingMap>("awakeningFilter"),2)})
                {
                    var layout=item.Item1.Require<RectTransform>("panel").GetComponent<RosterPanelLayout>();
                    if(!layout||new UnityEditor.SerializedObject(layout).FindProperty("profile").intValue!=item.Item2||
                        layout.OwnedRects().Any(rect=>rect.anchorMin!=Vector2.one*.5f||rect.anchorMax!=Vector2.one*.5f))
                        throw new InvalidOperationException("Partial roster panel migration; no repair may silently replace its source.");
                }
                return;
            }
            var paths=new[]{RosterFilterPath,HeroInventoryPrefabPath,RosterFilterPath+".meta",HeroInventoryPrefabPath+".meta"};
            var originals=paths.Select(System.IO.File.ReadAllBytes).ToArray();
            if(PanelHash(originals[0])!="7adc0ae75fa318469f4b13f85cdcb0ff5602b118d50260e2fc114e9a4b77d807")
                throw new InvalidOperationException("Roster panel source changed since its reviewed39-role baseline.");
            var edits=new Dictionary<string,Vector2[]>();GameObject reference=null;
            try
            {
                reference=new GameObject("RosterReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
                var clone=(GameObject)NamePrefabs.InstantiatePrefab(source,reference.transform);
                var layout=ConfigureRosterPanel(clone.GetComponent<BindingMap>(),RosterPanelLayout.PanelProfile.Default);
                foreach(var rect in layout.OwnedRects())edits.Add(SortSourceId(rect),new[]{rect.anchoredPosition,rect.sizeDelta});
            }
            finally{if(reference)Object.DestroyImmediate(reference);}
            if(edits.Count!=39||PanelHash(Encoding.UTF8.GetBytes(string.Join("\n",edits.Keys.OrderBy(id=>id,StringComparer.Ordinal))))!="fb112877c97a3a240bf258d183f97a2d89f7c2f9efcdaa7ec2410c8c324782b3")
                throw new InvalidOperationException("Roster static39 role identity changed.");
            string Id(Object value)
            {
                if(!UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string _,out long id))throw new InvalidOperationException("Missing roster source identity.");
                return id.ToString(CultureInfo.InvariantCulture);
            }
            var sourceBytes=MergePanelSource(originals[0],edits,Id(bindings.Require<RectTransform>("panel").gameObject),Id(bindings));
            var homeBytes=MergePanelHome(originals[1],new HashSet<string>(edits.Keys));
            try
            {
                System.IO.File.WriteAllBytes(paths[0],sourceBytes);System.IO.File.WriteAllBytes(paths[1],homeBytes);
                UnityEditor.AssetDatabase.ImportAsset(paths[0],UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                UnityEditor.AssetDatabase.ImportAsset(paths[1],UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                if(!originals[2].SequenceEqual(System.IO.File.ReadAllBytes(paths[2]))||!originals[3].SequenceEqual(System.IO.File.ReadAllBytes(paths[3])))
                    throw new InvalidOperationException("Roster panel import changed existing meta.");
            }
            catch
            {
                for(int i=0;i<paths.Length;i++)if(!originals[i].SequenceEqual(System.IO.File.ReadAllBytes(paths[i])))System.IO.File.WriteAllBytes(paths[i],originals[i]);
                UnityEditor.AssetDatabase.ImportAsset(paths[0],UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                UnityEditor.AssetDatabase.ImportAsset(paths[1],UnityEditor.ImportAssetOptions.ForceSynchronousImport);throw;
            }
        }
        private static string PanelHash(byte[] bytes)
        {using var hash=SHA256.Create();return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant();}

        public static void GenerateTailAnchors()
        {
            var source=Load<GameObject>(RosterFilterPath);var bindings=source.GetComponent<BindingMap>();
            var layout=bindings.Require<RectTransform>("panel").GetComponent<RosterPanelLayout>();
            if(!layout)throw new InvalidOperationException("Adopt the original39 panel owner before its remaining53.");
            var paths=new[]{RosterFilterPath,HeroInventoryPrefabPath,RosterFilterPath+".meta",HeroInventoryPrefabPath+".meta"};
            var originals=paths.Select(System.IO.File.ReadAllBytes).ToArray();
            bool Standard(float value)=>value==0||value==.5f||value==1;
            if(PanelHash(originals[0])!="5d30274151ce1aa97435ed807a261f6c4b29a0c9bd9bd9438ea939d2fe493051")
            {
                var ids=new HashSet<string>(layout.RemainingRects().Select(rect=>{
                    if(!UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect,out string _,out long id))throw new InvalidOperationException("Missing tail source identity.");
                    return id.ToString(CultureInfo.InvariantCulture);
                }));
                if(layout.RemainingRects().All(rect=>Standard(rect.anchorMin.x)&&Standard(rect.anchorMin.y)&&Standard(rect.anchorMax.x)&&Standard(rect.anchorMax.y))&&
                    !SortModification.Matches(Encoding.UTF8.GetString(originals[1])).Cast<Match>().Any(m=>TailLayoutModification(m,ids)))return;
                throw new InvalidOperationException("Roster remaining53 baseline changed or migration is partial.");
            }
            var edits=new Dictionary<string,Vector2[]>();GameObject reference=null;
            try
            {
                reference=new GameObject("RosterReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
                var clone=(GameObject)NamePrefabs.InstantiatePrefab(source,reference.transform);
                var configured=ConfigureRosterPanel(clone.GetComponent<BindingMap>(),RosterPanelLayout.PanelProfile.Default);
                foreach(var rect in configured.RemainingRects())edits.Add(SortSourceId(rect),new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
            }
            finally{if(reference)Object.DestroyImmediate(reference);}
            if(edits.Count!=53||PanelHash(Encoding.UTF8.GetBytes(string.Join("\n",edits.Keys.OrderBy(id=>id,StringComparer.Ordinal))))!="b2fd30b7348a8fc122ab5a1838bbe4809e8d9f2b8a2f9b7806bda0266d6f6c15")
                throw new InvalidOperationException("Roster remaining53 role identity changed.");
            var sourceBytes=MergeTailSource(originals[0],edits);var homeBytes=MergeTailHome(originals[1],new HashSet<string>(edits.Keys));
            try
            {
                System.IO.File.WriteAllBytes(paths[0],sourceBytes);System.IO.File.WriteAllBytes(paths[1],homeBytes);
                UnityEditor.AssetDatabase.ImportAsset(paths[0],UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                UnityEditor.AssetDatabase.ImportAsset(paths[1],UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                if(!originals[2].SequenceEqual(System.IO.File.ReadAllBytes(paths[2]))||!originals[3].SequenceEqual(System.IO.File.ReadAllBytes(paths[3])))throw new InvalidOperationException("Tail migration changed existing meta.");
            }
            catch
            {
                for(int i=0;i<paths.Length;i++)if(!originals[i].SequenceEqual(System.IO.File.ReadAllBytes(paths[i])))System.IO.File.WriteAllBytes(paths[i],originals[i]);
                UnityEditor.AssetDatabase.ImportAsset(paths[0],UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                UnityEditor.AssetDatabase.ImportAsset(paths[1],UnityEditor.ImportAssetOptions.ForceSynchronousImport);throw;
            }
        }
        private static bool TailLayoutModification(Match m,HashSet<string> ids)=>m.Groups[2].Value==SortSourceGuid&&ids.Contains(m.Groups[1].Value)&&Regex.IsMatch(m.Groups[3].Value,@"^m_(AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.[xy]$");
        private static byte[] MergeTailSource(byte[] original,Dictionary<string,Vector2[]> edits)
        {
            var utf8=new UTF8Encoding(false,true);var docs=SortDocuments(utf8.GetString(original),out var order);
            if(edits.Count!=53)throw new InvalidOperationException("Tail merge requires exactly53 roles.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            foreach(var item in edits)
            {
                if(item.Value.Length!=4||!docs.TryGetValue(item.Key,out string doc)||!SortDocumentHeader.Match(doc).Groups[1].Value.Equals("224"))throw new InvalidOperationException("Invalid tail Rect identity.");
                var matches=Regex.Matches(doc,fields).Cast<Match>().ToArray();
                if(matches.Length!=4||matches.Select(m=>m.Groups["field"].Value).Distinct().Count()!=4)throw new InvalidOperationException("Tail Rect schema changed.");
                docs[item.Key]=Regex.Replace(doc,fields,m=>{
                    string name=m.Groups["field"].Value;var value=item.Value[name=="AnchorMin"?0:name=="AnchorMax"?1:name=="AnchoredPosition"?2:3];
                    return "  m_"+name+": {x: "+value.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+value.y.ToString("R",CultureInfo.InvariantCulture)+"}";
                });
            }
            return utf8.GetBytes(string.Concat(order.Select(id=>docs[id])));
        }
        private static byte[] MergeTailHome(byte[] original,HashSet<string> ids)
        {
            var utf8=new UTF8Encoding(false,true);var docs=SortDocuments(utf8.GetString(original),out var order);
            foreach(var scope in new[]{("2148206021125200207",28),("3685281127623689699",33)})
            {
                if(!docs.TryGetValue(scope.Item1,out string doc)||!SortDocumentHeader.Match(doc).Groups[1].Value.Equals("1001")||!doc.Contains("  m_SourcePrefab: {fileID: 100100000, guid: "+SortSourceGuid+", type: 3}"))throw new InvalidOperationException("Tail potion instance identity changed.");
                int removed=0;docs[scope.Item1]=SortModification.Replace(doc,m=>{if(!TailLayoutModification(m,ids))return m.Value;removed++;return string.Empty;});
                if(removed!=scope.Item2)throw new InvalidOperationException("Unexpected tail potion override scope.");
            }
            return utf8.GetBytes(string.Concat(order.Select(id=>docs[id])));
        }

        public static void GenerateEdgeAnchors()
        {
            string towerPath=Arena+"Res/Prefab/ArenaTower.prefab";
            var paths=new[]{RosterFilterPath,towerPath,HeroInventoryPrefabPath,RosterFilterPath+".meta",towerPath+".meta",HeroInventoryPrefabPath+".meta"};
            var originals=paths.Select(System.IO.File.ReadAllBytes).ToArray();
            var source=Load<GameObject>(RosterFilterPath);var map=source.GetComponent<BindingMap>();
            var existing=map.Require<RectTransform>("panel").GetComponent<RosterPanelLayout>();
            if(!existing)throw new InvalidOperationException("Adopt existing92 slots before the14 boundaries/icon.");
            bool Standard(float x)=>x==0||x==.5f||x==1;
            if(PanelHash(originals[0])!="46266a543376b3faadd659923f88188811c1b97303813c03db68d6479aa4a3aa")
            {
                var rects=existing.BoundaryRects().Concat(new[]{map.Require<Image>("abilityPower").rectTransform}).ToArray();
                var panel=map.Require<RectTransform>("panel");
                if(panel.anchorMin==Vector2.zero&&panel.anchorMax==Vector2.one&&map.Require<GameButton>("showAbility").GetComponent<CaptionIconLayout>()&&rects.All(r=>Standard(r.anchorMin.x)&&Standard(r.anchorMin.y)&&Standard(r.anchorMax.x)&&Standard(r.anchorMax.y)))return;
                throw new InvalidOperationException("Edge14 baseline changed or migration is partial.");
            }
            if(PanelHash(originals[1])!="a1765bffa49d9ad8ad163ced9d4039c5269edb5575cdbd37fa52e52d1668e521"||PanelHash(originals[2])!="9a53baf21a4d6945e7060b80940d1486046a42a1ceb925396e43248e365fbf94")
                throw new InvalidOperationException("Edge14 consumer baselines changed.");
            var edits=new Dictionary<string,Vector2[]>();GameObject reference=null;
            try
            {
                reference=new GameObject("RosterReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
                var clone=(GameObject)NamePrefabs.InstantiatePrefab(source,reference.transform);var bindings=clone.GetComponent<BindingMap>();
                var layout=ConfigureRosterPanel(bindings,RosterPanelLayout.PanelProfile.Default);
                foreach(var rect in layout.BoundaryRects().Concat(new[]{bindings.Require<Image>("abilityPower").rectTransform}))
                    edits.Add(SortSourceId(rect),new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
            }
            finally{if(reference)Object.DestroyImmediate(reference);}
            if(edits.Count!=14||PanelHash(Encoding.UTF8.GetBytes(string.Join("\n",edits.Keys.OrderBy(id=>id,StringComparer.Ordinal))))!="728b753cda5952401bbccb8b58546e1c9ca71f584691a046223c9240d497cb8b")throw new InvalidOperationException("Edge14 source role identity changed.");
            var merged=new[]{MergeEdgeSource(originals[0],edits),MergeEdgeConsumers(originals[1],new HashSet<string>(edits.Keys),true),MergeEdgeConsumers(originals[2],new HashSet<string>(edits.Keys),false)};
            try
            {
                for(int i=0;i<3;i++)System.IO.File.WriteAllBytes(paths[i],merged[i]);
                for(int i=0;i<3;i++)UnityEditor.AssetDatabase.ImportAsset(paths[i],UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                for(int i=0;i<3;i++)if(!merged[i].SequenceEqual(System.IO.File.ReadAllBytes(paths[i])))throw new InvalidOperationException("Edge14 import changed the exact narrow asset bytes: "+paths[i]);
                for(int i=3;i<6;i++)if(!originals[i].SequenceEqual(System.IO.File.ReadAllBytes(paths[i])))throw new InvalidOperationException("Edge14 import changed existingmeta.");
            }
            catch
            {
                for(int i=0;i<6;i++)if(!originals[i].SequenceEqual(System.IO.File.ReadAllBytes(paths[i])))System.IO.File.WriteAllBytes(paths[i],originals[i]);
                try{for(int i=0;i<3;i++)UnityEditor.AssetDatabase.ImportAsset(paths[i],UnityEditor.ImportAssetOptions.ForceSynchronousImport);}
                finally
                {
                    // A failing importer must not leave even its rollback rewrite behind.
                    for(int i=0;i<6;i++)if(!originals[i].SequenceEqual(System.IO.File.ReadAllBytes(paths[i])))System.IO.File.WriteAllBytes(paths[i],originals[i]);
                    for(int i=0;i<6;i++)if(!originals[i].SequenceEqual(System.IO.File.ReadAllBytes(paths[i])))throw new System.IO.IOException("Edge14 rollback did not restore original bytes: "+paths[i]);
                }
                throw;
            }
        }
        private static byte[] MergeEdgeSource(byte[] original,Dictionary<string,Vector2[]> edits)
        {
            var utf8=new UTF8Encoding(false,true);string text=utf8.GetString(original),nl=text.Contains("\r\n")?"\r\n":"\n";
            var docs=SortDocuments(text,out var order);
            if(edits.Count!=14||docs.ContainsKey(CaptionScriptId)||!docs.ContainsKey(PanelScriptId))throw new InvalidOperationException("Invalid Edge14 component scope.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            foreach(var item in edits)
            {
                if(!docs.TryGetValue(item.Key,out string doc)||!SortDocumentHeader.Match(doc).Groups[1].Value.Equals("224"))throw new InvalidOperationException("Edge source Rect identity changed.");
                var found=Regex.Matches(doc,fields).Cast<Match>().ToArray();if(found.Length!=4||found.Select(m=>m.Groups["field"].Value).Distinct().Count()!=4)throw new InvalidOperationException("Edge Rect schema changed.");
                docs[item.Key]=Regex.Replace(doc,fields,m=>{
                    string name=m.Groups["field"].Value;var value=item.Value[name=="AnchorMin"?0:name=="AnchorMax"?1:name=="AnchoredPosition"?2:3];
                    return "  m_"+name+": {x: "+value.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+value.y.ToString("R",CultureInfo.InvariantCulture)+"}";
                });
            }
            if(Regex.IsMatch(docs[PanelScriptId],@"(?m)^  formation:"))throw new InvalidOperationException("Source formation schema already exists.");
            docs[PanelScriptId]+="  formation: 0"+nl;
            const string row="4052810140807487278";
            if(!docs.ContainsKey(row)||Regex.Matches(docs[row],@"(?m)^  m_Layer:").Count!=1)throw new InvalidOperationException("Caption row identity changed.");
            docs[row]=Regex.Replace(docs[row],@"(?m)^  m_Layer:","  - component: {fileID: "+CaptionScriptId+"}"+nl+"  m_Layer:");
            string component=string.Join(nl,new[]{"--- !u!114 &"+CaptionScriptId,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+row+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+CaptionScriptGuid+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  m_Padding:","    m_Left: 0","    m_Right: 0","    m_Top: 0","    m_Bottom: 0","  m_ChildAlignment: 0","  label: {fileID: 4987958382906419493}","  icon: {fileID: 7681204290425169341}","  side: 39","  gap: 6",""});
            return utf8.GetBytes(string.Concat(order.Select(id=>docs[id]))+component);
        }
        private static byte[] MergeEdgeConsumers(byte[] original,HashSet<string> ids,bool tower)
        {
            var utf8=new UTF8Encoding(false,true);string text=utf8.GetString(original),nl=text.Contains("\r\n")?"\r\n":"\n";var docs=SortDocuments(text,out var order);
            var scopes=tower?new[]{("3114887716508421507",3,true)}:new[]{("1772444771522822324",3,true),("2148206021125200207",8,false),("3685281127623689699",8,false)};
            foreach(var scope in scopes)
            {
                if(!docs.TryGetValue(scope.Item1,out string doc)||!SortDocumentHeader.Match(doc).Groups[1].Value.Equals("1001")||!doc.Contains("  m_SourcePrefab: {fileID: 100100000, guid: "+SortSourceGuid+", type: 3}"))throw new InvalidOperationException("Edge consumer identity changed.");
                int removed=0;string current=SortModification.Replace(doc,m=>{if(!TailLayoutModification(m,ids))return m.Value;removed++;return string.Empty;});
                if(removed!=scope.Item2)throw new InvalidOperationException("Edge consumer override scope changed.");
                if(scope.Item3)
                {
                    if(Regex.Matches(current,@"(?m)^    m_RemovedComponents:").Count!=1)throw new InvalidOperationException("Edge instance schema changed.");
                    string entry=string.Join(nl,new[]{"    - target: {fileID: "+PanelScriptId+", guid: "+SortSourceGuid+", type: 3}","      propertyPath: formation","      value: 1","      objectReference: {fileID: 0}",""});
                    current=Regex.Replace(current,@"(?m)^    m_RemovedComponents:",entry+"    m_RemovedComponents:");
                }
                docs[scope.Item1]=current;
            }
            return utf8.GetBytes(string.Concat(order.Select(id=>docs[id])));
        }

        private static byte[] MergePanelSource(byte[] original,Dictionary<string,Vector2[]> edits,string panelGo,string bindings)
        {
            var utf8=new UTF8Encoding(false,true);string text=utf8.GetString(original),nl=text.Contains("\r\n")?"\r\n":"\n";
            var docs=SortDocuments(text,out var order);
            if(edits.Count!=39||docs.ContainsKey(PanelScriptId)||!docs.ContainsKey(panelGo)||!SortDocumentHeader.Match(docs[panelGo]).Groups[1].Value.Equals("1"))
                throw new InvalidOperationException("Invalid roster panel raw scope.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            foreach(var edit in edits)
            {
                if(!docs.TryGetValue(edit.Key,out string doc)||!SortDocumentHeader.Match(doc).Groups[1].Value.Equals("224"))throw new InvalidOperationException("Missing static roster Rect.");
                var found=Regex.Matches(doc,fields).Cast<Match>().ToArray();
                if(found.Length!=4||found.Select(m=>m.Groups["field"].Value).Distinct().Count()!=4)throw new InvalidOperationException("Roster Rect schema changed.");
                docs[edit.Key]=Regex.Replace(doc,fields,m=>{
                    string field=m.Groups["field"].Value;var value=field=="AnchoredPosition"?edit.Value[0]:field=="SizeDelta"?edit.Value[1]:Vector2.one*.5f;
                    return "  m_"+field+": {x: "+value.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+value.y.ToString("R",CultureInfo.InvariantCulture)+"}";
                });
            }
            if(Regex.Matches(docs[panelGo],@"(?m)^  m_Layer:").Count!=1)throw new InvalidOperationException("Roster panel GameObject schema changed.");
            docs[panelGo]=Regex.Replace(docs[panelGo],@"(?m)^  m_Layer:","  - component: {fileID: "+PanelScriptId+"}"+nl+"  m_Layer:");
            string component=string.Join(nl,new[]{"--- !u!114 &"+PanelScriptId,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+panelGo+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+PanelScriptGuid+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  m_Padding:","    m_Left: 0","    m_Right: 0","    m_Top: 0","    m_Bottom: 0","  m_ChildAlignment: 0","  bindings: {fileID: "+bindings+"}","  profile: 0",""});
            return utf8.GetBytes(string.Concat(order.Select(id=>docs[id]))+component);
        }

        private static byte[] MergePanelHome(byte[] original,HashSet<string> ids)
        {
            var utf8=new UTF8Encoding(false,true);string text=utf8.GetString(original),nl=text.Contains("\r\n")?"\r\n":"\n";
            var docs=SortDocuments(text,out var order);
            var profiles=new[]{("2148206021125200207",1,46),("3685281127623689699",2,38)};
            foreach(var profile in profiles)
            {
                if(!docs.TryGetValue(profile.Item1,out string doc)||!SortDocumentHeader.Match(doc).Groups[1].Value.Equals("1001")||
                    !doc.Contains("  m_SourcePrefab: {fileID: 100100000, guid: "+SortSourceGuid+", type: 3}"))throw new InvalidOperationException("Roster potion profile identity changed.");
                int removed=0;
                string result=SortModification.Replace(doc,m=>{
                    bool allowed=m.Groups[2].Value==SortSourceGuid&&ids.Contains(m.Groups[1].Value)&&Regex.IsMatch(m.Groups[3].Value,@"^m_(AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.[xy]$");
                    if(allowed){removed++;return string.Empty;}return m.Value;
                });
                if(removed!=profile.Item3||Regex.Matches(result,@"(?m)^    m_RemovedComponents:").Count!=1)
                    throw new InvalidOperationException("Unexpected roster potion layout override scope.");
                string entry=string.Join(nl,new[]{"    - target: {fileID: "+PanelScriptId+", guid: "+SortSourceGuid+", type: 3}","      propertyPath: profile","      value: "+profile.Item2,"      objectReference: {fileID: 0}",""});
                docs[profile.Item1]=Regex.Replace(result,@"(?m)^    m_RemovedComponents:",entry+"    m_RemovedComponents:");
            }
            return utf8.GetBytes(string.Concat(order.Select(id=>docs[id])));
        }

        public static void GenerateRosterFilterViews()
        {
            GenerateTowerOpponentViews();
            BuildHomeHeroArt();
            NameAssetDb.SaveAssets();
        }

        public static void GenerateFilterAnchors()
        {
            var root=NamePrefabs.LoadPrefabContents(RosterFilterPath);
            try
            {
                var filter=root.GetComponent<BindingMap>();
                foreach(string group in new[]{"enhance","weaken","general"})
                {
                    bool general=group=="general";
                    var content=filter.Require<BindingMap>(group).Require<RectTransform>("options");
                    RequireRosterEffectGrid(content,general);
                    foreach(Transform child in content)
                        PlaceRosterEffectChoice(child.GetComponent<BindingMap>(),general);
                }
                NamePrefabs.SaveAsPrefabAsset(root,RosterFilterPath);
            }
            finally{ NamePrefabs.UnloadPrefabContents(root); }
        }

        public static void GenerateSetAnchors()
        {
            var root=NamePrefabs.LoadPrefabContents(RosterFilterPath);
            try
            {
                var filter=root.GetComponent<BindingMap>();
                foreach(var set in FilterSets)
                    PlaceRosterSetChoice((RectTransform)filter.Require<GameButton>("set."+set.Key).transform);
                NamePrefabs.SaveAsPrefabAsset(root,RosterFilterPath);
            }
            finally{ NamePrefabs.UnloadPrefabContents(root); }
        }

        public static void GenerateTraitAnchors()
        {
            var root=NamePrefabs.LoadPrefabContents(RosterFilterPath);
            try
            {
                var filter=root.GetComponent<BindingMap>();
                foreach(string group in new[]{"element","class","rarity"})
                    foreach(Transform child in filter.Require<BindingMap>(group).Require<RectTransform>("options"))
                        PlaceRosterTraitChoice(child.GetComponent<BindingMap>(),group=="rarity");
                NamePrefabs.SaveAsPrefabAsset(root,RosterFilterPath);
            }
            finally{ NamePrefabs.UnloadPrefabContents(root); }
        }

        private static void BuildRosterTraitChoice(RectTransform parent,string key,string name,Sprite icon,
            float x,float y,float width,float height,bool numeric)
        {
            // BuildFilterChoice also serves WornBag. Only roster attribute rows use this wrapper.
            BuildFilterChoice(parent,key,name,icon,x,y,width,height);
            PlaceRosterTraitChoice(parent.GetChild(parent.childCount-1).GetComponent<BindingMap>(),numeric);
        }

        private static void PlaceRosterTraitChoice(BindingMap choice,bool numeric)
        {
            if(!choice)throw new InvalidOperationException("Missing roster trait choice bindings.");
            var label=choice.Require<GameText>("label").rectTransform;
            var icon=choice.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Filter choice icon")) as RectTransform;
            RequireRosterTraitPart(label);
            if(icon)RequireRosterTraitPart(icon);
            // Actual Home/Tower2464x1200 reference slot94.97406x71.57030; slot/group widths stay responsive.
            if(icon)PlaceRosterTraitPart(icon,numeric?new Vector2(18.9948f,22.9025f):new Vector2(62.6829f,52.9620f),
                numeric?new Vector2(-8.0728f,0):Vector2.zero);
            if(numeric&&icon)PlaceRosterTraitPart(label,new Vector2(36.0901f,71.5703f),new Vector2(18.0451f,0));
            else
            {
                label.anchorMin=Vector2.zero;label.anchorMax=Vector2.one;
                label.offsetMin=label.offsetMax=Vector2.zero;
            }
        }

        private static void RequireRosterTraitPart(RectTransform rect)
        {
            if(!rect || rect.pivot!=Vector2.one*.5f || rect.localScale!=Vector3.one ||
                Quaternion.Angle(rect.localRotation,Quaternion.identity)>.001f)
                throw new InvalidOperationException("Unexpected roster trait graphic transform: "+(rect?rect.name:"missing"));
        }

        private static void PlaceRosterTraitPart(RectTransform rect,Vector2 size,Vector2 position)
        {
            rect.anchorMin=rect.anchorMax=Vector2.one*.5f;
            rect.sizeDelta=size;rect.anchoredPosition=position;
        }

        [Serializable] private sealed class FilterStatusManifest { public FilterStatusMapping[] statuses; }
        [Serializable] private sealed class FilterStatusMapping { public string kind, group, asset; }
        [Serializable] private sealed class FilterChoiceFile { public RosterFilterChoice[] choices; }
        [Serializable] private sealed class RosterFilterChoice { public string id,group,key,icon,labelKey; public int order; }

        private static RosterFilterChoice[] RosterFilterChoices() => JsonUtility.FromJson<FilterChoiceFile>(
            global::AstralOath.Editor.NameFiles.ReadAllText(Arena+"Configs/FilterChoices.json")).choices;

        private static Material RosterFilterDisabled()
        {
            const string path=Common+"Materials/FilterDisabled.mat";
            var material=NameAssetDb.LoadAssetAtPath<Material>(path);
            if(!material)
            {
                if(!NameAssetDb.IsValidFolder(Common+"Materials"))NameAssetDb.CreateFolder(Common.TrimEnd('/'),"Materials");
                material=new Material(Load<Shader>("Assets/Game/Common/Resources/DraftPortrait.shader"));
                NameAssetDb.CreateAsset(material,path);
            }
            // Existing UI shader supports straight-alpha input, stencil/RectMask and desaturation.
            // No world status texture or material is edited.
            material.EnableKeyword("SOURCE_GAMMA_RAMPS");material.SetFloat("_StraightInput",1);
            material.SetFloat("_Desaturation",1);material.SetFloat("_WhiteFlash",0);
            material.SetFloat("_SoftEffectEdges",0);material.SetFloat("_BlendCardLight",0);material.SetFloat("_PreserveBanLight",1);
            material.SetVector("_RightFade",new Vector4(1,2,0,0));material.SetVector("_RampGeometry",new Vector4(0,0,1,0));
            material.SetVector("_FirstRampInk",Vector4.zero);material.SetVector("_SecondRampInk",Vector4.zero);
            UnityEditor.EditorUtility.SetDirty(material);return material;
        }

        private static void RosterEffectAvailability(BindingMap choice,bool supported)
        {
            choice.Require<GameButton>("button").interactable=supported;
            if(supported)return;
            choice.Require<GameText>("label").color=FilterMuted;
            var icon=choice.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Filter choice icon"));
            if(icon)
            {
                var image=icon.GetComponent<Image>();image.material=RosterFilterDisabled();image.color=new Color(1,1,1,.55f);
            }
        }

        private static Dictionary<string,Sprite> RosterStatusIcons()
        {
            var profile=Load<BattleUnitPresentationProfile>("Assets/Game/Modules/BattleScene/Res/Configs/UnitPresentation.asset");
            var glyphs=profile.StatusGlyphs.Where(sprite=>sprite).ToDictionary(sprite=>SourceAssetKey.Of(sprite)+".png",StringComparer.Ordinal);
            return JsonUtility.FromJson<FilterStatusManifest>(profile.StatusManifest.text).statuses
                .ToDictionary(row=>"status_"+row.kind,row=>glyphs[SourceAssetKey.Resolve(System.IO.Path.GetFileNameWithoutExtension(row.asset))+".png"],StringComparer.Ordinal);
        }

        private static readonly (string Key,string Source,string Asset)[] FilterSets =
        {
            ("attack","att","SetAttack"),("defense","def","SetDefense"),("health","max_hp","SetHealth"),
            ("speed","speed",null),("critical","cri",null),("destruction","cri_dmg","SetDestruction"),
            ("hit","acc","SetHit"),("resistance","res","SetResistance"),("lifesteal","vampire","SetLifesteal"),
            ("counter","counter","SetCounter"),("unity","coop","SetUnity"),("immunity","immune","SetImmunity"),
            ("rage","rage","SetRage"),("penetration","penetrate","SetPenetration"),("revenge","revenge","SetRevenge"),
            ("injury","scar","SetInjury"),("protection","shield","SetProtection"),("torrent","torrent","SetTorrent"),
            ("riposte","riposte","SetRiposte"),("revenant","revenant","SetRevenant")
        };

        private static Sprite RosterSetFrame()
        {
            // sorting_filter_equip_set(_renewal).csb: ImageView cap (44,44,24,24), source 116x116.
            // Cocos top-left Y becomes Unity's bottom=48/top=44. Keep the global 40px import unchanged.
            const string path=Common+"Textures/Formation/RosterSetFrame.asset";
            var source=CommonArt("_box_black_white");
            var pivot=new Vector2(source.pivot.x/source.rect.width,source.pivot.y/source.rect.height);
            var frame=Sprite.Create(source.texture,source.rect,pivot,source.pixelsPerUnit,0,SpriteMeshType.FullRect,new Vector4(44,48,48,44));
            frame.name="RosterSetFrame";
            var existing=NameAssetDb.LoadAssetAtPath<Sprite>(path);
            if(!existing){NameAssetDb.CreateAsset(frame,path);return frame;}
            UnityEditor.EditorUtility.CopySerialized(frame,existing);Object.DestroyImmediate(frame);
            UnityEditor.EditorUtility.SetDirty(existing);return existing;
        }

        private static RectTransform BuildRosterSetChoices(RectTransform panel,List<(string,Object)> controls)
        {
            var root=Area(panel,"Select equipment sets",.318f,.008f,.545f,1.225f);
            // The PNG's asymmetric outer shadow is outside its visible white rule. Keep content bounds
            // aligned with the visible native window, and give the original shadow its own outset.
            var low=new Vector2(32,37)*HomeDesignScale;var high=new Vector2(36,31)*HomeDesignScale;
            root.offsetMin-=low;root.offsetMax+=high;
            var frame=Paint(root,RosterSetFrame(),Color.white,true,true);
            frame.pixelsPerUnitMultiplier=2f/3f;
            var contents=Area(root,"Set contents",0,0,1,1);
            contents.offsetMin=low;contents.offsetMax=-high;
            var all=Button(Area(contents,"Set all",.012f,.025f,.976f,.085f),null,Color.clear);
            all.transition=Selectable.Transition.None;
            var allRect=(RectTransform)all.transform;
            var allSelected=Picture(allRect,"Set all selected",Art("_btn_small_white"),0,0,1,1);
            allSelected.type=Image.Type.Sliced;allSelected.color=new Color32(31,70,26,255);
            controls.Add(("setAllSelected",allSelected));
            Picture(allRect,"All checkbox",CommonArt("cm_checkbg"),.022f,.14f,.053f,.72f,true);
            var allCheck=Picture(allRect,"All checkmark",CommonArt("cm_checkicon2"),.022f,.14f,.053f,.72f,true);
            Picture(allRect,"All symbol",Art("icon_menu_all"),.067f,.025f,.070f,.95f,true);
            FilterText(allRect,"All label","set.all",27,.14f,0,.84f,1,Color.white);
            controls.Add(("set.all",all));controls.Add(("setCheck.all",allCheck));
            var list=Scroll(contents,"Equipment set choices",.025f,.118f,.95f,.88f);
            var column=list.content.GetComponent<VerticalLayoutGroup>();
            column.spacing=8;column.childControlWidth=column.childForceExpandWidth=true;
            column.childControlHeight=true;column.childForceExpandHeight=false;
            RectTransform line=null;
            for(int index=0;index<FilterSets.Length;index++)
            {
                var set=FilterSets[index];
                if(index%2==0)
                {
                    line=Area(list.content,"Set row "+(index/2),0,0,0,0);
                    line.gameObject.AddComponent<LayoutElement>().preferredHeight=72;
                    var pair=line.gameObject.AddComponent<HorizontalLayoutGroup>();pair.spacing=10;
                    pair.childControlWidth=pair.childControlHeight=true;
                    pair.childForceExpandWidth=pair.childForceExpandHeight=true;
                }
                var row=Area(line,"Set "+set.Key,0,0,0,0);
                row.gameObject.AddComponent<LayoutElement>().flexibleWidth=1;
                var button=Button(row,null,Color.clear);
                button.transition=Selectable.Transition.None;
                bool supported=set.Key is "speed" or "critical";
                button.interactable=supported;
                Picture(row,"Set checkbox",CommonArt("cm_checkbg"),0,0,1,1,true);
                var check=Picture(row,"Set selected",CommonArt("cm_checkicon2"),0,0,1,1,true);
                check.enabled=false;
                var sprite=set.Asset==null?InventoryArt("Equipment/icon_set_"+set.Source):FilterSprite(set.Asset);
                var icon=Picture(row,"Set icon",sprite,0,0,1,1,true);
                var ink=supported?Color.white:FilterMuted;
                icon.color=ink;
                Text(row,"Set name",FilterLabelPrefix+"set."+set.Key,28,0,0,1,1,ink,TextAlignmentOptions.MidlineLeft);
                PlaceRosterSetChoice(row);
                controls.Add(("set."+set.Key,button));controls.Add(("setCheck."+set.Key,check));
            }
            return root;
        }

        private static void PlaceRosterSetChoice(RectTransform row)
        {
            var cell=row?row.GetComponent<LayoutElement>():null;
            var line=row?row.parent:null;
            var height=line?line.GetComponent<LayoutElement>():null;
            var pair=line?line.GetComponent<HorizontalLayoutGroup>():null;
            if(!cell || cell.flexibleWidth!=1 || !height || height.preferredHeight!=72 || !pair || pair.spacing!=10 ||
                !pair.childControlWidth || !pair.childControlHeight || !pair.childForceExpandWidth || !pair.childForceExpandHeight)
                throw new InvalidOperationException("Unexpected roster set row layout.");
            var box=RequireRosterSetPart(row,"Set checkbox");
            var check=RequireRosterSetPart(row,"Set selected");
            var icon=RequireRosterSetPart(row,"Set icon");
            var label=RequireRosterSetPart(row,"Set name");
            // Measured Home/Tower2464x1200 cell437.0425x72. Layout still owns the variable cell width.
            PlaceRosterSetImage(box,new Vector2(45.8895f,47.52f),32.5597f);
            PlaceRosterSetImage(check,new Vector2(45.8895f,47.52f),32.5597f);
            PlaceRosterSetImage(icon,new Vector2(52.4451f,47.52f),80.8528f);
            label.anchorMin=Vector2.zero;label.anchorMax=Vector2.one;
            label.offsetMin=new Vector2(113.6310f,0);label.offsetMax=new Vector2(-8.7409f,0);
        }

        private static RectTransform RequireRosterSetPart(RectTransform row,string name)
        {
            var rect=row.Find(global::AstralOath.Client.Core.NodeLabel.Path(name)) as RectTransform;
            if(!rect || rect.pivot!=Vector2.one*.5f || rect.localScale!=Vector3.one ||
                Quaternion.Angle(rect.localRotation,Quaternion.identity)>.001f)
                throw new InvalidOperationException("Unexpected roster set graphic transform: "+name);
            return rect;
        }

        private static void PlaceRosterSetImage(RectTransform rect,Vector2 size,float leftCenter)
        {
            rect.anchorMin=rect.anchorMax=new Vector2(0,.5f);
            rect.sizeDelta=size;rect.anchoredPosition=new Vector2(leftCenter,0);
        }

        private static Image RosterPopupFrame(RectTransform root,string name)
        {
            // Original sorting_filter_stat_list and sorting_filter_unit_add use the same native cap.
            // Keep this child separate: the two potion instances hide it and reuse the sort controls inline.
            var rect=Area(root,name,0,0,1,1);
            rect.offsetMin=-new Vector2(32,37)*HomeDesignScale;
            rect.offsetMax=new Vector2(36,31)*HomeDesignScale;
            var image=Paint(rect,RosterSetFrame(),Color.white,true,true);
            image.pixelsPerUnitMultiplier=2f/3f;
            return image;
        }

        private static void BuildRosterEffectChoice(RectTransform parent,string key,string name,Sprite icon,bool general)
        {
            RequireRosterEffectGrid(parent,general);
            var row=Area(parent,key,0,0,0,0);var button=Button(row,null,Color.clear);
            button.transition=Selectable.Transition.None;
            var selected=Picture(row,"Selected filter state",Art("_btn_small_white"),0,0,1,1);
            selected.type=Image.Type.Sliced;selected.color=new Color32(31,70,26,255);selected.enabled=false;
            Picture(row,"Effect checkbox",CommonArt("cm_checkbg"),0,0,1,1,true);
            var check=Picture(row,"Effect checkmark",CommonArt("cm_checkicon2"),0,0,1,1,true);
            check.enabled=false;
            if(icon)Picture(row,"Filter choice icon",icon,0,0,1,1,true);
            var label=Text(row,"Filter option",null,23,0,0,1,1,
                alignment:TextAlignmentOptions.MidlineLeft);
            label.text=name??"";label.gameObject.SetActive(general||!icon);
            Bind(row,("button",button),("on",selected),("label",label),("check",check));
            PlaceRosterEffectChoice(row.GetComponent<BindingMap>(),general);
            if(key=="all")row.gameObject.SetActive(false);
        }

        private static void RequireRosterEffectGrid(RectTransform content,bool general)
        {
            var grid=content?content.GetComponent<GridLayoutGroup>():null;
            var size=general?new Vector2(300,82.5f):new Vector2(151.5f,84);
            if(!grid || grid.cellSize!=size || grid.constraint!=GridLayoutGroup.Constraint.FixedColumnCount ||
                grid.constraintCount!=(general?2:4))
                throw new InvalidOperationException("Unexpected roster effect grid: "+(general?"general":"enhance/weaken"));
        }

        private static void PlaceRosterEffectChoice(BindingMap choice,bool general)
        {
            if(!choice)throw new InvalidOperationException("Missing roster effect choice bindings.");
            // Source item sizes101x56 and200x55 use the existing1.5 design scale.
            // The GridLayoutGroup owns row size/position; only its fixed internal graphics move here.
            var checkSize=general?new Vector2(39,49.5f):new Vector2(40.905f,50.4f);
            var checkPosition=new Vector2(general?-128.1f:-29.5425f,0);
            PlaceRosterEffectPart((RectTransform)choice.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Effect checkbox")),checkSize,checkPosition);
            PlaceRosterEffectPart(choice.Require<Image>("check").rectTransform,checkSize,checkPosition);
            var icon=choice.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Filter choice icon"));
            if(icon)PlaceRosterEffectPart((RectTransform)icon,general?new Vector2(96,49.5f):new Vector2(48.48f,50.4f),
                new Vector2(general?63:31.815f,0));
            if(general)PlaceRosterEffectPart(choice.Require<GameText>("label").rectTransform,new Vector2(243,82.5f),new Vector2(24,0));
        }

        private static void PlaceRosterEffectPart(RectTransform rect,Vector2 size,Vector2 position)
        {
            if(!rect || rect.pivot!=Vector2.one*.5f || rect.localScale!=Vector3.one ||
                Quaternion.Angle(rect.localRotation,Quaternion.identity)>.001f)
                throw new InvalidOperationException("Unexpected roster effect graphic transform: "+(rect?rect.name:"missing"));
            rect.anchorMin=rect.anchorMax=Vector2.one*.5f;
            rect.sizeDelta=size;
            rect.anchoredPosition=position;
        }
    }
}
