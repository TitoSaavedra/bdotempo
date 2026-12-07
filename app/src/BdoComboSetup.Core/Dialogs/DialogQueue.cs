namespace BdoComboSetup.Core.Dialogs;

/// <summary>
/// Runs the dialog requests one after another: a request is handed to the presenter only when the previous one has been
/// answered, so two dialogs never overlap. The presenter is the UI side (it shows the dialog and completes with the answer);
/// a presenter that throws fails that request only, and the queue goes on with the next one.
/// Pure C#: it has no UI and no timers. Call it from the UI thread, like the presenter.
/// </summary>
public sealed class DialogQueue
{
    private readonly Func<DialogRequest, Task<DialogResult>> _present;
    private readonly Queue<PendingDialog> _pending = new();
    private bool _running;

    public DialogQueue(Func<DialogRequest, Task<DialogResult>> present)
    {
        _present = present ?? throw new ArgumentNullException(nameof(present));
    }

    /// <summary>Queues the request. It completes with the answer, once the dialogs before it have been answered.</summary>
    public Task<DialogResult> ShowAsync(DialogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var pending = new PendingDialog(request, new TaskCompletionSource<DialogResult>(TaskCreationOptions.RunContinuationsAsynchronously));
        _pending.Enqueue(pending);
        if (!_running)
        {
            _ = RunQueueAsync();
        }

        return pending.Completion.Task;
    }

    /// <summary>Presents the queued requests one by one until the queue is empty. Every failure is handed to its own request.</summary>
    private async Task RunQueueAsync()
    {
        _running = true;
        try
        {
            while (_pending.Count > 0)
            {
                var next = _pending.Dequeue();
                try
                {
                    next.Completion.SetResult(await _present(next.Request));
                }
                catch (Exception ex)
                {
                    next.Completion.SetException(ex);
                }
            }
        }
        finally
        {
            _running = false;
        }
    }

    private sealed record PendingDialog(DialogRequest Request, TaskCompletionSource<DialogResult> Completion);
}
