using System;
using System.IO;
using System.Linq;
using AstralOath.Client.CharacterPresentation;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class MonsterUiAuthor
    {
        public const string Root=MonsterAssets.Root+"Prepared/Ui/";
        public const string IndexPath=Root+"MonsterUiIndex.asset";

        public static void Synchronize()
        {
            var source=AssetDatabase.LoadAssetAtPath<MonsterArtIndex>(MonsterAssets.IndexPath);
            if(!source)throw new InvalidOperationException("Generate the original monster catalog before its UI projection.");
            Directory.CreateDirectory(Root);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var rows=source.entries.Select(original=>
            {
                string path=Root+Path.GetFileName(AssetDatabase.GetAssetPath(original));
                var entry=Get<MonsterArt>(path);
                EditorUtility.CopySerialized(original,entry);
                entry.model=null;entry.portrait=null;
                entry.animationSounds=Array.Empty<MonsterAnimationSound>();
                entry.idleEffects=Array.Empty<MonsterIdleEffect>();
                entry.skills=original.skills.Select(skill=>new MonsterSkillArt {
                    id=skill.id,slot=skill.slot,nameKey=skill.nameKey,descriptionKey=skill.descriptionKey,
                    cooldownTurns=skill.cooldownTurns,passive=skill.passive,icon=skill.icon,
                    relatedStatusIds=(string[])skill.relatedStatusIds.Clone()
                }).ToArray();
                EditorUtility.SetDirty(entry);return entry;
            }).ToArray();
            var index=Get<MonsterArtIndex>(IndexPath);
            index.entries=rows;index.texts=source.texts;index.catalog=null;
            index.banks=Array.Empty<TextAsset>();index.bankAddresses=Array.Empty<string>();
            index.graphs=Array.Empty<TextAsset>();index.assets=Array.Empty<MonsterSourceAsset>();
            EditorUtility.SetDirty(index);AssetDatabase.SaveAssets();
        }

        static T Get<T>(string path) where T:ScriptableObject
        {
            var item=AssetDatabase.LoadAssetAtPath<T>(path);
            if(item)return item;
            item=ScriptableObject.CreateInstance<T>();AssetDatabase.CreateAsset(item,path);return item;
        }
    }
}
