using System.Text.RegularExpressions;
using System.Text;
using System.Security.Cryptography;
using System.Globalization;
using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private static void ApplyHeroRosterPresentation(List<(string Key, Object Target)> bindings)
        {
            T Find<T>(string key) where T : Object => (T)bindings.First(entry => entry.Key == key).Target;
            void Remove(Transform parent, string name)
            {
                var previous = parent.Find(global::AstralOath.Client.Core.NodeLabel.Path(name));
                if (previous) Object.DestroyImmediate(previous.gameObject);
            }

            var detail = Find<RectTransform>("rosterDetail");
            Remove(Find<RectTransform>("rosterShading"), "Summary shadow");
            var header = Find<RectTransform>("rosterHeaderComposition");
            var controls = (RectTransform)header.Find(global::AstralOath.Client.Core.NodeLabel.Path("Roster controls"));
            bindings.RemoveAll(entry => entry.Key == "gearSets" || entry.Key.StartsWith("heroSet")
                || entry.Key == "heroIdentityShade" || entry.Key == "rosterTools" || entry.Key == "rosterFilterButton"
                || entry.Key == "rosterSearchButton" || entry.Key == "rosterSearchCaption" || entry.Key == "rosterSortCaption" || entry.Key == "search"
                || entry.Key == "searchHint" || entry.Key == "rosterPowerIcon");
            foreach (var name in new[] { "No set icon", "No equipment set", "Active equipment sets", "Hero identity shade" })
                Remove(detail, name);
            foreach (var name in new[] { "Search heroes", "Sorting icon", "Sort caption", "Open search", "Filter roster" })
                Remove(controls, name);
            Remove(header, "Roster tools");

            // unit_detail.csb left_equipment(74,0)/n_dim, in 1280x720 source coordinates.
            Image Shadow(string name, string sprite, Vector2 center, Vector2 size, float angle)
            {
                var image = Picture(detail,name,RosterArt("SourceShadows/"+sprite),0,0,0,0);
                var rect = image.rectTransform;
                rect.anchorMin = rect.anchorMax = Vector2.zero;
                rect.pivot = new Vector2(.5f,.5f);
                rect.sizeDelta = size * HomeDesignScale;
                rect.anchoredPosition = center * HomeDesignScale;
                rect.localEulerAngles = new Vector3(0,0,angle);
                // These local copies include source node opacity in their linear black coverage.
                image.color = Color.white;
                rect.SetAsFirstSibling();
                return image;
            }
            Remove(detail,"Hero summary glow");
            Shadow("Hero summary glow","_grow",new Vector2(154,399),new Vector2(164*3.19f,167*7),0);
            // Cocos positive rotations are clockwise; Unity's Z rotation is counterclockwise.
            var shade = Shadow("Hero identity shade","_grow_s",new Vector2(154,361.998f),new Vector2(20*38.8f,113*5),90);
            bindings.Add(("heroIdentityShade", shade));

            var readingInk = Resources.Load<Material>(global::AstralOath.Client.Common.SourceAssetKey.LabelFor("AstralOathPlayerNameShadow"));
            Remove(detail, "Attribute contrast");
            foreach (var entry in bindings.Where(item => item.Key.StartsWith("detailStat")))
            {
                var stat = (GameText)entry.Target;
                stat.fontSharedMaterial = readingInk;
                stat.color = new Color32(219, 227, 238, 255);
            }
            var inspect = detail.Find(global::AstralOath.Client.Core.NodeLabel.Path("Inspect equipment")).GetComponent<Image>();
            inspect.type = Image.Type.Sliced;
            inspect.preserveAspect = false;

            var sets = Area(detail, "Active equipment sets", .072f, .855f, .215f, .113f);
            for (int i = 0; i < 3; ++i)
            {
                float row = i / 3f;
                var icon = Picture(sets, "Set icon " + i, RosterArt("cm_icon_etcbp"), 0, row + .025f, .074f, .265f, true);
                icon.color = RosterMuted;
                var label = Text(sets, "Set name " + i, InventoryPrefix + "roster_no_set", 23, .105f, row, .89f, .32f, RosterMuted);
                bindings.Add(("heroSetIcon" + i, icon));
                bindings.Add(("heroSetLabel" + i, label));
            }

            var searchButton = Button(Area(controls, "Open search", .738f, .102f, .084f, .76f), CommonArt("_btn_small_black"), Color.white);
            PressSmallBlack(searchButton);
            Picture((RectTransform)searchButton.transform, "Search icon", Art("cm_icon_etczoomer"), .065f, .18f, .23f, .64f, true);
            var searchCaption = Text((RectTransform)searchButton.transform, "Caption", InventoryPrefix + "roster_search", 24, .29f, .03f, .65f, .94f,
                alignment: TextAlignmentOptions.Center);
            searchCaption.richText = false;
            var filter = Button(Area(controls, "Filter roster", .826f, .102f, .088f, .76f), CommonArt("_btn_small_black"), Color.white);
            PressSmallBlack(filter);
            Picture((RectTransform)filter.transform, "Filter icon", Art("_sorting2"), .06f, .18f, .22f, .64f, true);
            var caption = Text((RectTransform)filter.transform, "Sort caption", InventoryPrefix + "roster_sort_level", 24,
                .29f, .03f, .66f, .94f, alignment: TextAlignmentOptions.Center);
            var power=Picture((RectTransform)filter.transform,"SortPowerIcon",FilterSprite("FilterCombat"),.78f,.15f,.18f,.70f,true);
            power.enabled=false;
            bindings.Add(("rosterSortCaption", caption));
            bindings.Add(("rosterPowerIcon",power));
            bindings.Add(("rosterSearchButton", searchButton));
            bindings.Add(("rosterSearchCaption", searchCaption));
            bindings.Add(("rosterFilterButton", filter));

            var tools = Area(header, "Roster tools", 0, 0, 1, 1);
            var popup = new List<(string Key, Object Target)>();
            var search = NestedHeroSearch(tools, false);
            popup.Add(("searchPanel",search.gameObject));
            popup.Add(("searchPanelDismiss",search.Require<GameButton>("dismiss")));
            popup.Add(("clear",search.Require<GameButton>("clear")));
            popup.Add(("submit",search.Require<GameButton>("submit")));
            bindings.Add(("search",search.Require<TMP_InputField>("input")));
            bindings.Add(("searchHint",search.Require<GameText>("hint")));
            var sharedFilter = NestedRosterFilter(tools, true);
            popup.Add(("filters", sharedFilter.gameObject));
            popup.Add(("filtersDismiss", sharedFilter.Require<GameButton>("close")));
            Bind(tools, popup.ToArray());
            bindings.Add(("rosterTools", tools.GetComponent<BindingMap>()));
        }

        private const string PageLayoutGuid="a81aa029ea85419bb39237607dcb8cd8";
        private const string PageRailGuid="e9144bf750c24dab8ffea4a615be4d23";
        private static RosterPageLayout[] ConfigureRosterPage(BindingMap map)
        {
            var modes=new[]{RosterPageLayout.Section.Composition,RosterPageLayout.Section.Detail,RosterPageLayout.Section.Header};
            var keys=new[]{"rosterComposition","rosterDetail","rosterHeaderComposition"};var result=new RosterPageLayout[3];
            for(int i=0;i<3;i++)
            {
                var node=map.Require<RectTransform>(keys[i]);result[i]=node.GetComponent<RosterPageLayout>()??node.gameObject.AddComponent<RosterPageLayout>();result[i].Configure(map,modes[i]);
            }
            var images=Enumerable.Range(0,6).Select(i=>map.Require<Image>("detailStar"+i)).ToArray();
            var rail=images[0].transform.parent.GetComponent<RosterStarRail>()??images[0].transform.parent.gameObject.AddComponent<RosterStarRail>();rail.Configure(images);
            return result;
        }
        // Full authoring calls this after the complete root BindingMap has been bound.
        private static void AuthorRosterPage(BindingMap map)
        {
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();
            var state=(root.anchorMin,root.anchorMax,root.pivot,root.sizeDelta,root.anchoredPosition3D,root.localScale,root.localRotation);
            bool roster=map.Require<GameObject>("roster").activeSelf;bool bag=map.Require<GameObject>("bag").activeSelf;GameObject reference=null;
            try
            {
                if(root.rect.width<=0||root.rect.height<=0){reference=new GameObject("RosterReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);root.SetParent(reference.transform,false);}
                map.Require<GameObject>("roster").SetActive(true);map.Require<GameObject>("bag").SetActive(false);
                var layouts=ConfigureRosterPage(map);
                LayoutRebuilder.ForceRebuildLayoutImmediate(map.Require<RectTransform>("rosterComposition"));LayoutRebuilder.ForceRebuildLayoutImmediate(map.Require<RectTransform>("rosterHeaderComposition"));
                var fixedRects=layouts[1].FixedRects();
                for(int i=0;i<fixedRects.Length;i++)
                {
                    var target=fixedRects[i];var actual=target.parent as RectTransform;Vector2 expected=i<6?new Vector2(184.5f,205.5f):new Vector2(90,90);
                    if(!actual||actual.rect.size!=expected)throw new InvalidOperationException("Roster fixed marker requires its proved actual parent: "+target.name);
                    Vector2 size=target.rect.size;Vector2 position=actual.InverseTransformPoint(target.position);
                    target.anchorMin=target.anchorMax=Vector2.one*.5f;target.sizeDelta=size;target.anchoredPosition=position-actual.rect.center;
                }
            }
            finally
            {
                map.Require<GameObject>("roster").SetActive(roster);map.Require<GameObject>("bag").SetActive(bag);
                if(reference){root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.sizeDelta=state.Item4;root.anchoredPosition3D=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(reference);}
            }
        }
        public static void GenerateRosterPageAnchors()
        {
            string[] paths={HeroInventoryPrefabPath,HeroInventoryPrefabPath+".meta"};var original=paths.Select(System.IO.File.ReadAllBytes).ToArray();
            string text=new UTF8Encoding(false,true).GetString(original[0]);var docs=SortDocuments(text,out _);
            if(docs.ContainsKey("9217422721735357730"))
            {
                var asset=Load<GameObject>(HeroInventoryPrefabPath).GetComponent<BindingMap>();var all=asset.GetComponentsInChildren<RosterPageLayout>(true);
                if(all.Length==3&&asset.Require<Image>("detailStar0").transform.parent.GetComponent<RosterStarRail>()&&all.SelectMany(c=>c.OwnedRects()).Distinct().All(r=>StandardPageAnchor(r.anchorMin)&&StandardPageAnchor(r.anchorMax)))return;
                throw new InvalidOperationException("Roster page migration is partial.");
            }
            GameObject reference=null;var edits=new Dictionary<string,Vector2[]>();var added=new List<(string Id,string Go,string Body)>();
            try
            {
                reference=new GameObject("RosterReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
                var clone=(GameObject)NamePrefabs.InstantiatePrefab(Load<GameObject>(HeroInventoryPrefabPath),reference.transform);var map=clone.GetComponent<BindingMap>();
                AuthorRosterPage(map);var layouts=clone.GetComponentsInChildren<RosterPageLayout>(true).OrderBy(c=>(int)new UnityEditor.SerializedObject(c).FindProperty("section").enumValueIndex).ToArray();
                if(layouts.Length!=3)throw new InvalidOperationException("Roster stage ownership changed.");
                foreach(var rect in layouts.SelectMany(c=>c.OwnedRects()))edits.Add(PageSourceId(rect),new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
                string[] ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
                if(ids.Length!=117||PageHash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!="248c727c7aebbcede13f7853a4b1994db485b4e39c03866c4ea9ef2acbfa9df6")throw new InvalidOperationException("Roster117 source identity changed.");
                if(PageHash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!="847c211fba6e4c3f144fe2bc6fd519d4b7cf14be6ab2299034115e8bea7bd89a")throw new InvalidOperationException("Roster original117 document bytes changed.");
                string mapId=PageSourceId(map);
                for(int i=0;i<3;i++)added.Add(((9217422721735357730L+i).ToString(CultureInfo.InvariantCulture),PageSourceId(layouts[i].gameObject),"  bindings: {fileID: "+mapId+"}\n  section: "+i+"\n"));
                var rail=map.Require<Image>("detailStar0").transform.parent.GetComponent<RosterStarRail>();
                added.Add(("9217422721735357733",PageSourceId(rail.gameObject),"  stars:\n"+string.Concat(Enumerable.Range(0,6).Select(i=>"  - {fileID: "+PageSourceId(map.Require<Image>("detailStar"+i))+"}\n"))));
            }
            finally{if(reference)Object.DestroyImmediate(reference);}
            byte[] merged=MergeRosterPage(original[0],edits,added);
            try
            {
                System.IO.File.WriteAllBytes(paths[0],merged);UnityEditor.AssetDatabase.ImportAsset(paths[0],UnityEditor.ImportAssetOptions.ForceSynchronousImport);
                if(!merged.SequenceEqual(System.IO.File.ReadAllBytes(paths[0]))||!original[1].SequenceEqual(System.IO.File.ReadAllBytes(paths[1])))throw new InvalidOperationException("Roster page import changed narrow bytes/meta.");
            }
            catch
            {
                for(int i=0;i<2;i++)if(!original[i].SequenceEqual(System.IO.File.ReadAllBytes(paths[i])))System.IO.File.WriteAllBytes(paths[i],original[i]);
                try{UnityEditor.AssetDatabase.ImportAsset(paths[0],UnityEditor.ImportAssetOptions.ForceSynchronousImport);}
                finally{for(int i=0;i<2;i++)if(!original[i].SequenceEqual(System.IO.File.ReadAllBytes(paths[i])))System.IO.File.WriteAllBytes(paths[i],original[i]);}
                throw;
            }
        }
        private static byte[] MergeRosterPage(byte[] original,Dictionary<string,Vector2[]> edits,List<(string Id,string Go,string Body)> added)
        {
            var utf8=new UTF8Encoding(false,true);string text=utf8.GetString(original),nl=text.Contains("\r\n")?"\r\n":"\n";var docs=SortDocuments(text,out var order);
            if(edits.Count!=117||added.Count!=4||added.Any(c=>docs.ContainsKey(c.Id)))throw new InvalidOperationException("Roster narrow scope changed.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            foreach(var item in edits)
            {
                if(!docs.TryGetValue(item.Key,out string doc)||!SortDocumentHeader.Match(doc).Groups[1].Value.Equals("224")||Regex.Matches(doc,fields).Count!=4)throw new InvalidOperationException("Roster original Rect schema changed.");
                docs[item.Key]=Regex.Replace(doc,fields,m=>{string key=m.Groups["field"].Value;Vector2 value=item.Value[key=="AnchorMin"?0:key=="AnchorMax"?1:key=="AnchoredPosition"?2:3];return "  m_"+key+": {x: "+value.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+value.y.ToString("R",CultureInfo.InvariantCulture)+"}";});
            }
            var extra=new StringBuilder();
            foreach(var component in added)
            {
                if(!docs.TryGetValue(component.Go,out string go)||!SortDocumentHeader.Match(go).Groups[1].Value.Equals("1")||Regex.Matches(go,@"(?m)^  m_Layer:").Count!=1)throw new InvalidOperationException("Roster stage GameObject identity changed.");
                docs[component.Go]=Regex.Replace(go,@"(?m)^  m_Layer:","  - component: {fileID: "+component.Id+"}"+nl+"  m_Layer:");
                string guid=component.Id=="9217422721735357733"?PageRailGuid:PageLayoutGuid;
                extra.Append(string.Join(nl,new[]{"--- !u!114 &"+component.Id,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+component.Go+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+guid+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  m_Padding:","    m_Left: 0","    m_Right: 0","    m_Top: 0","    m_Bottom: 0","  m_ChildAlignment: 0",""}));extra.Append(component.Body.Replace("\n",nl));
            }
            return utf8.GetBytes(string.Concat(order.Select(id=>docs[id]))+extra);
        }
        private static string PageSourceId(Object value)
        {
            var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(!source)source=value;
            if(!UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id)||guid!="5df659e978850ac4abd5aaa2b21c121a")throw new InvalidOperationException("Roster role escaped original HeroInventory source.");
            return id.ToString(CultureInfo.InvariantCulture);
        }
        private static bool StandardPageAnchor(Vector2 value)=>(value.x==0||value.x==.5f||value.x==1)&&(value.y==0||value.y==.5f||value.y==1);
        private static string PageHash(byte[] bytes){using var hash=SHA256.Create();return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
