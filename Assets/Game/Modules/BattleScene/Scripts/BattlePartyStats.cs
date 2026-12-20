using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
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

        // Historical results only need the frozen combatants and totals. No replay or current rule data is required.
        public static IDisposable OpenRecord(Transform parent,BattleOnlineTransitionAssets assets,JObject result,
            Func<string,Sprite> face,Action close)
        {
            if(!assets)throw new ArgumentNullException(nameof(assets));
            if(result?["units"] is not JArray rows || rows.Count is <2 or >8)
                throw new InvalidDataException("Invalid recorded combatant count.");
            var outcome=(BattleOutcome)(int)result["outcome"];
            var units=rows.Select(row=>
            {
                var slot=row["slot"];
                var id=(string)row["definitionId"];
                if(string.IsNullOrEmpty(id))throw new InvalidDataException("Missing recorded combatant.");
                return new BattleResultBinder.Unit(new BattleSlot((BattleSide)(int)slot["side"],(int)slot["position"]),
                    id,BattleOnlineSession.ReadContribution(row["contribution"]));
            }).ToArray();
            if(units.Select(u=>u.Slot).Distinct().Count()!=units.Length || units.Select(u=>u.Slot.Side).Distinct().Count()!=2)
                throw new InvalidDataException("Invalid recorded team slots.");
            return new BattleResultBinder(parent,assets,BattleOnlineTransitionAssets.Copy.Load(assets.zhHans),
                outcome,units,face,close,partyOnly:false,statisticsOnly:true);
        }
    }
}
