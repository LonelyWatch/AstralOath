using System;
using System.Collections.Generic;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // The readiness rail uses the small face. The active unit shares the heroes'
    // static portrait, transition and HUD visibility without a second renderer.
    internal static class DungeonMonsterPortrait
    {
        internal static void Register(BattleMonsterAssets art, IDictionary<string, Sprite> sprites)
        {
            foreach (var entry in art.entries)
            {
                if (!entry.face || !entry.turnPortrait || entry.face == entry.turnPortrait)
                    throw new InvalidOperationException("Missing distinct monster face and turn portrait for " + entry.id);
                sprites[entry.id + "_s"] = entry.face;
                sprites[entry.id + "_su"] = entry.turnPortrait;
            }
        }
    }
}
