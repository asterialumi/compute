using Microsoft.JSInterop;

namespace Compute.Services;

/// <summary>
/// Visibility-aware periodic poller: skips ticks while the tab is hidden by default
/// (or keeps ticking when <c>runWhileHidden</c> is enabled), refreshes immediately when
/// the tab becomes visible, and prevents overlapping runs.
/// </summary>
public sealed class VisibilityPoller : IAsyncDisposable
{
    private readonly IJSRuntime _js;
    private readonly SemaphoreSlim _runLock = new(1, 1);

    private DotNetObjectReference<VisibilityPoller>? _selfRef;
    private int? _visibilityHandle;
    private PeriodicTimer? _timer;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private Func<Task>? _callback;
    private volatile bool _isVisible = true;
    private bool _runWhileHidden;
    private bool _disposed;

    public VisibilityPoller(IJSRuntime js)
    {
        _js = js;
    }

    public async Task StartAsync(TimeSpan interval, Func<Task> onTick, bool runImmediately = false, bool runWhileHidden = false)
    {
        if (_disposed) return;

        await StopAsync();

        _callback = onTick;
        _runWhileHidden = runWhileHidden;
        _cts = new CancellationTokenSource();
        _selfRef = DotNetObjectReference.Create(this);

        try
        {
            _isVisible = await _js.InvokeAsync<bool>("computeBridge.isDocumentVisible");
            _visibilityHandle = await _js.InvokeAsync<int>("computeBridge.registerVisibilityHandler", _selfRef);
        }
        catch
        {
            _isVisible = true;
        }

        if (runImmediately && (_isVisible || _runWhileHidden))
        {
            await RunSafelyAsync();
        }

        var token = _cts.Token;
        _timer = new PeriodicTimer(interval);
        _loopTask = RunLoopAsync(_timer, token);
    }

    private async Task RunLoopAsync(PeriodicTimer timer, CancellationToken token)
    {
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                if ((_isVisible || _runWhileHidden) && !token.IsCancellationRequested)
                {
                    await RunSafelyAsync();
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    [JSInvokable]
    public async Task OnVisibilityChanged(bool isVisible)
    {
        var becameVisible = !_isVisible && isVisible;
        _isVisible = isVisible;

        if (becameVisible && !_disposed && _cts is { IsCancellationRequested: false })
        {
            await RunSafelyAsync();
        }
    }

    private async Task RunSafelyAsync()
    {
        if (_disposed || _callback == null) return;
        if (!await _runLock.WaitAsync(0)) return;

        try
        {
            if (!_disposed && _cts is { IsCancellationRequested: false })
            {
                await _callback();
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            _runLock.Release();
        }
    }

    public async Task StopAsync()
    {
        _cts?.Cancel();

        if (_timer != null)
        {
            _timer.Dispose();
            _timer = null;
        }

        if (_loopTask != null)
        {
            try { await _loopTask; } catch { }
            _loopTask = null;
        }

        _cts?.Dispose();
        _cts = null;

        if (_visibilityHandle.HasValue)
        {
            var handle = _visibilityHandle.Value;
            _visibilityHandle = null;
            try
            {
                await _js.InvokeVoidAsync("computeBridge.unregisterVisibilityHandler", handle);
            }
            catch { }
        }

        _selfRef?.Dispose();
        _selfRef = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await StopAsync();
        _runLock.Dispose();
    }
}
