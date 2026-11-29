using System.Text.Json;
using System.Text.Json.Serialization;
using AstralOath.Server.Summon;

namespace AstralOath.Server.Attendance;

internal sealed record AttendanceReward(int Day, string ItemId, int Quantity, int Rarity, string Name, string Icon, string Description,
    [property: JsonIgnore] string Kind);
internal sealed record AttendancePage(DateOnly ServiceDay, int Cycle, int ClaimedDays, int ConsecutiveDays,
    bool CanClaim, AttendanceReward[] Rewards);
internal sealed record AttendanceClaim(DateOnly ServiceDay);

internal static class MerurinCalendar
{
    private sealed record Item(string Id, int Rarity, string Kind, string Name, string Icon, string Description);
    private sealed record Day(string ItemId, int Quantity);
    private sealed record Calendar(Item[] Items, Day[] Days);
    internal static readonly AttendanceReward[] Rewards = Load();

    private static AttendanceReward[] Load()
    {
        using var stream = typeof(MerurinCalendar).Assembly.GetManifestResourceStream("AstralOath.MerurinCalendar")
            ?? throw new InvalidDataException("Missing Merurin attendance configuration.");
        var calendar = JsonSerializer.Deserialize<Calendar>(stream, JsonSerializerOptions.Web);
        if (calendar?.Days is not { Length: 28 } || calendar.Items is not { Length: > 0 })
            throw new InvalidDataException("Merurin's calendar requires 28 days.");
        var items = calendar.Items.ToDictionary(i => i.Id, StringComparer.Ordinal);
        return calendar.Days.Select((day, index) =>
        {
            if (!items.TryGetValue(day.ItemId, out var item) || day.Quantity is < 1 or > 1_000_000_000 || item.Rarity is < 1 or > 5 ||
                string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Icon) || string.IsNullOrWhiteSpace(item.Description) ||
                item.Kind is not ("material" or "currency") ||
                (item.Kind == "currency" && !SummonStore.MailCurrencyKeys.Contains(item.Id)))
                throw new InvalidDataException($"Invalid Merurin reward for day {index + 1}.");
            return new AttendanceReward(index + 1, item.Id, day.Quantity, item.Rarity, item.Name, item.Icon, item.Description, item.Kind);
        }).ToArray();
    }
}
