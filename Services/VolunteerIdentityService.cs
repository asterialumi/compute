using Microsoft.JSInterop;

namespace Compute.Services;

/// <summary>
/// Provides the browser's persistent anonymous volunteer ID (localStorage vol-xxxx)
/// so volunteering, cosmetic job ownership, and presence share one source of truth.
/// </summary>
public sealed class VolunteerIdentityService
{
    private readonly IJSRuntime _js;
    private string? _cachedLabel;

    public VolunteerIdentityService(IJSRuntime js)
    {
        _js = js;
    }

    public async Task<string> GetVolunteerLabelAsync()
    {
        if (!string.IsNullOrWhiteSpace(_cachedLabel))
        {
            return _cachedLabel;
        }

        try
        {
            var label = await _js.InvokeAsync<string>("computeBridge.getOrCreateVolunteerLabel");
            if (!string.IsNullOrWhiteSpace(label))
            {
                _cachedLabel = label;
                return label;
            }
        }
        catch { }

        _cachedLabel = $"vol-{Guid.NewGuid().ToString("N")[..4]}";
        return _cachedLabel;
    }
}
