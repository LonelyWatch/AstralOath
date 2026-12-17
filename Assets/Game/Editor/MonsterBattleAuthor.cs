#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using AstralOath.Client.BattleScene;
using AstralOath.Client.CharacterPresentation;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class MonsterBattleAuthor
    {
        public const string Asset="Assets/Game/Modules/BattleScene/Configs/BattleMonsterAssets.asset";
        // One authoring adapter, no runtime reference from BattleScene to CharacterPresentation.
        public static void Generate()
        {
            var input=NameAssetDb.LoadAssetAtPath<MonsterArtIndex>(MonsterAssets.IndexPath)
                ??throw new InvalidDataException("Build the reviewed original monster index first.");
            BattleSkillPresentationAsset Copy(MonsterSourceAsset value)=>new BattleSkillPresentationAsset
            {source=value.source,document=value.document,atlas=value.atlas,pageNames=value.pageNames,pages=value.pages,
                texture=value.texture,premultipliedAlpha=value.premultipliedAlpha,scale=value.scale,materialTemplate=value.materialTemplate};
            var assets=input.assets.Select(Copy).ToArray();
            BattleSkillPresentationAsset Model(string source)=>assets.Single(a=>a.source==source);
            // Only the battle HUD needs the large turn sprites. Keep the pre-battle index lightweight.
            var manifest=JObject.Parse(File.ReadAllText(MonsterAssets.Root+"MonsterArt.json"));
            var paths=manifest["assets"].ToDictionary(row=>(string)row["address"],row=>(string)row["path"],StringComparer.Ordinal);
            var turns=manifest["monsters"].Where(row=>(bool?)row["playable"]==true)
                .ToDictionary(row=>(string)row["id"],row=>
                {
                    string id=(string)row["id"];
                    string address=(string)row["turnPortraitAddress"];
                    if(string.IsNullOrEmpty(address)||!paths.TryGetValue(address,out string path))
                        throw new InvalidDataException("Import the original monster turn portrait for "+id);
                    return NameAssetDb.LoadAssetAtPath<Sprite>(path)
                        ??throw new InvalidDataException("Missing original monster turn sprite: "+path);
                },StringComparer.Ordinal);
            var output=NameAssetDb.LoadAssetAtPath<BattleMonsterAssets>(Asset);
            if(!output){output=ScriptableObject.CreateInstance<BattleMonsterAssets>();NameAssetDb.CreateAsset(output,Asset);}
            output.catalog=input.catalog;output.texts=input.texts;output.graphs=input.graphs;output.assets=assets;
            output.banks=input.banks;output.bankAddresses=input.bankAddresses;
            output.entries=input.entries.Select(art=>new BattleMonsterArt
            {
                id=art.id,nameKey=art.nameKey,skin=art.skin,role=art.role,model=Model(art.modelSource),portrait=Model(art.portraitSource),
                face=art.face,turnPortrait=turns[art.id],displayScale=art.displayScale,
                idleAnimations=art.idleAnimations,
                idleEffects=art.idleEffects.Select(e=>new BattleMonsterIdleEffect{source=e.source,bone=e.bone,offset=e.offset,scale=e.scale,sortingOrder=e.sortingOrder,loop=e.loop}).ToArray(),
                skills=art.skills.Select(s=>new BattleMonsterSkill{id=s.id,nameKey=s.nameKey,descriptionKey=s.descriptionKey,
                    effectEvent=s.effectEvent,effectBank=s.effectBank,slot=s.slot,cooldownTurns=s.cooldownTurns,passive=s.passive,graph=s.graph,icon=s.icon}).ToArray(),
                animationSounds=art.animationSounds.Select(s=>new BattleMonsterSound{animation=s.animation,eventPath=s.eventPath,bankAddress=s.bankAddress}).ToArray()
            }).ToArray();
            EditorUtility.SetDirty(output);AssetDatabase.SaveAssetIfDirty(output);
        }
    }
}
#endif
