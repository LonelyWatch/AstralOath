using System.Text.Json;
using System.Text.Json.Serialization;
using MySqlConnector;

namespace AstralOath.Server.Foundation;

// 仅保留已提交操作涉及的目录键、选项和数值。不得传入请求体、自由文本或登录凭据。
internal sealed record AuditChange(long Before, long After)
{
    // before、after 为 long 类型的成交前后值。返回 AuditChange?，相同则为空。
    internal static AuditChange? Between(long before, long after) => before == after ? null : new(before, after);
}

internal sealed record AuditResult(
    string? Hero = null, string? FromHero = null, string[]? Heroes = null,
    string? Artifact = null, string[]? Artifacts = null, string? Slot = null,
    int? Count = null, bool? Enabled = null, int? Skill = null, long? GoldSpent = null,
    AuditChange? Level = null, AuditChange? Experience = null, AuditChange? Stars = null,
    AuditChange? Awakening = null, AuditChange? SkillRank = null, AuditChange? Imprint = null,
    AuditChange? Gold = null, AuditChange? Enhancement = null, AuditChange? LimitBreaks = null);

internal static class OperationAudit
{
    private static readonly JsonSerializerOptions ResultJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    // 复用 MySqlConnection connection 和 MySqlTransaction? transaction。string operation 是操作键，
    // string actorType、actorId 为主体类型与编号，string? subjectType、subjectId 指定对象，string? clientEventId 仅供事件去重。
    // CancellationToken token 控制取消，AuditResult? result 是已核定的可选结果。返回 Task，等待写入完成。
    internal static async Task Record(MySqlConnection connection, MySqlTransaction? transaction, string operation,
        string actorType, string actorId, string? subjectType, string? subjectId, string? clientEventId,
        CancellationToken token, AuditResult? result = null)
    {
        using var command = new MySqlCommand("""
            INSERT INTO game_operation_audit
                (operation, actor_type, actor_id, subject_type, subject_id, client_event_id, occurred_at, result_json)
            VALUES (@operation, @actorType, @actorId, @subjectType, @subjectId, @event, UTC_TIMESTAMP(6), @result);
            """, connection, transaction);
        command.Parameters.AddWithValue("@operation", operation);
        command.Parameters.AddWithValue("@actorType", actorType);
        command.Parameters.AddWithValue("@actorId", actorId);
        command.Parameters.AddWithValue("@subjectType", subjectType);
        command.Parameters.AddWithValue("@subjectId", subjectId);
        command.Parameters.AddWithValue("@event", clientEventId);
        command.Parameters.AddWithValue("@result", result == null ? DBNull.Value : JsonSerializer.Serialize(result, ResultJson));
        try { await command.ExecuteNonQueryAsync(token); }
        catch (MySqlException error) when (clientEventId is not null && error.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            // Only client observation IDs participate in deduplication.
        }
    }
}
