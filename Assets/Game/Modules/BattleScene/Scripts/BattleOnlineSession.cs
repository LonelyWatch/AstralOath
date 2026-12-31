using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Shared.Battle;
using AstralOath.Client.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    internal enum OnlineBattleMode { MockArena, Tower, ArtifactTrial, Replay, Spectator, Dungeon }

    internal sealed class BattleOnlineSession : IDisposable
    {
        internal sealed class Update
        {
            internal BattleSnapshot Snapshot;
            internal BattleFlowEvent[] Events;
            internal bool Reset;
            internal BattleCommandStatus? Status;
            internal bool PresentationPending;
            internal BattleTurnClockView Clock;
            internal double ClockSampleTime;
            internal int LatencyMilliseconds;
            internal bool ClockUnavailable;
            internal ulong? ReadySequence, ReadyEventSequence;
        }

        private const float PollInterval = .30f;
        private readonly Uri url;
        private readonly HttpClient http;
        private readonly string battleId, contentHash, battleContentHash, bearer;
        private readonly string presentationArchiveId;
        private readonly bool localIsHost;
        private readonly SpectatorSession spectator;
        internal bool IsSpectator => spectator != null;
        internal SpectatorState SpectatorState => spectator?.Current;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private ReplayBattleSession replay;
        internal bool IsReplay => replay != null;
        internal ReplayBattleSession Replay => replay;
        private Dictionary<string, BattleCatalogData.HeroRow> heroes;
        internal BattleMonsterCatalog Monsters {get;private set;}
        private Task<Update> request;
        private Update openingActions;
        private float nextPoll;
        private bool disposed;
        private ulong? readySequence, readyEventSequence;
        private double clockSampleTime;
        internal BattleSnapshot Snapshot { get; private set; }
        internal IReadOnlyList<BattleFlowEvent> OpeningArtifactEvents { get; private set; } = Array.Empty<BattleFlowEvent>();
        internal BattleOnlinePlayers Players { get; set; }
        internal bool Submitting { get; private set; }
        internal int? LatencyMilliseconds { get; private set; }
        internal bool Healthy { get; private set; } = true;
        internal bool Terminated { get; private set; }
        internal bool ClockUnavailable { get; private set; }
        internal BattleTurnClockView Clock { get; private set; }
        internal double ClockElapsed => Math.Max(0d, Time.realtimeSinceStartupAsDouble - clockSampleTime);
        internal OnlineBattleMode Mode { get; }
        internal OnlineBattleMode PresentationMode=>IsReplay?(replay.Data.IsDungeon?OnlineBattleMode.Dungeon:replay.Data.IsTower?OnlineBattleMode.Tower:OnlineBattleMode.MockArena):IsSpectator?OnlineBattleMode.MockArena:Mode;
        internal bool HasOnlineHeader=>PresentationMode!=OnlineBattleMode.Dungeon;
        internal bool CanSubmit => !IsReplay && !IsSpectator && Healthy && !Terminated && !Submitting && openingActions == null && Snapshot?.Outcome == BattleOutcome.InProgress &&
            Snapshot.GetUnit(Snapshot.CurrentActorId)?.Slot.Side == BattleSide.Ally;

        internal BattleOnlineSession(Uri endpoint, string roomId, string battleId, string contentHash,
            string bearer, bool localIsHost, OnlineBattleMode mode, string battleContentHash)
            : this(endpoint, roomId, battleId, contentHash, bearer, localIsHost, mode, battleContentHash, null) { }

        internal BattleOnlineSession(Uri endpoint, string roomId, string battleId, string contentHash,
            string bearer, bool localIsHost, OnlineBattleMode mode, string battleContentHash, CurrentPresentation presentation)
        {
            if (endpoint == null || !endpoint.IsAbsoluteUri) throw new ArgumentException("Invalid battle endpoint.");
            if (string.IsNullOrWhiteSpace(roomId) || string.IsNullOrWhiteSpace(battleId) ||
                string.IsNullOrWhiteSpace(contentHash) || string.IsNullOrWhiteSpace(bearer))
                throw new ArgumentException("Battle invitation is incomplete.");
            Mode = mode;
            presentationArchiveId = presentation?.ArchiveId ?? "";
            this.battleContentHash = battleContentHash ?? contentHash;
            string room = Uri.EscapeDataString(roomId);
            string route = mode switch
            {
                OnlineBattleMode.MockArena => "/api/arena/rooms/" + room + "/battle",
                OnlineBattleMode.Tower => "/api/arena/tower/battles/" + room,
                OnlineBattleMode.Dungeon => "/api/dungeons/battles/" + room,
                OnlineBattleMode.ArtifactTrial => "/api/battle-preview/rooms/" + room,
                OnlineBattleMode.Replay => "/readonly-replay",
                _ => throw new ArgumentOutOfRangeException(nameof(mode))
            };
            url = new Uri(endpoint, route);
            this.battleId = battleId;
            this.contentHash = contentHash;
            this.bearer = bearer;
            this.localIsHost = localIsHost;
            http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = !endpoint.IsLoopback });
        }

        internal static BattleOnlineSession ForReplay(BattleReplayData data)=>new BattleOnlineSession(
            new Uri("http://replay.invalid"),data.BattleId,data.BattleId,data.ContentHash,"readonly",true,OnlineBattleMode.Replay,data.CatalogHash)
            {replay=new ReplayBattleSession(data)};

        internal bool StepReplay(int direction,bool presenting)
        {
            if(disposed||Terminated||!IsReplay)return false;
            try
            {
                var snapshot=replay.Step(direction,presenting);
                if(snapshot==null)return false;
                Snapshot=ReadSnapshot(snapshot);
                return true;
            }
            catch(Exception error)when(error is InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
            {Healthy=false;Terminated=true;replay.Fail();return false;}
        }

        private BattleOnlineSession(SpectatorSession spectator)
        {
            var current = spectator?.Current;
            if (current?.Phase != "battle" || current.Battle == null)
                throw new InvalidOperationException("A current observed battle is required.");
            this.spectator = spectator;
            Mode = OnlineBattleMode.Spectator;
            localIsHost = true; // Public observers always keep the authoritative host on the left.
            battleId = current.DraftId;
            contentHash = battleContentHash = current.ContentHash;
            presentationArchiveId = current.PresentationArchiveId;
        }

        internal static BattleOnlineSession ForSpectator(SpectatorSession spectator) => new BattleOnlineSession(spectator);

        internal async Task<(JObject Payload, double SentAt, double ReceivedAt)> FetchOpeningAsync(CancellationToken token)
        {
            if(IsReplay){token.ThrowIfCancellationRequested();return ((JObject)replay.Data.Frames[0]["update"],0,0);}
            if (IsSpectator)
            {
                token.ThrowIfCancellationRequested();
                // The BP owner already fetched this current state. Do not consume a second
                // cursor or replay historical turn/artifact events when joining mid-match.
                var payload = (JObject)spectator.Current.Battle.DeepClone();
                payload["events"] = new JArray();
                payload["snapshotReset"] = true;
                double now = Time.realtimeSinceStartupAsDouble;
                return (payload, now, now);
            }
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
            return await FetchResponseAsync(null, 0, cancellation.Token);
        }

        internal void BindMonsters(TextAsset asset)
        {
            if(Snapshot!=null)throw new InvalidOperationException("Monster rules must be selected before opening the battle.");
            if(!asset)throw new ArgumentNullException(nameof(asset));
            Monsters=new BattleMonsterCatalog(JsonConvert.DeserializeObject<BattleMonsterCatalog.Data>(asset.text));
        }

        // asset（TextAsset）为当前配表原文，catalog（BattleCatalogData）为解析后的规则，
        // response（含 JObject 和两个 double 的元组）为开场响应与请求时间。返回 void，校验后初始化快照。
        internal void Open(TextAsset asset, BattleCatalogData catalog, (JObject Payload, double SentAt, double ReceivedAt) response)
        {
            using var hash = SHA256.Create();
            string canonical = asset.text.TrimStart('\ufeff').Replace("\r\n", "\n");
            string localHash = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(canonical))).Replace("-", "");
            string expectedCatalogHash = !IsReplay && (Mode == OnlineBattleMode.MockArena || IsSpectator)
                ? (string)response.Payload["catalogHash"] ?? battleContentHash : battleContentHash;
            bool matchesHash = string.Equals(localHash, expectedCatalogHash, StringComparison.OrdinalIgnoreCase);
#if UNITY_EDITOR
            if (IsReplay && replay.Data.Workspace) matchesHash = false;
#endif
            if (!matchesHash)
            {
                if (!IsReplay) throw new InvalidDataException("Client and server battle data differ.");
                if (!BattleReplayData.MatchesReplayCatalog(replay.Data.Detail["configuration"]?["catalog"], catalog))
                    throw new InvalidDataException("record.replay.archiveMismatch");
            }
            heroes = catalog.heroes.ToDictionary(row => row.id, StringComparer.Ordinal);
            if(IsReplay)
            {
                Snapshot=ReadSnapshot((JObject)replay.Data.Detail["initial"]);
                OpeningArtifactEvents=((JArray)replay.Data.Frames[0]["update"]["events"]).OfType<JObject>().Select(ReadEvent)
                    .Where(e=>e.Sequence<=Snapshot.LastEventSequence&&e.Kind==BattleFlowEventKind.ArtifactTriggered).ToArray();
                return;
            }
            var update = Decode(response, null, 0, false);
            if ((Mode == OnlineBattleMode.Tower || Mode == OnlineBattleMode.Dungeon) && !update.Reset && response.Payload["openingSnapshot"] is JObject initial)
            {
                var opening = ReadSnapshot(initial);
                if (opening.RulesVersion != update.Snapshot.RulesVersion ||
                    opening.Outcome != BattleOutcome.InProgress || opening.LastCommandSequence != 0 ||
                    opening.LastEventSequence >= update.Snapshot.LastEventSequence ||
                    !OpeningRosterMatches(opening,update))
                    throw new InvalidDataException("Opening battle state does not match the action history.");
                OpeningArtifactEvents = update.Events.Where(item => item.Sequence <= opening.LastEventSequence &&
                    item.Kind == BattleFlowEventKind.ArtifactTriggered).ToArray();
                update.Events = update.Events.Where(item => item.Sequence > opening.LastEventSequence).ToArray();
                openingActions = update;
                Snapshot = opening;
                return;
            }
            // 普通重连已直接采用最新快照，随包的历史触发不能再当作入场提示。
            OpeningArtifactEvents = IsSpectator || update.Snapshot.LastCommandSequence != 0 ? Array.Empty<BattleFlowEvent>() :
                update.Events.Where(item => item.Kind == BattleFlowEventKind.ArtifactTriggered).ToArray();
            Snapshot = update.Snapshot;
            ApplyClock(update);
        }

        private bool OpeningRosterMatches(BattleSnapshot opening,Update update)
        {
            var roster=opening.Units.ToDictionary(unit=>unit.InstanceId,StringComparer.Ordinal);
            if(Mode==OnlineBattleMode.Dungeon)
            {
                var defeated=new HashSet<string>(opening.Units.Where(unit=>!unit.IsAlive).Select(unit=>unit.InstanceId),StringComparer.Ordinal);
                var allies=opening.Units.Where(unit=>unit.Slot.Side==BattleSide.Ally).ToArray();
                var wave=opening.Wave;
                foreach(var item in update.Events.Where(item=>item.Sequence>opening.LastEventSequence))
                {
                    if(item.Kind==BattleFlowEventKind.UnitDefeated)defeated.Add(item.TargetId);
                    else if(item.Kind==BattleFlowEventKind.UnitRevived)defeated.Remove(item.TargetId);
                    else if(item.Kind==BattleFlowEventKind.UnitAdded)
                    {
                        var added=item.AddedUnit;
                        if(added==null || roster.ContainsKey(added.InstanceId) || !roster.TryGetValue(item.SourceId??"",out var source) ||
                            source.Slot.Side!=BattleSide.Enemy || defeated.Contains(source.InstanceId))return false;
                        var previous=roster.Values.FirstOrDefault(unit=>unit.Slot.Equals(added.Slot));
                        if(previous!=null)
                        {
                            if(!defeated.Contains(previous.InstanceId))return false;
                            roster.Remove(previous.InstanceId);
                        }
                        roster.Add(added.InstanceId,added);
                    }
                    else if(item.Kind==BattleFlowEventKind.WaveStarted)
                    {
                        if(item.Wave==null || item.WaveUnits==null || wave==null ||
                            item.Wave.Index!=wave.Index+1 || item.Wave.Count!=wave.Count ||
                            item.WaveUnits.Count(unit=>unit.Slot.Side==BattleSide.Ally)!=allies.Length ||
                            allies.Any(ally=>!item.WaveUnits.Any(unit=>unit.InstanceId==ally.InstanceId &&
                                unit.DefinitionId==ally.DefinitionId && unit.Slot.Equals(ally.Slot))))return false;
                        roster=item.WaveUnits.ToDictionary(unit=>unit.InstanceId,StringComparer.Ordinal);wave=item.Wave;
                        defeated=new HashSet<string>(item.WaveUnits.Where(unit=>!unit.IsAlive).Select(unit=>unit.InstanceId),StringComparer.Ordinal);
                    }
                }
                if(wave?.Index!=update.Snapshot.Wave?.Index || wave?.Count!=update.Snapshot.Wave?.Count)return false;
            }
            return roster.Count==update.Snapshot.Units.Count && roster.Values.All(unit=>
                update.Snapshot.GetUnit(unit.InstanceId) is BattleUnitSnapshot final &&
                final.DefinitionId==unit.DefinitionId && final.Slot.Equals(unit.Slot));
        }

        internal bool Submit(string skillId, string targetId, bool useSoulBurn)
        {
            if (disposed || !CanSubmit) return false;
            // If a read is already in flight, ignore its stale response. The new command response
            // or the subsequent cursor read supplies the complete authoritative result.
            Observe(request);
            var command = new JObject
            {
                ["battleId"] = battleId,
                ["rulesVersion"] = Snapshot.RulesVersion,
                ["sequence"] = Snapshot.LastCommandSequence + 1,
                ["commandId"] = Guid.NewGuid().ToString("N"),
                ["actorId"] = Snapshot.CurrentActorId, ["skillId"] = skillId, ["targetId"] = targetId,
                ["useSoulBurn"] = useSoulBurn, ["contentHash"] = contentHash
            };
            Submitting = true;
            request = SendAsync(command, Snapshot.LastEventSequence, lifetime.Token);
            return true;
        }

        internal Update Tick(bool canPoll, bool canReady = true)
        {
            if (disposed || Terminated) return null;
            if(IsReplay)
            {
                try
                {
                    var payload=replay.Tick(Time.unscaledDeltaTime,canPoll,canReady);
                    if(payload==null)return null;
                    var update=Read(payload,true,Snapshot.LastEventSequence);
                    if(update.Reset)throw new InvalidDataException("Invalid replay event tape.");
                    Snapshot=update.Snapshot;
                    return update;
                }
                catch(Exception error)when(error is InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
                {Healthy=false;Terminated=true;replay.Fail();return null;}
            }
            if (openingActions != null)
            {
                if (!canPoll) return null;
                var update = openingActions;
                openingActions = null;
                Snapshot = update.Snapshot;
                ApplyClock(update);
                return update;
            }
            if (request != null)
            {
                if (!request.IsCompleted) return null;
                var finished = request;
                request = null;
                Submitting = false;
                nextPoll = Time.unscaledTime + PollInterval;
                try
                {
                    var update = finished.GetAwaiter().GetResult();
                    Healthy = true;
                    if (update.Snapshot.LastEventSequence < Snapshot.LastEventSequence) return null;
                    Snapshot = update.Snapshot;
                    ApplyClock(update);
                    if (update.ReadySequence.HasValue)
                    {
                        readySequence = update.ReadySequence;
                        readyEventSequence = update.ReadyEventSequence;
                    }
                    return update;
                }
                catch (InvalidDataException)
                {
                    Healthy = false;
                    Terminated = true;
                    return null;
                }
                catch (IOException)
                {
                    Healthy = false;
                    nextPoll = Time.unscaledTime + 1f;
                }
            }
            if (request == null && canPoll && Time.unscaledTime >= nextPoll &&
                Snapshot.Outcome == BattleOutcome.InProgress)
            {
                bool needsReady = Mode == OnlineBattleMode.MockArena && canReady && (readySequence != Snapshot.LastCommandSequence || readyEventSequence != Snapshot.LastEventSequence);
                var ready = needsReady ? new JObject
                {
                    ["battleId"] = battleId, ["commandSequence"] = Snapshot.LastCommandSequence,
                    ["eventSequence"] = Snapshot.LastEventSequence, ["actorId"] = Snapshot.CurrentActorId
                } : null;
                request = SendAsync(ready, Snapshot.LastEventSequence, lifetime.Token, needsReady);
            }
            return null;
        }

        private void ApplyClock(Update update)
        {
            LatencyMilliseconds = update.LatencyMilliseconds;
            ClockUnavailable = update.ClockUnavailable;
            if (ClockUnavailable) { Healthy = false; Terminated = true; }
            Clock = update.Clock != null && update.Clock.CommandSequence == Snapshot.LastCommandSequence &&
                update.Clock.EventSequence == Snapshot.LastEventSequence && update.Clock.ActorId == Snapshot.CurrentActorId
                ? update.Clock : null;
            clockSampleTime = update.ClockSampleTime;
        }

        private sealed class PresentationPendingException : Exception { }

        // 给战斗命令与退出请求使用相同的身份和演出版本。request 为本局 HTTP 请求，返回 void。
        private void AddBattleHeaders(HttpRequestMessage request)
        {
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            if (presentationArchiveId.Length != 0) request.Headers.TryAddWithoutValidation("X-Astral-Presentation", presentationArchiveId);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        // token 来自暂停确认层。仅在服务端确认投降后返回 true，末次出招抢先结算时返回 false，通信失败留待重试。
        internal async Task<bool> SurrenderTowerAsync(CancellationToken token)
        {
            if (Mode != OnlineBattleMode.Tower || IsReplay || IsSpectator)
                throw new InvalidOperationException("Only a live tower battle can be surrendered.");
            if (Snapshot.Outcome != BattleOutcome.InProgress) return false;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
            deadline.CancelAfter(TimeSpan.FromSeconds(8));
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(url.AbsoluteUri + "/surrender"))
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
            AddBattleHeaders(message);
            using var response = await http.SendAsync(message, HttpCompletionOption.ResponseContentRead, deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            var payload = JObject.Parse(await response.Content.ReadAsStringAsync());
            deadline.Token.ThrowIfCancellationRequested();
            if (response.StatusCode == HttpStatusCode.Conflict && (string)payload["code"] == "tower_battle_finished")
                return false;
            if (response.StatusCode != HttpStatusCode.OK || payload["surrendered"]?.Type != JTokenType.Boolean ||
                !(bool)payload["surrendered"])
                throw new InvalidDataException("Tower surrender was not acknowledged.");
            return true;
        }

        private async Task<Update> SendAsync(JObject command, ulong cursor, CancellationToken token, bool ready = false)
        {
            try { return Decode(await FetchResponseAsync(command, cursor, token, ready), command, cursor, ready); }
            catch (PresentationPendingException)
            {
                var latest = Decode(await FetchResponseAsync(null, cursor, token), null, cursor, false);
                latest.Status = BattleCommandStatus.InvalidAction;
                latest.PresentationPending = true;
                return latest;
            }
        }

        private async Task<(JObject Payload, double SentAt, double ReceivedAt)> FetchResponseAsync(
            JObject command, ulong cursor, CancellationToken token, bool ready = false)
        {
            token.ThrowIfCancellationRequested();
            if (IsSpectator)
            {
                if (command != null || ready) throw new InvalidOperationException("A spectator cannot submit commands or readiness.");
                double observedAt = Time.realtimeSinceStartupAsDouble;
                var state = await spectator.ReadAsync(cursor, token);
                if (state.Phase != "battle" || state.Battle == null)
                    throw new InvalidDataException("The observed battle has ended or changed.");
                return (state.Battle, observedAt, Time.realtimeSinceStartupAsDouble);
            }
            string after = "?after=" + cursor.ToString(CultureInfo.InvariantCulture);
            string suffix = ready ? "/ready" + after : command == null ? after : "/commands";
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(8));
            using var request = new HttpRequestMessage(command == null ? HttpMethod.Get : HttpMethod.Post,
                new Uri(url.AbsoluteUri + suffix));
            if (command != null)
                request.Content = new StringContent(command.ToString(Formatting.None), Encoding.UTF8, "application/json");
            AddBattleHeaders(request);

            double sentAt = Time.realtimeSinceStartupAsDouble;
            try
            {
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, deadline.Token);
                deadline.Token.ThrowIfCancellationRequested();
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Gone)
                    throw new InvalidDataException("Battle room access has ended.");

                string json = await response.Content.ReadAsStringAsync();
                deadline.Token.ThrowIfCancellationRequested();
                if (response.StatusCode == HttpStatusCode.Conflict)
                {
                    JObject conflict = null;
                    try { conflict = JObject.Parse(json); }
                    catch (JsonException) { }
                    if (!ready && command != null && (string)conflict?["code"] == "battle_presentation_pending")
                        throw new PresentationPendingException();
                    if ((string)conflict?["code"] is "battle_content_mismatch" or "battle_changed" or "battle_presentation_changed")
                        throw new InvalidDataException("The battle version changed.");
                    if ((string)conflict?["code"] is "battle_not_started" or "dungeon_abandoned")
                        throw new InvalidDataException("The battle was cancelled or the seated player's lease expired.");
                }
                if (response.StatusCode == HttpStatusCode.ServiceUnavailable && json.Contains("battle_presentation_unavailable"))
                    throw new InvalidDataException("No signed battle presentation is deployed.");
                if (!response.IsSuccessStatusCode)
                    throw new IOException("Battle service did not respond.");
                double receivedAt = Time.realtimeSinceStartupAsDouble;
                try { return (JObject.Parse(json), sentAt, receivedAt); }
                catch (JsonException error) { throw new InvalidDataException("Battle service returned invalid data.", error); }
            }
            catch (OperationCanceledException error) when (!token.IsCancellationRequested)
            {
                throw new IOException("Battle service did not respond.", error);
            }
            catch (HttpRequestException error)
            {
                token.ThrowIfCancellationRequested();
                throw new IOException("Battle service did not respond.", error);
            }
        }

        private Update Decode((JObject Payload, double SentAt, double ReceivedAt) response, JObject command, ulong cursor, bool ready)
        {
            try
            {
                var update = Read(response.Payload, command == null || ready, cursor);
                update.ClockSampleTime = (response.SentAt + response.ReceivedAt) * .5d;
                update.LatencyMilliseconds = (int)Math.Round((response.ReceivedAt - response.SentAt) * 1000d);
                if (ready)
                {
                    update.ReadySequence = (ulong)command["commandSequence"];
                    update.ReadyEventSequence = (ulong)command["eventSequence"];
                }
                return update;
            }
            catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException or NullReferenceException)
            { throw new InvalidDataException("Battle service returned invalid data.", error); }
        }

        // state 为服务端或录像的快照对象，返回保留首帧规则版本的表现快照。未结束旧局允许续打，局内禁止切换规则。
        private BattleSnapshot ReadSnapshot(JObject state)
        {
            if (state == null || (string)state["battleId"] != battleId ||
                (uint?)state["rulesVersion"] is not uint expectedRules ||
                (IsReplay ? expectedRules != (uint)replay.Data.Detail["initial"]["rulesVersion"]
                          : !BattlePreviewFactory.SupportsRules(expectedRules)) ||
                (Snapshot != null && Snapshot.RulesVersion != expectedRules))
                throw new InvalidDataException("Battle identity or rules version changed.");
            BattleMode mode = ReadSnapshotMode(state["mode"], IsReplay, expectedRules);
            if (state["units"] is not JArray rows || rows.Count < 2 || rows.Count > 8 ||
                ((Mode == OnlineBattleMode.MockArena || IsSpectator) && rows.Count != 8))
                throw new InvalidDataException("Invalid battle formation size.");
            var frenzyToken = state["frenzy"];
            if(PresentationMode==OnlineBattleMode.Dungeon && (mode!=BattleMode.Pve || frenzyToken!=null && frenzyToken.Type!=JTokenType.Null))
                throw new InvalidDataException("A dungeon snapshot must retain its PvE rules.");
            if (frenzyToken != null && frenzyToken.Type != JTokenType.Null && frenzyToken.Type != JTokenType.Object)
                throw new InvalidDataException("Invalid battle frenzy shape.");
            var frenzy = ReadFrenzy(frenzyToken as JObject);
            var units = rows.OfType<JObject>().Select(row=>ReadUnit(row,frenzy?.Stage)).ToArray();
            if (units.Length != rows.Count || units.Select(unit => unit.InstanceId).Distinct(StringComparer.Ordinal).Count() != units.Length ||
                !ValidTeam(BattleSide.Ally) || !ValidTeam(BattleSide.Enemy))
                throw new InvalidDataException("Battle formation contains duplicate or missing positions.");

            bool ValidTeam(BattleSide side)
            {
                var positions = units.Where(unit => unit.Slot.Side == side).Select(unit => unit.Slot.Position).ToArray();
                return positions.Length > 0 && positions.Distinct().Count() == positions.Length;
            }
            var outcome = Outcome(ReadEnum<BattleOutcome>(state["outcome"]));
            var actor = (string)state["currentActorId"];
            if (outcome == BattleOutcome.InProgress && !units.Any(unit => unit.InstanceId == actor && unit.IsAlive))
                throw new InvalidDataException("The current battle actor is unavailable.");
            return BattlePresentationWire.Snapshot(battleId, expectedRules,
                (ulong)state["lastCommandSequence"], (ulong)state["lastEventSequence"], (int)state["turnNumber"], actor, outcome,
                (int)state[localIsHost ? "allySoul" : "enemySoul"], (int)state[localIsHost ? "enemySoul" : "allySoul"], units, frenzy: frenzy, mode: mode,
                wave: ReadWave(state["wave"]));
        }

        private BattleWaveSnapshot ReadWave(JToken token)
        {
            if(token==null || token.Type==JTokenType.Null)return null;
            if(PresentationMode!=OnlineBattleMode.Dungeon || token is not JObject row ||
                row["index"]?.Type!=JTokenType.Integer || row["count"]?.Type!=JTokenType.Integer ||
                row["id"]?.Type!=JTokenType.String || row["isBoss"]?.Type!=JTokenType.Boolean)
                throw new InvalidDataException("Invalid dungeon wave shape.");
            try{return new BattleWaveSnapshot((int)row["index"],(int)row["count"],(string)row["id"],(bool)row["isBoss"]);}
            catch(Exception error)when(error is ArgumentException or OverflowException)
            {throw new InvalidDataException("Invalid dungeon wave counters.",error);}
        }

        private Update Read(JObject root, bool hasContentHash, ulong cursor)
        {
            if (hasContentHash && !string.Equals((string)root["contentHash"], contentHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Battle catalog changed while the match was active.");
            var snapshot = ReadSnapshot(root["snapshot"] as JObject);
            var events = ((JArray)root["events"]).OfType<JObject>().Select(ReadEvent)
                .Where(item => item.Sequence > cursor).ToArray();
            bool gap = false;
            ulong next = cursor;
            foreach (var item in events)
            {
                if (item.Sequence != ++next) { gap = true; break; }
            }
            var update = new Update
            {
                Snapshot = snapshot,
                Reset = (bool?)root["snapshotReset"] == true || gap || next != snapshot.LastEventSequence,
                Status = ReadOptional<BattleCommandStatus>(root["status"])
            };
            update.Events = update.Reset ? Array.Empty<BattleFlowEvent>() : events;
            if (root["clock"] is JObject clock)
            {
                update.Clock = clock.ToObject<BattleTurnClockView>();
                update.ClockUnavailable = update.Clock == null || (int?)clock["protocolVersion"] != BattleTurnClockView.CurrentProtocolVersion ||
                    clock["deadlineUnixMilliseconds"] == null || clock["commandSequence"] == null || clock["eventSequence"] == null ||
                    update.Clock.DecisionSeconds < 5 || update.Clock.DecisionSeconds > 120 ||
                    update.Clock.ServerNowUnixMilliseconds <= 0 || string.IsNullOrWhiteSpace(update.Clock.ActorId);
            }
            else update.ClockUnavailable = (Mode == OnlineBattleMode.MockArena || IsSpectator) && snapshot.Outcome == BattleOutcome.InProgress;
            return update;
        }

        internal static BattleContribution ReadContribution(JToken totals) =>
            totals==null ? default : new BattleContribution((long)totals["damage"], (long)totals["damageTaken"],
                (long)totals["healing"], (int)totals["kills"], (int)totals["debuffs"], (int)totals["buffs"],
                (int)totals["revives"], (int)totals["firstTurn"]);

        // 读取服务端单位数据 row 和当前狂热阶段 frenzy，返回 BattleUnitSnapshot。旧录像可省略强化和觉醒等级。
        private BattleUnitSnapshot ReadUnit(JObject row,BattleFrenzyStage frenzy=null)
        {
            bool monster=!heroes.TryGetValue((string)row["definitionId"], out var hero);
            string definitionId=(string)row["definitionId"];
            bool slime=definitionId=="preview.slime";
            if(monster && (PresentationMode!=OnlineBattleMode.Dungeon || !slime && Monsters==null ||
                slime && (string)row["nameKey"]!="battle.preview.slime"))
                throw new InvalidDataException("Battle service selected an unknown combatant.");
            var slot = row["slot"];
            var form = row["form"];
            var contribution = ReadContribution(row["contribution"]);
            var element=ReadEnum<BattleElement>(row["element"]);
            var position=new BattleSlot(Side(ReadEnum<BattleSide>(slot["side"])),(int)slot["position"]);
            var body=new BattleUnitForm((string)form["id"],(string)form["presentationId"],form["skillIds"].Values<string>());
            var stats=new BattleStats((int)row["stats"]["attack"], (int)row["stats"]["maxHealth"],
                    (int)row["stats"]["defense"], (int)row["stats"]["speed"], (int)row["stats"]["critChanceBp"],
                    (int)row["stats"]["critDamageBp"], (int)row["stats"]["effectivenessBp"], (int)row["stats"]["effectResistanceBp"]);
            var cooldowns=((JObject)row["cooldowns"]).Properties().ToDictionary(item=>item.Name,item=>(int)item.Value,StringComparer.Ordinal);
            var statuses=((JArray)row["statuses"]).OfType<JObject>().Select(ReadStatus).ToArray();
            if(monster)
            {
                if(position.Side!=BattleSide.Enemy || slime && element==BattleElement.Light || row["resource"]!=null && row["resource"].Type!=JTokenType.Null)
                    throw new InvalidDataException("Invalid dungeon monster state.");
                MonsterDefinition definition;
                if(slime)
                {
                    if(body.Id!="preview" || body.PresentationId!="slime" || !body.SkillIds.SequenceEqual(new[]{BattlePreviewFactory.SlimeSkillId}))
                        throw new InvalidDataException("The preview monster form changed.");
                    definition=new MonsterDefinition(definitionId,(string)row["nameKey"],element,body);
                }
                else
                {
                    try{definition=Monsters.GetDefinition(definitionId);}
                    catch(ArgumentException error){throw new InvalidDataException("Battle service selected an unregistered monster.",error);}
                    var expected=definition.InitialForm;
                    if(definition.NameKey!=(string)row["nameKey"] || definition.Element!=element || expected.Id!=body.Id ||
                        expected.PresentationId!=body.PresentationId || !expected.SkillIds.SequenceEqual(body.SkillIds) ||
                        cooldowns.Keys.Any(key=>!expected.SkillIds.Contains(key)))
                        throw new InvalidDataException("Battle service changed the registered monster definition.");
                }
                return BattlePresentationWire.Monster((string)row["instanceId"],definition,
                    (int)row["level"],ReadOptional<MonsterRank>(row["monsterRank"]),position,stats,
                    (int)row["currentHealth"],(int)row["readinessBp"],cooldowns,statuses,(int)row["injuryAmount"],(int)row["openingAttackBonus"],
                    (bool?)row["isExtinct"]??false,(bool?)row["lethalProtectionConsumed"]??false,contribution,frenzy);
            }
            var ranks=(row["skillRanks"] as JObject)?.Properties()
                .ToDictionary(item=>item.Name,item=>(int)item.Value,StringComparer.Ordinal);
            // 旧快照缺少实例觉醒数，沿用未觉醒提示，不能用预览目录的六觉替代。
            var awakening = row["awakenings"];
            if (awakening != null && (awakening.Type != JTokenType.Integer || (long)awakening < 0 || (long)awakening > 6))
                throw new InvalidDataException("Invalid battle hero awakening count.");
            return BattlePresentationWire.Unit((string)row["instanceId"],hero,(int)row["level"],element,position,body,stats,
                (int)row["currentHealth"], (int)row["readinessBp"],
                cooldowns,statuses,(int?)(row["resource"] as JObject)?["amount"] ?? 0,
                (int)row["injuryAmount"], (int)row["openingAttackBonus"], (bool?)row["isExtinct"] ?? false,
                (bool?)row["lethalProtectionConsumed"] ?? false, contribution, frenzy, ranks, (int?)awakening ?? 0);
        }

        private static BattleFrenzySnapshot ReadFrenzy(JObject row)
        {
            if(row==null)return null;
            try{return BattlePresentationWire.Frenzy((string)row["profileId"],(int)row["completedTurns"],Stage(row["stage"] as JObject),Stage(row["nextStage"] as JObject));}
            catch(Exception error)when(error is ArgumentException||error is InvalidCastException||error is FormatException||error is OverflowException)
            {throw new InvalidDataException("Invalid battle frenzy snapshot.",error);}
            static BattleFrenzyStage Stage(JObject value)=>value==null?null:BattlePresentationWire.FrenzyStage((int)value["stage"],(int)value["completedTurnThreshold"],(int)value["attackBonusBp"],(int)value["effectivenessBonusBp"],(int)value["maximumHealthReductionBp"],(int)value["healingReductionBp"],(int)value["barrierReductionBp"]);
        }

        private static BattleStatusSnapshot ReadStatus(JObject row) => row == null ? null : BattlePresentationWire.Status(
            ReadEnum<BattleStatusKind>(row["kind"]), (int)row["remainingTurns"], (int)row["strength"],
            (string)row["sourceId"], (ulong)row["instanceId"]);

        // row 为 JObject 对局或回放事件，返回 BattleFlowEvent。旧记录缺失的独立追加标记保持 false。
        private BattleFlowEvent ReadEvent(JObject row)
        {
            var side = ReadOptional<BattleSide>(row["side"]);
            var outcome = ReadOptional<BattleOutcome>(row["outcome"]);
            var kind=ReadEnum<BattleFlowEventKind>(row["kind"]);
            var wave=ReadWave(row["wave"]);
            BattleUnitSnapshot added=null;
            BattleUnitSnapshot[] waveUnits=null;
            if(kind==BattleFlowEventKind.UnitAdded)
            {
                if(PresentationMode!=OnlineBattleMode.Dungeon || row["addedUnit"] is not JObject newUnit)
                    throw new InvalidDataException("A joined unit must contain its complete dungeon state.");
                added=ReadUnit(newUnit);
                if(added.Slot.Side!=BattleSide.Enemy || heroes.ContainsKey(added.DefinitionId) || !added.IsAlive || added.InstanceId!=(string)row["targetId"])
                    throw new InvalidDataException("Invalid joined dungeon unit.");
            }
            if(kind==BattleFlowEventKind.WaveStarted)
            {
                if(wave==null || row["waveUnits"] is not JArray units || units.Count<2 || units.Count>8 || (int)row["amount"]!=wave.Index)
                    throw new InvalidDataException("A wave change must contain its complete dungeon formation.");
                waveUnits=units.OfType<JObject>().Select(unit=>ReadUnit(unit)).ToArray();
                if(waveUnits.Length!=units.Count || waveUnits.Select(u=>u.InstanceId).Distinct(StringComparer.Ordinal).Count()!=waveUnits.Length ||
                    waveUnits.Select(u=>u.Slot).Distinct().Count()!=waveUnits.Length ||
                    !waveUnits.Any(u=>u.Slot.Side==BattleSide.Ally && u.IsAlive) ||
                    !waveUnits.Any(u=>u.Slot.Side==BattleSide.Enemy && !heroes.ContainsKey(u.DefinitionId) && u.IsAlive))
                    throw new InvalidDataException("Invalid dungeon wave formation.");
            }
            return BattlePresentationWire.Event((ulong)row["sequence"], (int)row["turnNumber"],
                kind, (string)row["sourceId"], (string)row["targetId"], (int)row["amount"],
                (string)row["skillId"], (string)row["presentationId"], ReadEnum<BattleActionOrigin>(row["origin"]),
                ReadOptional<BattleStatusKind>(row["statusKind"]), ReadStatus(row["status"] as JObject),
                side.HasValue ? Side(side.Value) : null, outcome.HasValue ? Outcome(outcome.Value) : null,
                ReadEnum<BattleHitKind>(row["hitKind"]), ReadOptional<BattleEffectRejection>(row["effectRejection"]),
                (bool)row["useSoulBurn"], (int?)row["remainingHealth"], (int?)row["maximumHealth"],
                (bool?)row["immortalityPreventedLethalDamage"] ?? false, (int?)row["cooldownReduction"] ?? 0,
                addedUnit:added,wave:wave,waveUnits:waveUnits, calculatedHealing:(int?)row["calculatedHealing"] ?? 0,
                isAdditionalDamage:(bool?)row["isAdditionalDamage"] ?? false);
        }

        private BattleSide Side(BattleSide side) => localIsHost ? side :
            side == BattleSide.Ally ? BattleSide.Enemy : BattleSide.Ally;

        private BattleOutcome Outcome(BattleOutcome outcome) => localIsHost ? outcome : outcome switch
        {
            BattleOutcome.AllyVictory => BattleOutcome.EnemyVictory,
            BattleOutcome.EnemyVictory => BattleOutcome.AllyVictory,
            _ => outcome
        };

        // Strict baseline for the legacy-mode regression: compatibility is not applied yet.
        private static BattleMode ReadSnapshotMode(JToken token, bool isReplay, uint rulesVersion)
        {
            const uint modeIntroducedAt = 22;
            if (ReferenceEquals(token, null) && isReplay && rulesVersion < modeIntroducedAt)
                return BattleMode.Pve;
            return ReadEnum<BattleMode>(token);
        }

        private static T? ReadOptional<T>(JToken token) where T : struct, Enum =>
            token == null || token.Type == JTokenType.Null ? null : ReadEnum<T>(token);

        private static T ReadEnum<T>(JToken token) where T : struct, Enum =>
            token != null && Enum.TryParse<T>(token.ToString(), true, out var value) && Enum.IsDefined(typeof(T), value)
                ? value : throw new InvalidDataException("Unknown battle enum value.");

        private static void Observe(Task task)
        {
            if (task != null)
                _ = task.ContinueWith(failed => { _ = failed.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            lifetime.Cancel();
            replay?.Dispose();
            spectator?.Dispose();
            http?.Dispose();
            lifetime.Dispose();
            Observe(request);
            request = null;
        }
    }
}
