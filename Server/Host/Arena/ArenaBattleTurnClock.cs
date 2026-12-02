using AstralOath.Shared.Battle;

namespace AstralOath.Server.Arena;

// Persisted with the draft under the room's SQL lock. Explicit milliseconds keep
// transitions deterministic and testable without reading the wall clock here.
internal sealed class ArenaBattleTurnClock
{
    public ulong CommandSequence { get; set; }
    public ulong EventSequence { get; set; }
    public string ActorId { get; set; } = "";
    public long PresentationDeadlineUnixMilliseconds { get; set; }
    public long? DeadlineUnixMilliseconds { get; set; }
    public int DecisionSeconds { get; set; }
    public int PresentationWaitSeconds { get; set; }
    public bool HostReady { get; set; }
    public bool GuestReady { get; set; }
    public long CreatedAtUnixMilliseconds { get; set; }
    public long? HostReadyAtUnixMilliseconds { get; set; }
    public long? GuestReadyAtUnixMilliseconds { get; set; }

    public ArenaBattleTurnClock() { }

    public ArenaBattleTurnClock(ulong commandSequence, ulong eventSequence, string actorId,
        long now, int decisionSeconds, int presentationWaitSeconds)
    {
        CommandSequence = commandSequence;
        EventSequence = eventSequence;
        ActorId = actorId;
        CreatedAtUnixMilliseconds = now;
        DecisionSeconds = decisionSeconds;
        PresentationWaitSeconds = presentationWaitSeconds;
        PresentationDeadlineUnixMilliseconds = checked(now + presentationWaitSeconds * 1000L);
    }

    public bool Matches(ulong sequence, ulong events, string actor) =>
        CommandSequence == sequence && EventSequence == events && ActorId == actor;

    public bool Advance(long now)
    {
        if (DeadlineUnixMilliseconds.HasValue || now < PresentationDeadlineUnixMilliseconds) return false;
        DeadlineUnixMilliseconds = checked(PresentationDeadlineUnixMilliseconds + DecisionSeconds * 1000L);
        return true;
    }

    public bool Ready(bool host, ulong sequence, ulong events, string actor, long now)
    {
        if (!Matches(sequence, events, actor)) return false;
        bool advanced = Advance(now);
        if (host ? HostReady : GuestReady) return advanced;
        if (host) { HostReady = true; HostReadyAtUnixMilliseconds = now; }
        else { GuestReady = true; GuestReadyAtUnixMilliseconds = now; }
        if (!DeadlineUnixMilliseconds.HasValue && HostReady && GuestReady) DeadlineUnixMilliseconds = checked(now + DecisionSeconds * 1000L);
        return true;
    }

    public bool IsExpired(long now) => DeadlineUnixMilliseconds.HasValue && now >= DeadlineUnixMilliseconds.Value;

    public long TotalElapsed(long now) => Math.Max(0, now - (CreatedAtUnixMilliseconds > 0
        ? CreatedAtUnixMilliseconds : PresentationDeadlineUnixMilliseconds - PresentationWaitSeconds * 1000L));

    public long DecisionElapsed(bool host, long now)
    {
        long? ready = host ? HostReadyAtUnixMilliseconds : GuestReadyAtUnixMilliseconds;
        long? fallback = DeadlineUnixMilliseconds - DecisionSeconds * 1000L;
        return Math.Max(0, now - (ready ?? fallback ?? now));
    }

    public BattleTurnClockView View(long now) => new()
    {
        CommandSequence = CommandSequence, EventSequence = EventSequence, ActorId = ActorId,
        DecisionSeconds = DecisionSeconds, ServerNowUnixMilliseconds = now,
        DeadlineUnixMilliseconds = DeadlineUnixMilliseconds
    };
}
