using System.Globalization;

namespace AstralOath.Server.BattleRecords;

internal static class BattleRecordRules
{
    internal static string Number(ulong id) => id == 0 ? throw new ArgumentOutOfRangeException(nameof(id)) : id.ToString("D8", CultureInfo.InvariantCulture);
    internal static int Limit(int? value) => value is null ? 20 : value is >= 1 and <= 50 ? value.Value : throw new ArgumentOutOfRangeException(nameof(value));
    internal static ulong? Cursor(string? value)
    {
        if (value is null) return null;
        if (value.Length == 0 || value.Any(c => c is < '0' or > '9') || !ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var result) || result == 0)
            throw new ArgumentException("Invalid record cursor.");
        return result;
    }
}
