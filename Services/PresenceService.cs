using Compute.Models;
using Microsoft.Extensions.Logging;
using Supabase.Postgrest;

namespace Compute.Services;

/// <summary>
/// Maintains this browser's volunteer presence heartbeat (every 30s, even while the tab is hidden)
/// and polls online_volunteers (every 10s while visible) through VisibilityPoller.
/// </summary>
public sealed class PresenceService : IAsyncDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);

    private readonly Supabase.Client _db;
    private readonly VolunteerIdentityService _identityService;
    private readonly VisibilityPoller _countPoller;
    private readonly VisibilityPoller _heartbeatPoller;
    private readonly ILogger<PresenceService> _logger;

    private bool _started;
    private bool _disposed;

    public int? OnlineCount { get; private set; }
    public int ChangeSequence { get; private set; }

    public event Action? OnChange;

    public PresenceService(
        Supabase.Client db,
        VolunteerIdentityService identityService,
        VisibilityPoller countPoller,
        VisibilityPoller heartbeatPoller,
        ILogger<PresenceService> logger)
    {
        _db = db;
        _identityService = identityService;
        _countPoller = countPoller;
        _heartbeatPoller = heartbeatPoller;
        _logger = logger;
    }

    public async Task EnsureStartedAsync()
    {
        if (_started || _disposed) return;
        _started = true;

        await _heartbeatPoller.StartAsync(
            HeartbeatInterval,
            SendHeartbeatAsync,
            runImmediately: true,
            runWhileHidden: true);

        await _countPoller.StartAsync(
            PollInterval,
            FetchOnlineCountAsync,
            runImmediately: true);
    }

    private async Task SendHeartbeatAsync()
    {
        if (_disposed) return;

        try
        {
            var label = await _identityService.GetVolunteerLabelAsync();
            // Client sends only volunteer_label; the database trigger stamps last_seen.
            await _db.From<VolunteerPresence>().Upsert(
                new VolunteerPresence { VolunteerLabel = label },
                new QueryOptions { Returning = QueryOptions.ReturnType.Minimal });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Presence heartbeat failed.");
        }
    }

    private async Task FetchOnlineCountAsync()
    {
        if (_disposed) return;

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
        await _heartbeatPoller.DisposeAsync();
        await _countPoller.DisposeAsync();
    }
}
