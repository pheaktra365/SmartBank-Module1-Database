using System.Text.Json;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Entities;

namespace SmartBank.Application.Services;

public class AuditService : IAuditService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly IUnitOfWork _uow;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public AuditService(IUnitOfWork uow, ICurrentUser currentUser, IClock clock)
    {
        _uow = uow;
        _currentUser = currentUser;
        _clock = clock;
    }

    public Task LogAsync(string action, string entity, string? entityId, object? oldValue = null,
        object? newValue = null, CancellationToken ct = default) =>
        _uow.AuditLogs.AddAsync(new AuditLog
        {
            UserId = _currentUser.UserId,
            Action = action,
            Entity = entity,
            EntityId = entityId,
            OldValue = oldValue is null ? null : JsonSerializer.Serialize(oldValue, Json),
            NewValue = newValue is null ? null : JsonSerializer.Serialize(newValue, Json),
            Ip = _currentUser.IpAddress,
            CreatedAt = _clock.Now
        }, ct);
}
