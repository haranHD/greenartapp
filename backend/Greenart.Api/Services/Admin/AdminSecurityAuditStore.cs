using System.Collections.Concurrent;
using Greenart.Api.Contracts.Responses;

namespace Greenart.Api.Services.Admin;

public interface IAdminSecurityAuditStore
{
    void Record(string action, string summary, Guid? actorUserId = null, Guid? entityId = null);
    IReadOnlyList<AdminAuditEntryDto> GetRecent(int maxCount = 200);
}

public sealed class AdminSecurityAuditStore : IAdminSecurityAuditStore
{
    private const int MaxEntries = 500;
    private readonly ConcurrentQueue<AdminAuditEntryDto> _entries = new();

    public void Record(string action, string summary, Guid? actorUserId = null, Guid? entityId = null)
    {
        _entries.Enqueue(new AdminAuditEntryDto
        {
            Id = $"sec-{Guid.NewGuid():N}",
            EntityType = "Security",
            EntityId = entityId ?? actorUserId ?? Guid.Empty,
            Action = action,
            Detail = summary,
            ActorUserId = actorUserId,
            TimestampUtc = DateTime.UtcNow
        });

        while (_entries.Count > MaxEntries && _entries.TryDequeue(out _))
        {
        }
    }

    public IReadOnlyList<AdminAuditEntryDto> GetRecent(int maxCount = 200) =>
        _entries
            .OrderByDescending(e => e.TimestampUtc)
            .Take(Math.Clamp(maxCount, 1, MaxEntries))
            .ToList();
}
