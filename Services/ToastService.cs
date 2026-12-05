namespace Compute.Services;

public enum ToastKind
{
    Success,
    Info,
    Error
}

public sealed record ToastItem(Guid Id, ToastKind Kind, string Message);

public sealed class ToastService : IDisposable
{
    private const int DefaultSuccessMs = 4000;
    private const int DefaultErrorMs = 5000;
    private const int MaxVisibleToasts = 4;

    private readonly List<ToastItem> _toasts = new();
    private readonly Dictionary<Guid, CancellationTokenSource> _timers = new();

    public IReadOnlyList<ToastItem> Toasts => _toasts;

    public event Action? OnChange;

    public void ShowSuccess(string message, int durationMs = DefaultSuccessMs) =>
        Show(ToastKind.Success, message, durationMs);

    public void ShowInfo(string message, int durationMs = DefaultSuccessMs) =>
        Show(ToastKind.Info, message, durationMs);

    public void ShowError(string message, int durationMs = DefaultErrorMs) =>
        Show(ToastKind.Error, message, durationMs);

    public void Dismiss(Guid id)
    {
        if (_timers.Remove(id, out var cts))
        {
            cts.Cancel();
            cts.Dispose();
        }

        var removed = _toasts.RemoveAll(t => t.Id == id);
        if (removed > 0)
        {
            OnChange?.Invoke();
        }
    }

    private void Show(ToastKind kind, string message, int durationMs)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        while (_toasts.Count >= MaxVisibleToasts)
        {
            Dismiss(_toasts[0].Id);
        }

        var id = Guid.NewGuid();
        _toasts.Add(new ToastItem(id, kind, message));

        var cts = new CancellationTokenSource();
        _timers[id] = cts;
        _ = AutoDismissAsync(id, Math.Max(1500, durationMs), cts.Token);

        OnChange?.Invoke();
    }

    private async Task AutoDismissAsync(Guid id, int durationMs, CancellationToken token)
    {
        try
        {
            await Task.Delay(durationMs, token);
            if (!token.IsCancellationRequested)
            {
                Dismiss(id);
            }
        }
        catch (OperationCanceledException) { }
    }

    public void Dispose()
    {
        foreach (var cts in _timers.Values)
        {
            cts.Cancel();
            cts.Dispose();
        }
        _timers.Clear();
        _toasts.Clear();
    }
}
