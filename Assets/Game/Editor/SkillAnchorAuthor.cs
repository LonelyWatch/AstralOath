using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class SkillAnchorAuthor
    {
        const string Common="Assets/Game/Common/Res/Prefab/",Home="Assets/Game/Modules/Home/Res/Prefab/";
        const string Skill=Common+"HeroSkillButton.prefab",Round=Common+"RoundActionButton.prefab",Badge=Common+"NotificationBadge.prefab",Slot=Common+"EquipmentSlot.prefab",Card=Home+"ArtifactInventoryCard.prefab",Info=Home+"HeroInformation.prefab",Hero=Home+"HeroInventory.prefab";
        const string ButtonScript="09c9a02b3fcf402ab3f412252391550c",StageScript="fcc51c82f19640308bbd101ff054b3b0",BadgeScript="a013744537ee4890a32793f7538a4842";
        static readonly string[] Assets={Badge,Skill,Round,Slot,Card,Info,Hero};
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        static readonly Regex Mod=new Regex(@"^    - target: \{fileID: (-?\d+), guid: ([a-f0-9]{32}), type: 3\}\r?\n      propertyPath: ([^\r\n]+)\r?\n      value: ?([^\r\n]*)\r?\n      objectReference: \{([^\r\n]*)\}\r?\n",RegexOptions.Multiline);
        static readonly Regex Geometry=new Regex(@"^m_(AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.[xy]$");
        static readonly Regex Ref=new Regex(@"\{fileID: (-?\d+)\}");
        static readonly BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        sealed class Plan
        {
            public Dictionary<string,SkillButtonLayout.Style> Buttons=new Dictionary<string,SkillButtonLayout.Style>();
            public Dictionary<string,OwnedBadgeLayout.Placement> Badges=new Dictionary<string,OwnedBadgeLayout.Placement>();
            public HashSet<string> Fixed=new HashSet<string>(),Refs=new HashSet<string>(),Rects=new HashSet<string>(),Instances=new HashSet<string>(),ComponentGos=new HashSet<string>();
            public int Roles;
        }
        [Serializable] sealed class RawPacket
        {
            public string asset,guid;
            public string[] refs,rects,instances,componentGos,configs;
        }
        static string GuidOf(string path)=>NameAssetDb.AssetPathToGUID(path);
        static string PathOf(Transform node,Transform root){var names=new Stack<string>();for(var t=node;t!=root;t=t.parent)names.Push(t.name);return string.Join("/",names);}
        static RectTransform At(GameObject root,string path)=>string.IsNullOrEmpty(path)?(RectTransform)root.transform:root.transform.Find(path) as RectTransform;
        static string SourceGuid(Object value){var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(source)value=source;return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long _)?guid:"";}
        static string LocalId(Object value){if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string _,out long id))throw new InvalidOperationException("Missing persistent author identity: "+value.name);return id.ToString(CultureInfo.InvariantCulture);}
        static IEnumerable<string> SourceRefs(Object value)
        {
            var seen=new HashSet<string>();while(value)
            {
                if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)){string key=guid+":"+id.ToString(CultureInfo.InvariantCulture);if(!seen.Add(key))yield break;yield return key;}
                value=NamePrefabs.GetCorrespondingObjectFromSource(value);
            }
        }
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static GameObject Load(string path)=>NameAssetDb.LoadAssetAtPath<GameObject>(path);
        static bool IsMap(Transform node,string source)=>node&&node.GetComponent<BindingMap>()&&SourceGuid(node.gameObject)==GuidOf(source);

        public static void ConfigureBadge(BindingMap map,OwnedBadgeLayout.Placement placement=OwnedBadgeLayout.Placement.None)
        {
            map.Require<RectTransform>("sourceGroup");map.Require<AuthoredHeightLayout>("scaleLayout");
            var layout=map.GetComponent<OwnedBadgeLayout>()??map.gameObject.AddComponent<OwnedBadgeLayout>();layout.Configure(placement);Record(layout);Record((RectTransform)map.transform);
        }
        public static void ConfigureButton(BindingMap map,SkillButtonLayout.Style style)
        {
            var layout=map.GetComponent<SkillButtonLayout>()??map.gameObject.AddComponent<SkillButtonLayout>();layout.Configure(map,style);Record(layout);
            foreach(var r in layout.Rects())Record(r);
            if((int)style<4)ConfigureBadge(map.Require<BindingMap>("enhancement"),OwnedBadgeLayout.Placement.Skill);
        }
        // These are narrow full-authoring hooks, after the existing BindingMap has bound.
        public static void ConfigureSkill(BindingMap map)=>WithButtonReference(map,80,()=>ConfigureButton(map,SkillButtonLayout.Style.Skill));
        public static void ConfigureRound(BindingMap map)=>WithButtonReference(map,100,()=>ConfigureButton(map,SkillButtonLayout.Style.Round));
        public static void ConfigureSlot(BindingMap map)=>ConfigureBadge(map.Require<BindingMap>("badge"),OwnedBadgeLayout.Placement.Equipment);
        public static void ConfigureCard(BindingMap map)=>ConfigureBadge(map.Require<BindingMap>("artifactCardBadge"),OwnedBadgeLayout.Placement.ArtifactCard);
        public static void ConfigureInformation(BindingMap map)
        {
            if(!map.transform.Find("Information/Skill0"))return;
            for(int i=0;i<3;i++){var rect=map.Require<GameButton>("skill"+i).transform as RectTransform;ConfigureButton(rect.GetComponent<BindingMap>(),SkillButtonLayout.Style.Skill);Center(rect);}
        }
        public static void ConfigureHero(BindingMap map)
        {
            var root=map.gameObject;var plan=Capture(root,Hero,Array.Empty<byte>(),false);WithHeroReference(root,()=>Author(root,Hero,plan));
        }
        static void WithButtonReference(BindingMap map,float reference,Action action)
        {
            var r=(RectTransform)map.transform;var state=(r.anchorMin,r.anchorMax,r.sizeDelta,r.anchoredPosition);
            bool unresolved=r.rect.width<=0||r.rect.height<=0;
            try{if(unresolved){r.anchorMin=r.anchorMax=Vector2.one*.5f;r.sizeDelta=Vector2.one*reference;}action();}
            finally{if(unresolved){r.anchorMin=state.Item1;r.anchorMax=state.Item2;r.sizeDelta=state.Item3;r.anchoredPosition=state.Item4;}}
        }
        static void Center(RectTransform rect)
        {
            var parent=rect.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0)throw new InvalidOperationException("Authored center requires a real resolved parent: "+rect.name);
            Vector2 position=parent.InverseTransformPoint(rect.position),size=rect.rect.size;rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=size;rect.anchoredPosition=position-parent.rect.center;Record(rect);
        }
        static void Record(Object value){if(NamePrefabs.IsPartOfPrefabInstance(value))NamePrefabs.RecordPrefabInstancePropertyModifications(value);}
        static OwnedBadgeLayout.Placement BadgeRole(RectTransform rect,string path)
        {
            if(IsMap(rect.parent,Skill))return OwnedBadgeLayout.Placement.Skill;
            if(IsMap(rect.parent,Slot))
            {
                bool artifact=rect.parent.name==NodeLabel.Format("Empty artifact slot");
                if(path.Contains("HeroEquipmentSlots/"))return artifact?OwnedBadgeLayout.Placement.RosterArtifact:OwnedBadgeLayout.Placement.RosterEquipment;
                return artifact&&path.StartsWith("Bag/",StringComparison.Ordinal)?OwnedBadgeLayout.Placement.BagArtifact:OwnedBadgeLayout.Placement.Equipment;
            }
            if(IsMap(rect.parent,Card))return OwnedBadgeLayout.Placement.ArtifactCard;
            if(path=="ArtifactBaBrowse56C7/ArtifactDetail/ArtifactIllustration/NotificationBadge")return OwnedBadgeLayout.Placement.ArtifactDetail;
            if(path.EndsWith("/CardProportions/NotificationBadge",StringComparison.Ordinal))return OwnedBadgeLayout.Placement.ArtifactArt;
            throw new InvalidOperationException("Unknown original badge surface: "+path);
        }
        static Plan Capture(GameObject root,string path,byte[] bytes,bool strict)
        {
            var plan=new Plan();var docs=strict?Documents(bytes,out _):new Dictionary<string,string>();string own=GuidOf(path);
            var buttonGuids=new HashSet<string>{GuidOf(Skill),GuidOf(Round)};var instanceGuids=new HashSet<string>{GuidOf(Skill),GuidOf(Round),GuidOf(Slot),GuidOf(Card)};
            foreach(var map in root.GetComponentsInChildren<BindingMap>(true))
            {
                string guid=SourceGuid(map.gameObject),route=PathOf(map.transform,root.transform);
                if(buttonGuids.Contains(guid))
                {
                    bool skill=guid==GuidOf(Skill);SkillButtonLayout.Style style;
                    if(skill)style=path==Hero?route.StartsWith("PotionHeroSelection/",StringComparison.Ordinal)?SkillButtonLayout.Style.PotionSkill:route.StartsWith("HeroGrowth/",StringComparison.Ordinal)?SkillButtonLayout.Style.UpgradeSkill:SkillButtonLayout.Style.RosterSkill:SkillButtonLayout.Style.Skill;
                    else style=path==Hero?route.EndsWith("/OpenImprint",StringComparison.Ordinal)?SkillButtonLayout.Style.Imprint:route.Contains("HeroGrowthOverview/")?SkillButtonLayout.Style.Round:SkillButtonLayout.Style.Equipment:SkillButtonLayout.Style.Round;
                    plan.Buttons.Add(route,style);
                    if(path==Info||path==Hero&&style==SkillButtonLayout.Style.UpgradeSkill)plan.Fixed.Add(route);
                    Target(map.Require<Image>("icon").rectTransform);Target(skill?map.Require<Image>("soul").rectTransform:map.Require<GameText>("caption").rectTransform);
                    var rect=(RectTransform)map.transform;if(!Standard(rect.anchorMin)||!Standard(rect.anchorMax))Target(rect);
                    if(strict&&route==""&&(path==Skill||path==Round))plan.ComponentGos.Add(LocalId(map.gameObject));
                }
                if(guid==GuidOf(Badge))
                {
                    var rect=(RectTransform)map.transform;
                    bool known=IsMap(rect.parent,Skill)||IsMap(rect.parent,Slot)||IsMap(rect.parent,Card)||route=="ArtifactBaBrowse56C7/ArtifactDetail/ArtifactIllustration/NotificationBadge"||route.EndsWith("/CardProportions/NotificationBadge",StringComparison.Ordinal);
                    if(!Standard(rect.anchorMin)||!Standard(rect.anchorMax)||!strict&&known){plan.Badges.Add(route,BadgeRole(rect,route));Target(rect);}
                }
            }
            if(strict&&path==Badge)plan.ComponentGos.Add(LocalId(root));
            if(path==Hero)foreach(string p in new[]{"HeroRoster/HeroComposition/SelectedHeroDetail","HeroRoster/HeroComposition/SelectedHeroDetail/HeroGrowthOverview/HeroSkillsReference","PotionHeroSelection/Panel/Hero"})
            {var parent=root.transform.Find(p);if(!parent)throw new InvalidOperationException("Original skill stage missing: "+p);if(strict)plan.ComponentGos.Add(LocalId(parent.gameObject));}
            foreach(var pair in docs.Where(x=>Header.Match(x.Value).Groups[1].Value=="1001"))
            {
                var m=Regex.Match(pair.Value,@"(?m)^  m_SourcePrefab: \{fileID: -?\d+, guid: ([a-f0-9]{32}), type: 3\}");
                if(m.Success&&(instanceGuids.Contains(m.Groups[1].Value)||m.Groups[1].Value==GuidOf(Badge)&&Mod.Matches(pair.Value).Cast<Match>().Any(e=>e.Groups[1].Value=="594511391337610330"&&e.Groups[3].Value.StartsWith("m_Anchor",StringComparison.Ordinal)&&float.TryParse(e.Groups[4].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float n)&&n!=0&&n!=.5f&&n!=1)))plan.Instances.Add(pair.Key);
            }
            return plan;
            void Target(RectTransform rect)
            {
                plan.Roles++;if(strict)foreach(string key in SourceRefs(rect)){plan.Refs.Add(key);if(key.StartsWith(own+":",StringComparison.Ordinal)){string id=key.Substring(own.Length+1);if(docs.ContainsKey(id)&&Header.Match(docs[id]).Groups[1].Value=="224"&&!Header.Match(docs[id]).Groups[3].Success)plan.Rects.Add(id);}}
            }
        }
        static void Author(GameObject root,string path,Plan plan)
        {
            var active=root.GetComponentsInChildren<Transform>(true).ToDictionary(t=>t.gameObject,t=>t.gameObject.activeSelf);
            try{AuthorContents(root,path,plan);}finally{foreach(var pair in active)if(pair.Key)pair.Key.SetActive(pair.Value);}
        }
        static void AuthorContents(GameObject root,string path,Plan plan)
        {
            foreach(var p in plan.Buttons)
            {
                var map=At(root,p.Key).GetComponent<BindingMap>();Activate(map.transform,root.transform);
                if(p.Key==""&&(path==Skill||path==Round))WithButtonReference(map,path==Skill?80:100,()=>ConfigureButton(map,p.Value));else ConfigureButton(map,p.Value);
            }
            foreach(var p in plan.Badges){var node=At(root,p.Key);Activate(node,root.transform);LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform);Canvas.ForceUpdateCanvases();ConfigureBadge(node.GetComponent<BindingMap>(),p.Value);}
            if(path==Badge)ConfigureBadge(root.GetComponent<BindingMap>());
            if(path==Hero)
            {
                var map=root.GetComponent<BindingMap>();
                var skills=Enumerable.Range(0,3).Select(i=>map.Require<GameButton>("heroGrowthSkill"+i)).ToArray();
                Stage(skills[0].transform.parent,SkillStageLayout.Stage.RosterSkills,skills);
                var potion=Enumerable.Range(0,3).Select(i=>root.transform.Find("PotionHeroSelection/Panel/Hero/Skill"+i).GetComponent<GameButton>()).ToArray();Stage(potion[0].transform.parent,SkillStageLayout.Stage.PotionSkills,potion);
                var detail=map.Require<RectTransform>("rosterDetail");
                var equipment=new[]{"roster_manage_equipment","roster_auto_equip","roster_remove_all"}.Select(n=>detail.Find(NodeLabel.Path(n)).GetComponent<GameButton>());
                var overview=new[]{"skill","level","imprint","awakening"}.Select(n=>map.Require<GameButton>("growthOpen"+n));Stage(detail,SkillStageLayout.Stage.Detail,equipment.Concat(overview).ToArray());
            }
            foreach(string p in plan.Fixed)Center(At(root,p));
            foreach(var layout in root.GetComponentsInChildren<SkillButtonLayout>(true)){layout.SetLayoutHorizontal();foreach(var rect in layout.Rects())Record(rect);}
            foreach(var layout in root.GetComponentsInChildren<SkillStageLayout>(true)){layout.SetLayoutHorizontal();Record(layout);}
            foreach(var layout in root.GetComponentsInChildren<OwnedBadgeLayout>(true)){layout.SetLayoutHorizontal();Record(layout);Record((RectTransform)layout.transform);}
        }
        static void Stage(Transform parent,SkillStageLayout.Stage kind,GameButton[] buttons)
        {var layout=parent.GetComponent<SkillStageLayout>()??parent.gameObject.AddComponent<SkillStageLayout>();if(!layout)throw new InvalidOperationException("Could not attach the independent skill-stage controller: "+parent.name);layout.Configure(kind,buttons);Record(layout);foreach(var b in buttons)Record((RectTransform)b.transform);}
        static void Activate(Transform node,Transform root){for(var t=node;t;t=t.parent){t.gameObject.SetActive(true);if(t==root)break;}}
        static void WithHeroReference(GameObject root,Action author)
        {
            var rect=(RectTransform)root.transform;var parent=rect.parent;int sibling=rect.GetSiblingIndex();var state=(rect.anchorMin,rect.anchorMax,rect.pivot,rect.anchoredPosition3D,rect.sizeDelta,rect.localScale,rect.localRotation);
            var reference=new GameObject("SkillReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            if(root.scene.IsValid()&&reference.scene!=root.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.scene);
            try
            {
                rect.SetParent(reference.transform,false);var view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[]{root});Call(view,"FitInventoryLayout",true);Call(view,"FitEquipmentLayout");LayoutRebuilder.ForceRebuildLayoutImmediate(rect);Canvas.ForceUpdateCanvases();author();
            }
            finally
            {
                rect.SetParent(parent,false);rect.SetSiblingIndex(sibling);rect.anchorMin=state.Item1;rect.anchorMax=state.Item2;rect.pivot=state.Item3;rect.anchoredPosition3D=state.Item4;rect.sizeDelta=state.Item5;rect.localScale=state.Item6;rect.localRotation=state.Item7;Object.DestroyImmediate(reference);
            }
        }

        public static void Generate()
        {
            if(Load(Skill).GetComponent<SkillButtonLayout>()&&Load(Round).GetComponent<SkillButtonLayout>()&&Load(Badge).GetComponent<OwnedBadgeLayout>()&&Load(Hero).GetComponentsInChildren<SkillStageLayout>(true).Length==3)
            {
                foreach(string p in Assets)foreach(var map in Load(p).GetComponentsInChildren<BindingMap>(true))
                {
                    string family=SourceGuid(map.gameObject);if(family!=GuidOf(Skill)&&family!=GuidOf(Round)&&family!=GuidOf(Badge))continue;
                    var r=(RectTransform)map.transform;if(!Standard(r.anchorMin)||!Standard(r.anchorMax))throw new InvalidOperationException("Partially migrated shared button/badge root: "+p+"/"+map.name);
                    if(family!=GuidOf(Badge))foreach(var child in map.GetComponent<SkillButtonLayout>().Rects())if(!Standard(child.anchorMin)||!Standard(child.anchorMax))throw new InvalidOperationException("Partially migrated button member.");
                }
                return;
            }
            var originals=Assets.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>AssetNamePaths.ResolveAsset(p),p=>File.ReadAllBytes(AssetNamePaths.ResolveAsset(p)));var plans=new Dictionary<string,Plan>();
            foreach(string p in Assets)plans.Add(p,Capture(Load(p),p,originals[AssetNamePaths.ResolveAsset(p)],true));
            if(plans.Sum(x=>x.Value.Roles)!=108||plans.Sum(x=>x.Value.Badges.Count)!=47||plans.Sum(x=>x.Value.Buttons.Count)!=21||plans.Sum(x=>x.Value.Fixed.Count)!=6)throw new InvalidOperationException("Original108 target/47badge/21button/6fixed roles changed; stop narrow authoring.");
            var configs=new HashSet<string>();var committed=new Dictionary<string,byte[]>();
            try
            {
                foreach(string p in Assets)
                {
                    var root=NamePrefabs.LoadPrefabContents(p);
                    try
                    {
                        if(p==Hero)WithHeroReference(root,()=>Author(root,p,plans[p]));else Author(root,p,plans[p]);
                        if(!NamePrefabs.SaveAsPrefabAsset(root,p))throw new IOException(p);
                    }
                    finally{if(root)NamePrefabs.UnloadPrefabContents(root);}
                    CaptureConfigRefs(Load(p),plans[p],configs);
                    string resolved=AssetNamePaths.ResolveAsset(p);byte[] candidate=File.ReadAllBytes(resolved);
                    CaptureCandidate(p,originals[resolved],originals[resolved+".meta"],candidate,plans[p],configs);
                    byte[] merged=Merge(originals[resolved],candidate,plans[p],configs,GuidOf(p));File.WriteAllBytes(resolved,merged);
                    NameAssetDb.ImportAsset(p,ImportAssetOptions.ForceSynchronousImport);
                    if(!merged.SequenceEqual(File.ReadAllBytes(resolved)))throw new InvalidOperationException("Skill narrow import changed original bytes: "+p);
                    committed.Add(resolved,merged);
                    foreach(var meta in originals.Where(x=>x.Key.EndsWith(".meta",StringComparison.Ordinal)))if(!meta.Value.SequenceEqual(File.ReadAllBytes(meta.Key)))throw new InvalidOperationException("Skill generation changed meta: "+meta.Key);
                }
                foreach(var entry in committed)if(!entry.Value.SequenceEqual(File.ReadAllBytes(entry.Key)))throw new InvalidOperationException("Later import changed an earlier skill candidate: "+entry.Key);
            }
            catch
            {
                foreach(var entry in originals)if(!entry.Value.SequenceEqual(File.ReadAllBytes(entry.Key)))File.WriteAllBytes(entry.Key,entry.Value);
                try{foreach(string p in Assets)NameAssetDb.ImportAsset(p,ImportAssetOptions.ForceSynchronousImport);}
                finally{foreach(var entry in originals)if(!entry.Value.SequenceEqual(File.ReadAllBytes(entry.Key)))File.WriteAllBytes(entry.Key,entry.Value);}
                throw;
            }
        }
        static void CaptureConfigRefs(GameObject saved,Plan plan,HashSet<string> configs)
        {
            foreach(string path in plan.Buttons.Keys)
            {
                var component=At(saved,path).GetComponent<SkillButtonLayout>();if(!component)throw new InvalidOperationException("Configured original button owner is missing: "+path);
                Add(component,"style");
            }
            foreach(string path in plan.Badges.Keys)
            {
                var component=At(saved,path).GetComponent<OwnedBadgeLayout>();if(!component)throw new InvalidOperationException("Configured original badge owner is missing: "+path);
                Add(component,"placement");
            }
            void Add(Component component,string field)
            {
                foreach(string key in SourceRefs(component))configs.Add(key+"|"+field);
                // An inherited component can be addressed through an intermediate
                // prefab's virtual source ID rather than the original badge ID.
                var instance=PrefabUtility.GetOutermostPrefabInstanceRoot(component);if(!instance)return;
                var original=NamePrefabs.GetCorrespondingObjectFromOriginalSource(component);if(!original)original=component;
                foreach(var modification in PrefabUtility.GetPropertyModifications(instance)??Array.Empty<PropertyModification>())
                {
                    if(modification.propertyPath!=field||!modification.target||modification.target.GetType()!=component.GetType())continue;
                    var target=NamePrefabs.GetCorrespondingObjectFromOriginalSource(modification.target);if(!target)target=modification.target;
                    if(target!=original)continue;
                    foreach(string key in SourceRefs(modification.target))configs.Add(key+"|"+field);
                }
            }
        }
        static void CaptureCandidate(string asset,byte[] original,byte[] meta,byte[] candidate,Plan plan,HashSet<string> configs)
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_SKILL_AUTHOR_QA");if(string.IsNullOrWhiteSpace(folder))return;
            folder=Path.GetFullPath(folder);string normalized=folder.Replace('\\','/').TrimEnd('/');
            bool onData=normalized.Equals("D:/AstralOathData",StringComparison.OrdinalIgnoreCase)||normalized.StartsWith("D:/AstralOathData/",StringComparison.OrdinalIgnoreCase);
            if(!normalized.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||!onData&&normalized.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0&&!normalized.EndsWith("/.artifacts",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Skill diagnostics require an explicit D artifacts/data directory.");
            string run=Path.Combine(folder,Path.GetFileNameWithoutExtension(asset)+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+System.Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);
            File.WriteAllBytes(Path.Combine(run,"Original.prefab"),original);File.WriteAllBytes(Path.Combine(run,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(run,"Candidate.prefab"),candidate);
            var packet=new RawPacket{asset=asset,guid=GuidOf(asset),refs=plan.Refs.OrderBy(x=>x,StringComparer.Ordinal).ToArray(),rects=plan.Rects.OrderBy(x=>x,StringComparer.Ordinal).ToArray(),instances=plan.Instances.OrderBy(x=>x,StringComparer.Ordinal).ToArray(),componentGos=plan.ComponentGos.OrderBy(x=>x,StringComparer.Ordinal).ToArray(),configs=configs.OrderBy(x=>x,StringComparer.Ordinal).ToArray()};
            File.WriteAllText(Path.Combine(run,"Scope.json"),JsonUtility.ToJson(packet,true));
        }
        static object Call(object target,string name,params object[] values)=>target.GetType().GetMethod(name,Hidden).Invoke(target,values);
        static Dictionary<string,string> Documents(byte[] data,out string[] order)
        {
            var text=new UTF8Encoding(false,true).GetString(data);var parts=Regex.Split(text,@"(?=^---)",RegexOptions.Multiline);
            if(!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z"))throw new InvalidOperationException("Invalid original UI YAML header.");
            var docs=new Dictionary<string,string>{{"Header",parts[0]}};var ids=new List<string>{"Header"};foreach(string part in parts.Skip(1)){var m=Header.Match(part);if(!m.Success||docs.ContainsKey(m.Groups[2].Value))throw new InvalidOperationException("Invalid/duplicate original UI identity.");docs.Add(m.Groups[2].Value,part);ids.Add(m.Groups[2].Value);}order=ids.ToArray();return docs;
        }
        static string Alias(string doc)=>Regex.Match(doc,@"(?m)^  m_CorrespondingSourceObject: (\{[^\r\n]+\})\r?$").Groups[1].Value+"|"+Regex.Match(doc,@"(?m)^  m_PrefabInstance: (\{[^\r\n]+\})\r?$").Groups[1].Value+"|"+Header.Match(doc).Groups[1].Value;
        static string Key(Match m)=>m.Groups[2].Value+":"+m.Groups[1].Value+"|"+m.Groups[3].Value;
        static string MergeMods(string before,string after,Plan plan,HashSet<string> configs)
        {
            bool Allowed(Match m)=>Geometry.IsMatch(m.Groups[3].Value)&&plan.Refs.Contains(m.Groups[2].Value+":"+m.Groups[1].Value)||configs.Contains(Key(m));
            var updates=new Dictionary<string,string>();foreach(Match m in Mod.Matches(after))if(Allowed(m))
            {if(m.Groups[5].Value!="fileID: 0"||updates.ContainsKey(Key(m))||configs.Contains(Key(m))&&(!int.TryParse(m.Groups[4].Value,out int mode)||mode<0||mode>(m.Groups[3].Value=="style"?6:8)))throw new InvalidOperationException("Invalid scoped skill override.");updates.Add(Key(m),m.Value);}
            string merged=Mod.Replace(before,m=>
            {
                if(!Allowed(m))return m.Value;string key=Key(m);if(!updates.TryGetValue(key,out string value))return "";updates.Remove(key);
                var n=Mod.Match(value);if(float.TryParse(m.Groups[4].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float a)&&float.TryParse(n.Groups[4].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float b)&&a==b)return m.Value;
                return m.Value.Remove(m.Groups[4].Index-m.Index,m.Groups[4].Length).Insert(m.Groups[4].Index-m.Index,n.Groups[4].Value);
            });
            if(updates.Count>0){var h=Regex.Match(merged,@"(?m)^    m_Modifications:(?: \[\])?\r?\n");if(!h.Success)throw new InvalidOperationException("Scoped instance has no original modification list.");string nl=h.Value.EndsWith("\r\n",StringComparison.Ordinal)?"\r\n":"\n";merged=merged.Remove(h.Index,h.Length).Insert(h.Index,"    m_Modifications:"+nl+string.Concat(updates.Values));}
            if(merged!=before&&!Regex.IsMatch(merged,@"(?m)^    - target:"))merged=Regex.Replace(merged,@"(?m)^    m_Modifications:(?: \[\])?(\r?\n)","    m_Modifications: []$1");return merged;
        }
        static byte[] Merge(byte[] original,byte[] candidate,Plan plan,HashSet<string> configs,string guid)
        {
            var old=Documents(original,out var order);var next=Documents(candidate,out _);var extra=new Dictionary<string,string>();
            foreach(var pair in next.Where(p=>!old.ContainsKey(p.Key)&&Header.Match(p.Value).Groups[1].Value=="114"&&!Header.Match(p.Value).Groups[3].Success))
            {
                string script=Regex.Match(pair.Value,@"(?m)^  m_Script: \{fileID: 11500000, guid: ([a-f0-9]{32}), type: 3\}").Groups[1].Value;
                if(script!=ButtonScript&&script!=StageScript&&script!=BadgeScript)throw new InvalidOperationException("Unexpected new button component script.");
                var keys=new HashSet<string>(Regex.Matches(pair.Value,@"(?m)^  (\w+):").Cast<Match>().Select(m=>m.Groups[1].Value));
                var expected=new HashSet<string>(new[]{"m_ObjectHideFlags","m_CorrespondingSourceObject","m_PrefabInstance","m_PrefabAsset","m_GameObject","m_Enabled","m_EditorHideFlags","m_Script","m_Name","m_EditorClassIdentifier"});
                if(script==BadgeScript){expected.Add("placement");if(!Regex.IsMatch(pair.Value,@"(?m)^  placement: 0\r?$"))throw new InvalidOperationException("Base badge must leave unrelated consumers unowned.");}
                else
                {
                    if(script==ButtonScript){expected.Add("m_Padding");expected.Add("m_ChildAlignment");expected.Add("bindings");expected.Add("style");if(!Regex.IsMatch(pair.Value,@"(?m)^  style: [04]\r?$"))throw new InvalidOperationException("Unexpected default source button style.");}
                    else{expected.Add("stage");expected.Add("buttons");var stage=Regex.Match(pair.Value,@"(?m)^  stage: ([012])\r?$");if(!stage.Success||Regex.Matches(pair.Value,@"(?m)^  - \{fileID: -?\d+\}\r?$").Count!=(stage.Groups[1].Value=="0"?7:3))throw new InvalidOperationException("Original stage button references changed.");}
                }
                if(!keys.SetEquals(expected))throw new InvalidOperationException("Unexpected serialized layout fields.");
                string go=Regex.Match(pair.Value,@"(?m)^  m_GameObject: \{fileID: (-?\d+)\}").Groups[1].Value;if(!plan.ComponentGos.Contains(go)||!old.ContainsKey(go))throw new InvalidOperationException("New button component escaped original stage GO.");
                extra.Add(pair.Key,pair.Value);
                if(script==ButtonScript)configs.Add(guid+":"+pair.Key+"|style");if(script==BadgeScript)configs.Add(guid+":"+pair.Key+"|placement");
            }
            if(extra.Count!=plan.ComponentGos.Count)throw new InvalidOperationException("Expected one new owner per existing scoped GO.");
            foreach(string id in plan.Rects)
            {
                if(!next.ContainsKey(id))throw new InvalidOperationException("Original button Rect identity removed.");
                foreach(string field in new[]{"AnchorMin","AnchorMax","AnchoredPosition","SizeDelta"})
                {
                    string pattern=@"(?m)^  m_"+field+@": (\{[^\r\n]+\})";var a=Regex.Match(old[id],pattern);var b=Regex.Match(next[id],pattern);if(!a.Success||!b.Success)throw new InvalidOperationException("Button Rect field missing.");
                    old[id]=old[id].Remove(a.Groups[1].Index,a.Groups[1].Length).Insert(a.Groups[1].Index,b.Groups[1].Value);
                }
            }
            foreach(string id in plan.Instances){if(!next.ContainsKey(id))throw new InvalidOperationException("Original nested instance removed.");old[id]=MergeMods(old[id],next[id],plan,configs);}
            foreach(var pair in extra.ToArray())
            {
                string normalized=Ref.Replace(pair.Value,m=>
                {
                    string id=m.Groups[1].Value;if(old.ContainsKey(id)){if(next.ContainsKey(id)&&(Header.Match(old[id]).Groups[3].Success||Header.Match(next[id]).Groups[3].Success)&&Alias(old[id])!=Alias(next[id]))throw new InvalidOperationException("Existing nested reference changed identity: "+id);return m.Value;}
                    if(id=="0"||extra.ContainsKey(id)||id=="11500000")return m.Value;
                    if(!next.TryGetValue(id,out string alias)||!Header.Match(alias).Groups[3].Success)throw new InvalidOperationException("New layout reference escaped original/new component identities: "+id);
                    var matches=old.Where(x=>Header.Match(x.Value).Groups[3].Success&&Alias(x.Value)==Alias(alias)).Select(x=>x.Key).ToArray();if(matches.Length!=1)throw new InvalidOperationException("Original nested layout reference is not uniquely recoverable: "+id);return "{fileID: "+matches[0]+"}";
                });extra[pair.Key]=normalized;
                string go=Regex.Match(normalized,@"(?m)^  m_GameObject: \{fileID: (-?\d+)\}").Groups[1].Value;
                var list=Regex.Match(old[go],@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!list.Success)throw new InvalidOperationException("Original owner component list missing.");string nl=list.Value.EndsWith("\r\n",StringComparison.Ordinal)?"\r\n":"\n";old[go]=old[go].Insert(list.Index+list.Length,"  - component: {fileID: "+pair.Key+"}"+nl);
            }
            return new UTF8Encoding(false).GetBytes(string.Concat(order.Select(id=>old[id]))+string.Concat(extra.Values));
        }
    }
}
