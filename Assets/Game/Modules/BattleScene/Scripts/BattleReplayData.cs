using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace AstralOath.Client.BattleScene
{
    public sealed class BattleReplayData
    {
        internal JObject Detail { get; }
        internal JObject[] Frames { get; }
        internal string ContentHash => (string)Detail["record"]["contentHash"];
        internal string CatalogHash => (string)Detail["presentation"]["catalogHash"];
        internal string BattleId => (string)Detail["initial"]["battleId"];
        internal bool IsTower => (string)Detail["record"]["mode"]=="tower";
        internal bool IsDungeon => (string)Detail["record"]["mode"]=="dungeon";
        internal string DungeonStageId => (string)Detail["configuration"]?["stage"]?["id"];
        internal string DungeonStageTitle => (string)Detail["configuration"]?["stage"]?["displayName"];
        public int Count => Frames.Length;
        public static BattleReplayData Parse(string detailJson,string framesJson,string loadedArchiveId) => new BattleReplayData(JObject.Parse(detailJson),JArray.Parse(framesJson),loadedArchiveId);
#if UNITY_EDITOR
        internal bool Workspace { get; private set; }

        // Workspace has no signed archive provider. Keep the tape's original identity and
        // verify its frozen presentation inputs against the scene before decoding any units.
        public static BattleReplayData ParseWorkspace(string detailJson, string framesJson)
        {
            var detail = JObject.Parse(detailJson);
            // Rules 36–38 share the recorded frame format. Replay the stored hit result,
            // including Crushing, without rolling again against the active combat rules.
            var rules = (uint?)detail["record"]?["rulesVersion"];
            if ((rules != AstralOath.Shared.Battle.BattlePreviewFactory.RulesVersion && rules != 37u && rules != 36u) ||
                detail["configuration"]?["catalog"] is not JObject)
                throw new InvalidDataException("record.replay.archiveMismatch");
            return new BattleReplayData(detail, JArray.Parse(framesJson), (string)detail["presentation"]?["archiveId"])
                { Workspace = true };
        }

        internal static bool MatchesWorkspaceCatalog(JToken frozen, AstralOath.Shared.Battle.BattleCatalogData current)
        {
            if (frozen is not JObject || current == null) return false;
            // The server stores the shared DTO, whereas Luban also exports editor-only columns.
            var source = frozen.ToObject<AstralOath.Shared.Battle.BattleCatalogData>();
            if (source == null) return false;
            source.messages = current.messages;
            return JToken.DeepEquals(JObject.FromObject(source), JObject.FromObject(current));
        }
#endif
        private BattleReplayData(JObject detail,JArray frames,string archive)
        {
            if(string.IsNullOrEmpty(archive)||archive.Length!=32||archive.Any(c=>c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))||
                (string)detail["presentation"]?["archiveId"]!=archive)
                throw new InvalidDataException("record.replay.archiveMismatch");
            if((int?)detail["record"]?["replayVersion"]!=1||(bool?)detail["record"]?["replayAvailable"]!=true||
                detail["initial"]is not JObject||detail["result"]is not JObject||frames.Count is <1 or >10001)
                throw new InvalidDataException("record.replay.invalid");
            Detail=(JObject)detail.DeepClone();
            if(!Hash(ContentHash)||!Hash(CatalogHash)||string.IsNullOrWhiteSpace(BattleId)||
                ((string)Detail["record"]["mode"] is not ("tower" or "arena" or "dungeon"))||
                (uint?)Detail["record"]["rulesVersion"] is not uint rules||rules==0||
                (uint?)Detail["initial"]["rulesVersion"]!=rules)
                throw new InvalidDataException("record.replay.invalid");
            Frames=frames.OfType<JObject>().Select(x=>(JObject)x.DeepClone()).ToArray();
            if(Frames.Length!=frames.Count)throw new InvalidDataException("record.replay.invalid");
            ulong cursor=0;
            for(int i=0;i<Frames.Length;i++)
            {
                var f=Frames[i];var update=f["update"];var snapshot=update?["snapshot"];
                if((int?)f["index"]!=i||(long?)f["decisionMilliseconds"] is not long wait||wait<0||
                    (long?)f["totalWaitMilliseconds"] is not long total||total<wait||
                    (string)snapshot?["battleId"]!=BattleId||(uint?)snapshot?["rulesVersion"]!=rules||
                    !string.Equals((string)update?["contentHash"],ContentHash,StringComparison.OrdinalIgnoreCase)||(bool?)update?["snapshotReset"]!=false||update?["events"]is not JArray events)
                    throw new InvalidDataException("record.replay.invalid");
                foreach(var e in events)if((ulong?)e["sequence"]!=++cursor)throw new InvalidDataException("record.replay.invalid");
                if((ulong?)snapshot["lastEventSequence"]!=cursor)throw new InvalidDataException("record.replay.invalid");
            }
            if(!JToken.DeepEquals(Frames[^1]["update"]["snapshot"],Detail["result"]))throw new InvalidDataException("record.replay.invalid");
        }
        private static bool Hash(string value)=>value?.Length==64&&value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
    }

}
