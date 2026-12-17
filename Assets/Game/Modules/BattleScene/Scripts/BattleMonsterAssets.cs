using System;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // Editor projects the source presentation index into the battle module's own immutable payload.
    // Every field borrows the existing asset; no hero row, cloned texture or runtime module dependency is introduced.
    public sealed class BattleMonsterAssets : ScriptableObject
    {
        public TextAsset catalog,texts;
        public BattleMonsterArt[] entries=Array.Empty<BattleMonsterArt>();
        public TextAsset[] graphs=Array.Empty<TextAsset>();
        public BattleSkillPresentationAsset[] assets=Array.Empty<BattleSkillPresentationAsset>();
        public TextAsset[] banks=Array.Empty<TextAsset>();
        public string[] bankAddresses=Array.Empty<string>();
    }
    [Serializable] public sealed class BattleMonsterArt
    {
        public string id,nameKey,skin,role;
        public BattleSkillPresentationAsset model,portrait;
        public Sprite face,turnPortrait;
        public float displayScale=1;
        public BattleMonsterSkill[] skills=Array.Empty<BattleMonsterSkill>();
        public BattleMonsterSound[] animationSounds=Array.Empty<BattleMonsterSound>();
        public string[] idleAnimations=Array.Empty<string>();
        public BattleMonsterIdleEffect[] idleEffects=Array.Empty<BattleMonsterIdleEffect>();
    }
    [Serializable] public sealed class BattleMonsterSkill
    {
        public string id,nameKey,descriptionKey,effectEvent,effectBank;
        public int slot,cooldownTurns;
        public bool passive;
        public TextAsset graph;
        public Sprite icon;
    }
    [Serializable] public sealed class BattleMonsterSound
    {
        public string animation,eventPath,bankAddress;
    }
    [Serializable] public sealed class BattleMonsterIdleEffect
    {
        public string source,bone;
        public Vector2 offset;
        public float scale=1;
        public int sortingOrder;
        public bool loop;
    }
}
