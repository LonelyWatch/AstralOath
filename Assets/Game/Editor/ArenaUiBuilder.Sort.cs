using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private static readonly string[] RosterSortSlots = { "stars", "level", "name", "bond", "imprint", "acquired",
            "power", "attack", "defense", "health", "speed", "critChance", "critDamage", "effectiveness", "resistance" };

        public static void GenerateSortAnchors()
        {
            var paths=new[]{RosterFilterPath,HeroInventoryPrefabPath,RosterFilterPath+".meta",HeroInventoryPrefabPath+".meta"};
            var originals=paths.Select(System.IO.File.ReadAllBytes).ToArray();
            try
            {
                GenerateSortSourceAnchors();
                SortOverrideScope promotion=null,awakening=null;
                var home=NamePrefabs.LoadPrefabContents(HeroInventoryPrefabPath);
                try
                {
                    var picker=home.GetComponent<BindingMap>().Require<BindingMap>("bagPotionPicker");
                    promotion=PlacePotionSortInteriors(picker.Require<BindingMap>("filter"),false);
                    awakening=PlacePotionSortInteriors(picker.Require<BindingMap>("awakeningFilter"),true);
                    NamePrefabs.SaveAsPrefabAsset(home,HeroInventoryPrefabPath);
                }
                finally { NamePrefabs.UnloadPrefabContents(home); }
                var merged=MergeSortHome(originals[1],System.IO.File.ReadAllBytes(HeroInventoryPrefabPath),promotion,awakening);
                System.IO.File.WriteAllBytes(HeroInventoryPrefabPath,merged);
                if(!originals[2].SequenceEqual(System.IO.File.ReadAllBytes(paths[2]))||!originals[3].SequenceEqual(System.IO.File.ReadAllBytes(paths[3])))
                    throw new InvalidOperationException("Sort authoring changed existing meta data.");
                UnityEditor.AssetDatabase.ImportAsset(HeroInventoryPrefabPath,UnityEditor.ImportAssetOptions.ForceSynchronousImport);
            }
            catch
            {
                for(int i=0;i<paths.Length;i++)System.IO.File.WriteAllBytes(paths[i],originals[i]);
                UnityEditor.AssetDatabase.ImportAsset(RosterFilterPath,UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                UnityEditor.AssetDatabase.ImportAsset(HeroInventoryPrefabPath,UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                throw;
            }
        }

        private static void EnsureRosterSortSource()
        {
            var asset=NameAssetDb.LoadAssetAtPath<GameObject>(RosterFilterPath);
            if(!asset.GetComponent<BindingMap>().Require<GameButton>("sort_name").transform.Find("LabelRail"))
                GenerateSortSourceAnchors();
        }

        private static void GenerateSortSourceAnchors()
        {
            var source = NamePrefabs.LoadPrefabContents(RosterFilterPath);
            try
            {
                PlaceRosterSortInteriors(source.GetComponent<BindingMap>());
                NamePrefabs.SaveAsPrefabAsset(source, RosterFilterPath);
            }
            finally { NamePrefabs.UnloadPrefabContents(source); }

        }

        private static bool RosterSortHasIcon(string slot) => slot is "power" or "attack" or "defense" or "health" or "speed"
            or "critChance" or "critDamage" or "effectiveness" or "resistance";

        private static void PlaceRosterSortInteriors(BindingMap filter)
        {
            foreach (string slot in RosterSortSlots)
            {
                var label = filter.Require<GameText>("sort_" + slot + "_label").rectTransform;
                var up = filter.Require<Image>("sort_" + slot + "_up").rectTransform;
                var down = filter.Require<Image>("sort_" + slot + "_down").rectTransform;
                var icon = RosterSortHasIcon(slot) ? filter.Require<Image>("sort_" + slot + "_icon").rectTransform : null;
                BuildRosterSortLayout(filter.Require<GameButton>("sort_" + slot).GetComponent<RectTransform>(),label,up,down,icon);
            }
        }

        private static void PlaceRosterSortRow(RectTransform row, string slot)
        {
            var label = (RectTransform)row.Find(NodeLabel.Path("Sort name"));
            var up = (RectTransform)row.Find(NodeLabel.Path("Ascending"));
            var down = (RectTransform)row.Find(NodeLabel.Path("Descending"));
            var icon = row.Find(NodeLabel.Path("Sort attribute icon")) as RectTransform;
            BuildRosterSortLayout(row,label,up,down,icon);
        }

        private static RectTransform SortLayoutRect(RectTransform parent,string name)
        {
            var rect=parent.Find(name) as RectTransform;
            if(rect)return rect;
            rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false);rect.gameObject.layer=parent.gameObject.layer;
            rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
            return rect;
        }

        private static LayoutElement SortWeight(RectTransform rect,float horizontal,float vertical)
        {
            var element=rect.GetComponent<LayoutElement>()??rect.gameObject.AddComponent<LayoutElement>();
            element.minWidth=element.minHeight=element.preferredWidth=element.preferredHeight=0;
            element.flexibleWidth=horizontal;element.flexibleHeight=vertical;return element;
        }

        private static void SortGroup(HorizontalOrVerticalLayoutGroup group,bool horizontal)
        {
            group.padding=new RectOffset();group.spacing=0;group.childAlignment=TextAnchor.UpperLeft;
            group.childControlWidth=group.childControlHeight=true;
            group.childForceExpandWidth=!horizontal;group.childForceExpandHeight=horizontal;
        }

        private static RectTransform SortRail(RectTransform row,string name,float left,float middle,float right)
        {
            var rail=SortLayoutRect(row,name);
            SortGroup(rail.GetComponent<HorizontalLayoutGroup>()??rail.gameObject.AddComponent<HorizontalLayoutGroup>(),true);
            SortWeight(SortLayoutRect(rail,"LeftGap"),left,1);
            var body=SortLayoutRect(rail,"Slot");SortWeight(body,middle,1);
            SortWeight(SortLayoutRect(rail,"RightGap"),right,1);
            return body;
        }

        private static RectTransform SortVerticalSlot(RectTransform slot,float top,float middle,float bottom)
        {
            SortGroup(slot.GetComponent<VerticalLayoutGroup>()??slot.gameObject.AddComponent<VerticalLayoutGroup>(),false);
            SortWeight(SortLayoutRect(slot,"TopGap"),1,top);
            var body=SortLayoutRect(slot,"Body");SortWeight(body,1,middle);
            SortWeight(SortLayoutRect(slot,"BottomGap"),1,bottom);return body;
        }

        private static void SortFill(RectTransform leaf,RectTransform parent)
        {
            if(leaf.parent!=parent)leaf.SetParent(parent,false);
            leaf.anchorMin=Vector2.zero;leaf.anchorMax=Vector2.one;leaf.offsetMin=leaf.offsetMax=Vector2.zero;
        }

        private static void BuildRosterSortLayout(RectTransform row,RectTransform label,RectTransform up,RectTransform down,RectTransform icon)
        {
            // Independent native rails retain the authored text/arrow overlap and responsive footprints.
            var text=SortRail(row,"LabelRail",icon?21:5,icon?47:67,icon?32:28);
            SortFill(label,text);
            var arrows=SortVerticalSlot(SortRail(row,"ArrowRail",69,25,6),14,72,14);
            SortFill(up,arrows);SortFill(down,arrows);
            if(icon)SortFill(icon,SortVerticalSlot(SortRail(row,"IconRail",45,130,825),16,68,16));
        }

        private static SortOverrideScope PlacePotionSortInteriors(BindingMap filter,bool awakening)
        {
            var scope=new SortOverrideScope();
            foreach(string slot in RosterSortSlots)
            {
                string key=awakening?slot=="stars"?"element":slot=="level"?"class":slot:slot;
                var label=filter.Require<GameText>("sort_"+key+"_label").rectTransform;
                var up=filter.Require<Image>("sort_"+key+"_up").rectTransform;
                var down=filter.Require<Image>("sort_"+key+"_down").rectTransform;
                var icon=RosterSortHasIcon(slot)?filter.Require<Image>("sort_"+key+"_icon").rectTransform:null;
                // Inherited source leaves were reparented only in the source. Instances only revert old layout overrides.
                foreach(var leaf in icon?new[]{label,up,down,icon}:new[]{label,up,down})
                {
                    scope.Leaves.Add(SortSourceId(leaf));
                    var serialized=new UnityEditor.SerializedObject(leaf);
                    foreach(string field in new[]{"m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta","m_Pivot"})
                    {
                        serialized.Update();
                        var property=serialized.FindProperty(field);
                        if(property.prefabOverride)UnityEditor.PrefabUtility.RevertPropertyOverride(property,UnityEditor.InteractionMode.AutomatedAction);
                    }
                }
                var row=filter.Require<GameButton>("sort_"+key).GetComponent<RectTransform>();
                var rail=(RectTransform)row.Find("ArrowRail");
                foreach(var item in new[]{("LeftGap",64f),("Slot",32f),("RightGap",4f)})
                {
                    var element=rail.Find(item.Item1).GetComponent<LayoutElement>();element.flexibleWidth=item.Item2;
                    NamePrefabs.RecordPrefabInstancePropertyModifications(element);
                    scope.Weights.Add(SortSourceId(element)+"|m_FlexibleWidth",item.Item2);
                }
                var column=rail.Find("Slot");
                foreach(var item in new[]{("TopGap",8f),("Body",84f),("BottomGap",8f)})
                {
                    var element=column.Find(item.Item1).GetComponent<LayoutElement>();element.flexibleHeight=item.Item2;
                    NamePrefabs.RecordPrefabInstancePropertyModifications(element);
                    scope.Weights.Add(SortSourceId(element)+"|m_FlexibleHeight",item.Item2);
                }
            }
            return scope;
        }

        private sealed class SortOverrideScope
        {
            internal readonly HashSet<string> Leaves=new HashSet<string>();
            internal readonly Dictionary<string,float> Weights=new Dictionary<string,float>();
        }
        private const string SortSourceGuid="35a816b11720e7641839f3379fefda41";
        private static string SortSourceId(UnityEngine.Object instance)
        {
            var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(instance);
            if(!source||!UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id)||guid!=SortSourceGuid)
                throw new InvalidOperationException("Unexpected sort source identity.");
            return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        private static readonly Regex SortDocumentStart=new Regex("(?=^---)",RegexOptions.Multiline);
        private static readonly Regex SortDocumentHeader=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        private static readonly Regex SortModification=new Regex(@"^    - target: \{fileID: (-?\d+), guid: ([a-f0-9]{32}), type: 3\}\r?\n      propertyPath: ([^\r\n]+)\r?\n      value: ?([^\r\n]*)\r?\n      objectReference: \{([^\r\n]*)\}\r?\n",RegexOptions.Multiline);
        private static readonly Regex SortLeafField=new Regex(@"^m_(AnchorMin|AnchorMax|AnchoredPosition|SizeDelta|Pivot)\.[xy]$");
        private static Dictionary<string,string> SortDocuments(string text,out string[] order)
        {
            var parts=SortDocumentStart.Split(text);
            if(!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z"))
                throw new InvalidOperationException("Invalid sort authoring YAML preamble.");
            var result=new Dictionary<string,string>{{"Header",parts[0]}};var ids=new List<string>{"Header"};
            foreach(var part in parts.Skip(1))
            {
                var header=SortDocumentHeader.Match(part);
                if(!header.Success||result.ContainsKey(header.Groups[2].Value))throw new InvalidOperationException("Invalid or duplicate sort authoring document.");
                result.Add(header.Groups[2].Value,part);ids.Add(header.Groups[2].Value);
            }
            order=ids.ToArray();return result;
        }
        private static bool SortAllowedModification(Match entry,SortOverrideScope scope)
        {
            if(entry.Groups[2].Value!=SortSourceGuid)return false;
            string id=entry.Groups[1].Value,field=entry.Groups[3].Value;
            return scope.Leaves.Contains(id)&&SortLeafField.IsMatch(field)||scope.Weights.ContainsKey(id+"|"+field);
        }
        private static void ValidateSortDocument(string old,string current,SortOverrideScope scope)
        {
            if(scope.Leaves.Count!=54||scope.Weights.Count!=90)throw new InvalidOperationException("Incomplete sort override scope.");
            string Strip(string text)=>SortModification.Replace(text,m=>SortAllowedModification(m,scope)?"":m.Value);
            if(Strip(old)!=Strip(current))throw new InvalidOperationException("Sort authoring changed a non-layout field in a potion instance.");
            var found=new HashSet<string>();
            foreach(Match entry in SortModification.Matches(current))
            {
                if(entry.Groups[2].Value!=SortSourceGuid)continue;
                string id=entry.Groups[1].Value,field=entry.Groups[3].Value,key=id+"|"+field;
                if(scope.Leaves.Contains(id)&&SortLeafField.IsMatch(field))throw new InvalidOperationException("Stale sort leaf layout override.");
                if(!scope.Weights.TryGetValue(key,out float expected))continue;
                if(!found.Add(key)||entry.Groups[5].Value!="fileID: 0"||
                    !float.TryParse(entry.Groups[4].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float value)||value!=expected)
                    throw new InvalidOperationException("Unexpected sort wrapper weight.");
            }
            if(found.Count!=90)throw new InvalidOperationException("Missing sort wrapper weights.");
        }
        private static byte[] MergeSortHome(byte[] original,byte[] generated,SortOverrideScope promotion,SortOverrideScope awakening)
        {
            var utf8=new UTF8Encoding(false,true);
            var before=SortDocuments(utf8.GetString(original),out var order);
            var after=SortDocuments(utf8.GetString(generated),out _);
            if(before.Count!=after.Count||before.Keys.Any(id=>!after.ContainsKey(id)))throw new InvalidOperationException("Sort authoring changed the Home document identity set.");
            var scopes=new Dictionary<string,SortOverrideScope>{{"2148206021125200207",promotion},{"3685281127623689699",awakening}};
            foreach(var item in scopes)
            {
                if(!SortDocumentHeader.Match(before[item.Key]).Groups[1].Value.Equals("1001")||!SortDocumentHeader.Match(after[item.Key]).Groups[1].Value.Equals("1001"))
                    throw new InvalidOperationException("Sort authoring target is not the declared prefab instance.");
                ValidateSortDocument(before[item.Key],after[item.Key],item.Value);
            }
            return utf8.GetBytes(string.Concat(order.Select(id=>scopes.ContainsKey(id)?after[id]:before[id])));
        }
    }
}
