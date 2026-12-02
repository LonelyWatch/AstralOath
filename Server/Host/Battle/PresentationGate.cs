using AstralOath.Server.Arena;

namespace AstralOath.Server.Battle;

internal static class PresentationGate
{
    internal const string Header = "X-Astral-Presentation";
    internal static string RequireClient(string known, string? declared)
    {
        if (!IsIdentity(known)) throw new ArenaProblem(503, "battle_presentation_unavailable");
        if (!IsIdentity(declared) || declared != known) throw new ArenaProblem(409, "battle_presentation_changed");
        return known;
    }
    internal static bool IsIdentity(string? value) => value is { Length: 32 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
