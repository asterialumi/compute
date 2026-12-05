using Compute.Models;
using Microsoft.Extensions.Logging;
using Supabase.Postgrest;

namespace Compute.Services;

/// <summary>
/// Maintains this browser's volunteer presence heartbeat (every 30s) and polls
/// online_volunteers (every 10s) through the shared VisibilityPoller.
/// </summary>
public sealed class PresenceService : IAsyncDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);

    private readonly Supabase.Client _db;
    private readonly VolunteerIdentityService _identityService;
    private readonly VisibilityPoller _poller;
    private readonly ILogger<PresenceService> _logger;

    private DateTimeOffset? _lastHeartbeatUtc;
    private bool _started;
    private bool _disposed;

    public int? OnlineCount { get; private set; }
    public int ChangeSequence { get; private set; }

    public event Action? OnChange;

    public PresenceService(
        Supabase.Client db,
        VolunteerIdentityService identityService,
        VisibilityPoller poller,
        ILogger<PresenceService> logger)
    {
        _db = db;
        _identityService = identityService;
        _poller = poller;
        _logger = logger;
    }

    public async Task EnsureStartedAsync()
    {
        if (_started || _disposed) return;
        _started = true;

        await _poller.StartAsync(PollInterval, TickAsync, runImmediately: true);
    }

    private async Task TickAsync()
    {
        if (_disposed) return;

        var now = DateTimeOffset.UtcNow;
        if (!_lastHeartbeatUtc.HasValue || now - _lastHeartbeatUtc.Value >= HeartbeatInterval)
        {
            try
            {
                var label = await _identityService.GetVolunteerLabelAsync();
                // Client sends only volunteer_label; the database trigger stamps last_seen.
                await _db.From<VolunteerPresence>().Upsert(
                    new VolunteerPresence { VolunteerLabel = label },
                    new QueryOptions { Returning = QueryOptions.ReturnType.Minimal });
                _lastHeartbeatUtc = now;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Presence heartbeat failed.");
            }
        }

        try
        {
            var res = await _db.From<OnlineVolunteers>()
                .Select("online_count")
                .Get();

            var count = res.Models.FirstOrDefault()?.OnlineCount;
            if (count.HasValue && OnlineCount != count.Value)
            {
                if (OnlineCount.HasValue)
                {
                    ChangeSequence++;
                }

                OnlineCount = count.Value;
                OnChange?.Invoke();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Online volunteer count fetch failed.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _poller.DisposeAsync();
    }
}
