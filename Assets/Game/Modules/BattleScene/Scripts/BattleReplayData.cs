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

        // 读取编辑器工作区的同格式录像。detailJson（string）为对局详情，framesJson（string）为事件帧。
        // 返回 BattleReplayData，保留原录制的命中与减益结果，缺少配表或版本不兼容时拒绝读取。
        public static BattleReplayData ParseWorkspace(string detailJson, string framesJson)
        {
            var detail = JObject.Parse(detailJson);
            var rules = (uint?)detail["record"]?["rulesVersion"];
            if ((!AstralOath.Shared.Battle.BattlePreviewFactory.SupportsRules(rules.GetValueOrDefault()) &&
                rules != 38u && rules != 37u && rules != 36u) ||
                detail["configuration"]?["catalog"] is not JObject)
                throw new InvalidDataException("record.replay.archiveMismatch");
            return new BattleReplayData(detail, JArray.Parse(framesJson), (string)detail["presentation"]?["archiveId"])
                { Workspace = true };
        }

#endif
        // frozen（JToken）是战报中的冻结配表，current（BattleCatalogData）为当前签名资源配表。
        // 返回 bool，只允许文案和图标路径变化。服务端保存共享 DTO，生成器独有的编辑列不参与比较。
        internal static bool MatchesReplayCatalog(JToken frozen, AstralOath.Shared.Battle.BattleCatalogData current)
        {
            if (frozen is not JObject || current == null) return false;
            var source = frozen.ToObject<AstralOath.Shared.Battle.BattleCatalogData>();
            if (source?.skills == null || current.skills == null || source.skills.Length != current.skills.Length) return false;
            source.messages = current.messages;
            for (int i = 0; i < source.skills.Length; i++)
            {
                var saved = source.skills[i];
                var active = current.skills[i];
                if (saved == null || active == null || saved.id != active.id) return false;
                saved.iconAsset = active.iconAsset;
                saved.speedUpIconAsset = active.speedUpIconAsset;
                saved.alternateIconAsset = active.alternateIconAsset;
            }
            return JToken.DeepEquals(JObject.FromObject(source), JObject.FromObject(current));
        }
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
