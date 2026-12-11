using System;
using UnityEngine;

namespace AstralOath.Client.CharacterPresentation
{
    // Original monster identity remains separate from the inventory hero index.
    public sealed class MonsterArt : ScriptableObject
    {
        public string id, nameKey, skin, modelSource, portraitSource,role,zodiac,introKey,storyKey;
        public int sourceGrade;
        public CharacterSkeletonArt model, portrait;
        public Sprite face;
        public float displayScale=1;
        public MonsterSkillArt[] skills=Array.Empty<MonsterSkillArt>();
        public MonsterAnimationSound[] animationSounds=Array.Empty<MonsterAnimationSound>();
        public MonsterImmunityArt[] immunities=Array.Empty<MonsterImmunityArt>();
        public MonsterImmunityArt[] relatedStatuses=Array.Empty<MonsterImmunityArt>();
        public string[] idleAnimations=Array.Empty<string>();
        public MonsterIdleEffect[] idleEffects=Array.Empty<MonsterIdleEffect>();
    }

    [Serializable] public sealed class MonsterIdleEffect
    {
        public string source,bone;
        public Vector2 offset;
        public float scale=1;
        public int sortingOrder;
        public bool loop=true;
    }

    [Serializable] public sealed class MonsterSkillArt
    {
        public string id,nameKey,descriptionKey,effectEvent,effectBank;
        public int slot,cooldownTurns;
        public bool passive;
        public string[] relatedStatusIds=Array.Empty<string>();
        public TextAsset graph;
        public Sprite icon;
    }

    [Serializable] public sealed class MonsterAnimationSound
    {
        public string animation,eventPath,bankAddress;
    }

    [Serializable] public sealed class MonsterImmunityArt
    {
        public string sourceId,nameKey,descriptionKey;
        public bool debuff;
        public Sprite icon;
    }

    [Serializable] public sealed class MonsterSourceAsset
    {
        public string source;
        public TextAsset document,atlas;
        public string[] pageNames=Array.Empty<string>();
        public Texture2D[] pages=Array.Empty<Texture2D>();
        public Texture2D texture;
        public Material materialTemplate;
        public bool premultipliedAlpha;
        public float scale;
    }
}
