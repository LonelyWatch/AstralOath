#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class TeamFormAuthor
    {
        public const string Path="Assets/Game/Common/Res/Prefab/TeamFormation.prefab";
        static readonly string[] BaseKeys={"squads","squadRow","addSquad","rename","renameDialog","renameInput","renameRules","renameCancel","renameConfirm",
            "sort","order","orderPowerIcon","search","searchCaption","searchPanel","query","filters","list","row","rosterAction","addIcon","removeIcon",
            "teamSize","feedback","confirm","startLabel","flagCost"};
        static IEnumerable<string> Keys=>BaseKeys.Concat(Enumerable.Range(0,4).SelectMany(i=>new[]{"position","floor","seat","allyFace","allyModel","allyTag","allyClass","allyLevel","positionFront","positionBack","commands","change","remove","inspectAlly"}.Select(prefix=>prefix+i)));

        [MenuItem("Tools/UI/生成通用编队源")]
        public static void Ensure()
        {
            if(AssetDatabase.LoadAssetAtPath<GameObject>(Path))return;
            ArenaUiBuilder.GenerateSharedFormationSource();
        }
        public static void GenerateFrom(BindingMap original)=>Extract(original);

        public static BindingMap NestReady(RectTransform parent)
        {
            Ensure();var instance=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Path),parent);
            var rect=(RectTransform)instance.transform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
            instance.name="TeamFormation";instance.SetActive(true);return instance.GetComponent<BindingMap>();
        }

        // Existing Arena page remains the owner of its PvP backdrop, opponent, ranking/footer and history.
        public static GameObject ReplaceShared(BindingMap original)
        {
            if(!AssetDatabase.LoadAssetAtPath<GameObject>(Path))Extract(original);
            var entries=Read(original);var scene=original.Require<GameObject>("scene").transform;
            var roots=SharedRoots(entries,scene).Distinct().ToArray();
            var footer=entries["teamSize"] is Component size?size.transform.parent:null;
            var footerChildren=footer?SharedFooterChildren(entries,footer).ToArray():Array.Empty<Transform>();
            var instance=NestReady((RectTransform)scene);var shared=Read(instance);
            foreach(var key in Keys.Concat(new[]{"formationEffects"}).Concat(Enumerable.Range(0,4).Select(i=>"health"+i)))entries[key]=shared[key];
            entries["formation"]=instance;
            foreach(var item in roots)if(item)Object.DestroyImmediate(item.gameObject);
            foreach(var item in footerChildren)if(item)Object.DestroyImmediate(item.gameObject);
            Write(original,entries);instance.transform.SetAsLastSibling();return original.gameObject;
        }

        static void Extract(BindingMap source)
        {
            var sourceRoot=source.gameObject;
            var clone=Object.Instantiate(sourceRoot);
            GameObject output=null;
            try
            {
                var map=clone.GetComponent<BindingMap>();var entries=Read(map);var scene=map.Require<GameObject>("scene").transform;
                output=new GameObject("TeamFormation",typeof(RectTransform),typeof(BindingMap));
                var rect=(RectTransform)output.transform;rect.sizeDelta=new Vector2(1920,1080);
                // The Arena factory emits actors rear-to-front (2,3,0,1), then its action/overlay roots.
                // Preserve that authored draw order before changing parents; enumeration by binding key
                // placed the upper actor above the lower actor's role/level tag in PvE.
                var roots=SharedRoots(entries,scene).Distinct().OrderBy(item=>item.GetSiblingIndex()).ToArray();
                foreach(var item in roots)item.SetParent(rect,false);
                var footer=((Component)entries["teamSize"]).transform.parent;
                var keep=SharedFooterChildren(entries,footer).ToHashSet();
                foreach(Transform child in footer.Cast<Transform>().ToArray())if(!keep.Contains(child))Object.DestroyImmediate(child.gameObject);
                footer.SetParent(rect,false);
                var selected=Keys.ToDictionary(k=>k,k=>entries[k],StringComparer.Ordinal);
                NestRoster(selected);
                NestLevels(selected);
                AddHealth(selected);
                AddSeatIcon(selected);
                var effect=footer.Find(NodeLabel.Format("Formation symbol")).gameObject;var hit=effect.GetComponent<GameButton>()??effect.AddComponent<GameButton>();hit.targetGraphic=effect.GetComponent<UnityEngine.UI.Image>();if(hit.targetGraphic)hit.targetGraphic.raycastTarget=true;selected.Add("formationEffects",hit);
                var squad=Transform(selected["squadRow"]).gameObject;
                var native=squad.GetComponent<TowerNativeLayout>();if(!native)native=squad.AddComponent<TowerNativeLayout>();
                native.ConfigureSquad(squad.GetComponent<BindingMap>());
                Write(output.GetComponent<BindingMap>(),selected);
                output.AddComponent<FormationLayout>().Configure(output.GetComponent<BindingMap>());
                Canonicalize(rect);
                ArenaUiBuilder.ConfigureFormationAppearance(output.GetComponent<BindingMap>());
                foreach(var button in output.GetComponentsInChildren<GameButton>(true))button.GetComponent<RectTransform>().hasChanged=false;
                PrefabUtility.SaveAsPrefabAsset(output,Path);
                if(!AssetDatabase.LoadAssetAtPath<GameObject>(Path))throw new InvalidOperationException("Shared formation source save failed.");
            }
            finally{if(output)Object.DestroyImmediate(output);Object.DestroyImmediate(clone);}
        }

        static IEnumerable<Transform> SharedRoots(IReadOnlyDictionary<string,Object> entries,Transform scene)
        {
            // These source roots preserve the exact authored geometry and existing nested prefab identities.
            foreach(string key in new[]{"squads","rename","list","rosterAction","searchPanel","filters","renameDialog","confirm"})
                yield return UnderScene(Transform(entries[key]),scene);
            for(int i=0;i<4;i++)
            {
                yield return UnderScene(Transform(entries["position"+i]),scene);
                yield return UnderScene(Transform(entries["commands"+i]),scene);
            }
        }
        static IEnumerable<Transform> SharedFooterChildren(IReadOnlyDictionary<string,Object> entries,Transform footer)
        {
            yield return UnderScene(Transform(entries["teamSize"]),footer);
            yield return UnderScene(Transform(entries["feedback"]),footer);
            foreach(string label in new[]{"Formation symbol","Combat power","Team symbol"})
            {
                var child=footer.Find(NodeLabel.Format(label));if(child)yield return child;
            }
        }
        static Transform Transform(Object value)=>value is GameObject go?go.transform:((Component)value).transform;
        // Object.Instantiate flattens nested prefabs when extracting the shared formation.
        // Keep the original level control so all four tags inherit future typography fixes.
        static void NestLevels(Dictionary<string,Object> fields)
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/HeroLevelBadge.prefab");
            for(int i=0;i<4;i++)
            {
                string key="allyLevel"+i;
                var old=(BindingMap)fields[key];
                if(PrefabUtility.GetCorrespondingObjectFromOriginalSource(old.gameObject)==source)continue;
                var slot=(RectTransform)old.transform;
                var go=(GameObject)PrefabUtility.InstantiatePrefab(source,slot.parent);
                var rect=(RectTransform)go.transform;
                rect.SetSiblingIndex(slot.GetSiblingIndex());
                rect.anchorMin=slot.anchorMin;rect.anchorMax=slot.anchorMax;rect.pivot=slot.pivot;
                rect.sizeDelta=slot.sizeDelta;rect.anchoredPosition=slot.anchoredPosition;
                rect.localScale=slot.localScale;
                PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
                var level=go.GetComponent<BindingMap>();
                foreach(string id in new[]{"element","frame"})
                {
                    var image=level.Require<Image>(id);
                    var original=old.Require<Image>(id);
                    image.sprite=original.sprite;image.enabled=original.enabled;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(image);
                }
                fields[key]=level;
                Object.DestroyImmediate(old.gameObject);
            }
        }

        // fields 为当前配队预制的绑定表。无返回值，提取界面时普通克隆会丢失子预制引用，须重新关联英雄条。
        static void NestRoster(Dictionary<string,Object> fields)
        {
            var old = (GameObject)fields["row"];
            if (AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(old)) ==
                "Assets/Game/Common/Res/Prefab/HeroRosterCard.prefab") return;
            var replacement = ArenaUiBuilder.NestedHeroRosterCard((RectTransform)old.transform.parent);
            replacement.transform.SetSiblingIndex(old.transform.GetSiblingIndex());
            fields["row"] = replacement;
            Object.DestroyImmediate(old);
        }

        // instance 为页面嵌入的配队预制。清除替换模板后失效的宽度覆盖，返回是否需要保存。
        static bool RemoveObsoleteWidth(GameObject instance)
        {
            var changes = PrefabUtility.GetPropertyModifications(instance);
            if (changes == null) return false;
            var kept = changes.Where(m => m.target || m.propertyPath != "m_SizeDelta.x").ToArray();
            if (changes.Length == kept.Length) return false;
            PrefabUtility.SetPropertyModifications(instance, kept);
            return true;
        }

        // 无参数、无返回值。修复通用编队预制的子预制引用，并同步引用它的两个页面。
        public static void InstallSeatIcon()
        {
            var root=PrefabUtility.LoadPrefabContents(Path);
            try
            {
                var map=root.GetComponent<BindingMap>();
                var entries=Read(map);
                if(!entries.ContainsKey("seatAdd"))AddSeatIcon(entries);
                NestLevels(entries);
                NestRoster(entries);
                Write(map,entries);
                if(!PrefabUtility.SaveAsPrefabAsset(root,Path))throw new InvalidOperationException(Path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}

            // 竞技场页面另有四个等级与名册模板的绑定，替换子预制后同步这些引用。
            const string tower="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab";
            var owner=PrefabUtility.LoadPrefabContents(tower);
            try
            {
                var page=owner.GetComponentsInChildren<BindingMap>(true).Single(x=>Read(x).ContainsKey("formation"));
                var fields=Read(page);
                var current=(BindingMap)fields["formation"];
                for(int i=0;i<4;i++)fields["allyLevel"+i]=current.Require<BindingMap>("allyLevel"+i);
                fields["row"]=current.Require<GameObject>("row");
                RemoveObsoleteWidth(current.gameObject);
                Write(page,fields);
                if(!PrefabUtility.SaveAsPrefabAsset(owner,tower))throw new InvalidOperationException(tower);
            }
            finally{PrefabUtility.UnloadPrefabContents(owner);}

            const string ready="Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab";
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(ready)) return;
            var dungeon=PrefabUtility.LoadPrefabContents(ready);
            try
            {
                var instance=dungeon.GetComponentInChildren<FormationLayout>(true);
                if(instance && RemoveObsoleteWidth(instance.gameObject) && !PrefabUtility.SaveAsPrefabAsset(dungeon,ready))
                    throw new InvalidOperationException(ready);
            }
            finally{PrefabUtility.UnloadPrefabContents(dungeon);}
        }

        static void AddSeatIcon(Dictionary<string,Object> entries)
        {
            var source=new GameObject("SeatAdd",typeof(RectTransform),typeof(Image));
            source.transform.SetParent(Transform(entries["addIcon"]).parent,false);
            source.SetActive(false);
            var image=source.GetComponent<Image>();
            image.raycastTarget=false;
            image.sprite=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/Formation/Controls/HeroConfigBtnAdd.png");
            if(!image.sprite)throw new InvalidOperationException("Missing formation add icon");
            entries.Add("seatAdd",image);
        }

        static void AddHealth(Dictionary<string,Object> values)
        {
            const string art="Assets/Game/Common/Res/Textures/Formation/Controls/";
            var background=AssetDatabase.LoadAssetAtPath<Sprite>(art+"GameHudBarNorm.png");
            var fill=AssetDatabase.LoadAssetAtPath<Sprite>(art+"GameHudBarHp.png");
            var split=AssetDatabase.LoadAssetAtPath<Sprite>(art+"GameHudBarSplit.png");
            if(!background||!fill||!split)throw new InvalidOperationException("Import the original shared preparation HP sprites first.");
            for(int i=0;i<4;i++)
            {
                var tag=Transform(values["allyTag"+i]);
                var root=new GameObject("PreparedHealth",typeof(RectTransform),typeof(Image));var rect=(RectTransform)root.transform;rect.SetParent(tag,false);
                // hp_bar_norm_2: original 62x16 frame scaled 1.44 on X, 83x6 HP inset.
                rect.anchorMin=rect.anchorMax=new Vector2(0,1);rect.pivot=new Vector2(0,.5f);rect.sizeDelta=new Vector2(89.28f,16);rect.anchoredPosition=new Vector2(100,-13);
                var plate=root.GetComponent<Image>();plate.sprite=background;plate.raycastTarget=false;
                var green=new GameObject("FullHealth",typeof(RectTransform),typeof(Image));var greenRect=(RectTransform)green.transform;greenRect.SetParent(rect,false);
                greenRect.anchorMin=greenRect.anchorMax=new Vector2(0,.5f);greenRect.pivot=new Vector2(0,.5f);greenRect.sizeDelta=new Vector2(83,6);greenRect.anchoredPosition=new Vector2(3,3);
                var hp=green.GetComponent<Image>();hp.sprite=fill;hp.raycastTarget=false;
                for(int n=1;n<10;n++)
                {
                    var divider=new GameObject("HealthSplit"+n,typeof(RectTransform),typeof(Image));var d=(RectTransform)divider.transform;d.SetParent(rect,false);
                    d.anchorMin=d.anchorMax=new Vector2(0,.5f);d.sizeDelta=new Vector2(2,n==5?6:4);d.anchoredPosition=new Vector2(3+83*n*.1f,n==5?3:2);
                    var image=divider.GetComponent<Image>();image.sprite=split;image.raycastTarget=false;
                }
                values.Add("health"+i,root);root.SetActive(false);
            }
        }
        static void Canonicalize(RectTransform root)
        {
            bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
            foreach(var rect in root.GetComponentsInChildren<RectTransform>(true))
            {
                if(rect==root||PrefabUtility.IsPartOfPrefabInstance(rect)||Axis(rect.anchorMin.x,rect.anchorMax.x)&&Axis(rect.anchorMin.y,rect.anchorMax.y))continue;
                var parent=(RectTransform)rect.parent;var size=rect.rect.size;
                var point=rect.anchoredPosition+Vector2.Scale(rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot)-Vector2.one*.5f,parent.rect.size);
                rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=size;rect.anchoredPosition=point;
            }
        }
        static Transform UnderScene(Transform target,Transform scene)
        {
            while(target.parent&&target.parent!=scene)target=target.parent;
            if(target.parent!=scene)throw new InvalidOperationException("Formation role is outside its authored scene.");return target;
        }
        static Dictionary<string,Object> Read(BindingMap map)
        {
            var entries=new SerializedObject(map).FindProperty("entries");var result=new Dictionary<string,Object>(StringComparer.Ordinal);
            for(int i=0;i<entries.arraySize;i++){var item=entries.GetArrayElementAtIndex(i);result.Add(item.FindPropertyRelative("key").stringValue,item.FindPropertyRelative("component").objectReferenceValue);}
            return result;
        }
        static void Write(BindingMap map,IReadOnlyDictionary<string,Object> values)
        {
            var serialized=new SerializedObject(map);var entries=serialized.FindProperty("entries");entries.arraySize=values.Count;int at=0;
            foreach(var pair in values){var item=entries.GetArrayElementAtIndex(at++);item.FindPropertyRelative("key").stringValue=pair.Key;item.FindPropertyRelative("component").objectReferenceValue=pair.Value;}
            serialized.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(map);map.Validate();
        }
    }
}
#endif
