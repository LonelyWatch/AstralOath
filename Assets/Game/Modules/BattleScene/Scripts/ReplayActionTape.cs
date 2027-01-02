using System.Collections.Generic;
using System.Linq;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;

namespace AstralOath.Client.BattleScene
{
    // 仅为合并了人机操作的旧磁带建立区间。原始快照和事件不写入、重算或重复缓存。
    internal sealed class ReplayActionTape
    {
        private readonly BattleReplayData data;
        private readonly List<(int Frame, int Start, int End)> ranges;
        private int previousIndex = -1;
        private JObject previous;
        internal int Count => ranges.Count;

        // data（BattleReplayData）是校验后的磁带。以主指令为界，反击、追击和被动均归于原操作。构造函数无返回值。
        internal ReplayActionTape(BattleReplayData data)
        {
            this.data = data;
            ranges = new List<(int, int, int)>(data.Count);
            ulong openingCursor = (ulong)data.Detail["initial"]["lastEventSequence"];
            for (int frame = 0; frame < data.Count; frame++)
            {
                var events = (JArray)data.Frames[frame]["update"]["events"];
                int start = 0;
                for (int i = 0; i < events.Count; i++)
                {
                    var item = events[i];
                    if ((int?)item["kind"] != (int)BattleFlowEventKind.Action ||
                        (int?)item["origin"] != (int)BattleActionOrigin.Primary ||
                        (ulong)item["sequence"] <= openingCursor) continue;
                    if (i > start || frame == 0 && i == 0) ranges.Add((frame, start, i));
                    start = i;
                }
                ranges.Add((frame, start, events.Count));
            }
        }

        // index（int）为本地操作序号。只对原帧的首次操作返回 long 毫秒等待值。
        internal long Delay(int index) => ranges[index].Start == 0 ? (long)data.Frames[ranges[index].Frame]["decisionMilliseconds"] : 0L;

        // index（int）是本地操作序号。返回 JObject，只投递该段原始事件，保持游标连续。
        internal JObject Update(int index)
        {
            var (frame, start, end) = ranges[index];
            var update = (JObject)data.Frames[frame]["update"];
            var events = (JArray)update["events"];
            if (start == 0 && end == events.Count) return update;
            var slice = new JArray();
            for (int i = start; i < end; i++) slice.Add(events[i]);
            return new JObject { ["contentHash"] = data.ContentHash, ["snapshotReset"] = false,
                ["snapshot"] = Snapshot(index), ["events"] = slice };
        }

        // index（int）是本地操作序号。返回 JObject，首尾使用原快照，旧帧中间位置从前一权威锚点恢复。
        internal JObject Snapshot(int index)
        {
            var (frame, start, end) = ranges[index];
            var update = data.Frames[frame]["update"];
            var events = (JArray)update["events"];
            if (end == events.Count) return (JObject)update["snapshot"];
            if (index == 0) return (JObject)data.Detail["initial"];
            if (previousIndex == index) return previous;
            bool sequential = previousIndex == index - 1 && ranges[previousIndex].Frame == frame;
            var anchor = sequential ? previous : frame == 0 ? data.Detail["initial"] : data.Frames[frame - 1]["update"]["snapshot"];
            var state = (JObject)anchor.DeepClone();
            var units = ((JArray)state["units"]).OfType<JObject>().ToDictionary(unit => (string)unit["instanceId"]);
            ulong commands = (ulong)state["lastCommandSequence"];
            int from = sequential ? start : frame == 0 ? (int)state["lastEventSequence"] : 0;
            for (int i = from; i < end; i++)
            {
                var item = events[i];
                var kind = (BattleFlowEventKind)(int)item["kind"];
                if (kind == BattleFlowEventKind.Action && (int)item["origin"] == (int)BattleActionOrigin.Primary)
                    commands++;
                Apply(state, units, item, kind);
            }
            state["lastCommandSequence"] = commands;
            state["lastEventSequence"] = events[end - 1]["sequence"];
            state["currentActorId"] = events[end]["sourceId"];
            state["turnNumber"] = events[end]["turnNumber"];
            previousIndex = index;
            return previous = state;
        }

        // state（JObject）为临时快照，units（Dictionary）索引其阵容，item（JToken）与 kind（BattleFlowEventKind）
        // 表示一条历史事件。仅更新已录制的数值，旧档未记录的自然跑条不调用当前战斗算法猜测。返回 void。
        private static void Apply(JObject state, Dictionary<string, JObject> units, JToken item, BattleFlowEventKind kind)
        {
            int amount = (int?)item["amount"] ?? 0;
            if (kind == BattleFlowEventKind.SoulChanged)
                state[(int)item["side"] == (int)BattleSide.Ally ? "allySoul" : "enemySoul"] = amount;
            if ((kind == BattleFlowEventKind.TurnSkipped ||
                 kind == BattleFlowEventKind.Action && (int)item["origin"] == (int)BattleActionOrigin.Primary) &&
                units.TryGetValue((string)item["sourceId"], out var actor)) actor["readinessBp"] = 0;
            if (item["targetId"]?.Type != JTokenType.String || !units.TryGetValue((string)item["targetId"], out var target)) return;
            if (item["remainingHealth"]?.Type == JTokenType.Integer) target["currentHealth"] = item["remainingHealth"];
            switch (kind)
            {
                case BattleFlowEventKind.UnitDefeated: target["currentHealth"] = 0; break;
                case BattleFlowEventKind.UnitRevived:
                    // 中间快照从复活事件开始一条新生命。无需等旧状态逐条移除，后续获得的状态仍按事件写入。
                    target["statuses"] = new JArray();
                    if ((uint)state["rulesVersion"] <= BattlePreviewFactory.ResetRevivalReadinessRulesVersion)
                        target["readinessBp"] = 0;
                    break;
                case BattleFlowEventKind.UnitExtinct: target["isExtinct"] = true; break;
                case BattleFlowEventKind.LethalProtectionConsumed: target["lethalProtectionConsumed"] = true; break;
                case BattleFlowEventKind.InjuryApplied: target["injuryAmount"] = (int)target["injuryAmount"] + amount; break;
                case BattleFlowEventKind.ReadinessChanged: target["readinessBp"] = amount; break;
                case BattleFlowEventKind.ResourceChanged: target["resource"]["amount"] = amount; break;
                case BattleFlowEventKind.CooldownChanged:
                    var cooldowns = (JObject)target["cooldowns"];
                    string skill = (string)item["skillId"];
                    if (amount == 0) cooldowns.Remove(skill);
                    else cooldowns[skill] = amount;
                    break;
                case BattleFlowEventKind.BarrierAbsorbed:
                    var barrier = target["statuses"].FirstOrDefault(s => (int)s["kind"] == (int)BattleStatusKind.Barrier);
                    if (barrier != null) barrier["strength"] = (int)barrier["strength"] - amount;
                    break;
                case BattleFlowEventKind.StatusApplied:
                case BattleFlowEventKind.StatusRemoved:
                case BattleFlowEventKind.StatusDurationChanged:
                    if (item["status"] is not JObject status) break;
                    var statuses = (JArray)target["statuses"];
                    var old = statuses.FirstOrDefault(s => (int)s["kind"] == (int)status["kind"] &&
                        ((ulong?)s["instanceId"] ?? 0) == ((ulong?)status["instanceId"] ?? 0));
                    if (kind == BattleFlowEventKind.StatusRemoved) old?.Remove();
                    else if (old != null) old.Replace(status);
                    else statuses.Add(status);
                    break;
            }
        }
    }
}
