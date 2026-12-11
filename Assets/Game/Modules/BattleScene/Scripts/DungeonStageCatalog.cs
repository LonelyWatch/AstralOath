using System;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // The stage author owns this independent container and its atlas-region Sprite subassets.
    // The coordinator copies its reviewed mappings into the existing WaveArt scene dependency.
    public sealed class DungeonStageCatalog : ScriptableObject
    {
        public DungeonStageArt[] stages=Array.Empty<DungeonStageArt>();
    }
}
