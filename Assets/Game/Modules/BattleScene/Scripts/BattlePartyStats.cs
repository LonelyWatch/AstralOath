using System;
using System.Collections.Generic;
using AstralOath.Shared.Battle;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    public static class BattlePartyStats
    {
        // Reuse the existing statistics prefab and columns; monsters have no hero-card identity.
        public static IDisposable Open(Transform parent,BattleOnlineTransitionAssets assets,BattleSnapshot snapshot,
            IReadOnlyDictionary<string,Sprite> faces,Action close)
        {
            if(!assets)throw new ArgumentNullException(nameof(assets));
            return new BattleResultBinder(parent,assets,BattleOnlineTransitionAssets.Copy.Load(assets.zhHans),snapshot,faces,close,partyOnly:true);
        }
    }
}
