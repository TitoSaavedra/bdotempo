using BdoComboSetup.Core.Dialogs;
using BdoComboSetup.Core.Logging;
using BdoComboSetup.Views.Controls;

namespace BdoComboSetup.Services;

/// <summary>
/// The app's centered dialogs. The requests go through the Core's <see cref="DialogQueue"/>, so two never overlap: the second
/// waits until the first is answered. The answers are shown by the <see cref="DialogHost"/> of the main window, which the window
/// attaches with <see cref="Attach"/>. A request made before the host is attached, or a dialog that cannot be shown, counts as
/// Cancel and is logged, so nothing is decided by accident.
/// </summary>
public sealed class DialogService : IDialogService
{
    private readonly AppLogger _logger;
    private readonly DialogQueue _queue;

    /// <summary>The host of the main window that draws the dialogs. Null until the window attaches it.</summary>
    private DialogHost? _host;

    public DialogService(AppLogger logger)
    {
        _logger = logger;
        _queue = new DialogQueue(PresentAsync);
    }

    /// <summary>Gives the service the host of the main window. Called once, from the window's constructor.</summary>
    public void Attach(DialogHost host) => _host = host;

    /// <summary>Queues the dialog; it completes with the button the user chose, once the dialogs before it have been answered.</summary>
    public Task<DialogResult> ShowAsync(DialogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _logger.Debug("dialog.requested", "Dialog requested", new Dictionary<string, object?>
        {
            ["severity"] = request.Severity.ToString(),
            ["host_attached"] = _host is not null,
        });
        return _queue.ShowAsync(request);
    }

    /// <summary>Shows one dialog on the host and returns its answer. Runs only when the dialogs before it have been answered.</summary>
    private async Task<DialogResult> PresentAsync(DialogRequest request)
    {
        if (_host is null)
        {
            _logger.Warn("dialog.no_host", "The dialog host is not attached; the dialog counts as Cancel", new Dictionary<string, object?>
            {
                ["severity"] = request.Severity.ToString(),
            });
            return DialogResult.Cancel;
        }

        try
        {
            var result = await _host.ShowAsync(request);
            _logger.Info("dialog.closed", "Dialog closed", new Dictionary<string, object?>
            {
                ["severity"] = request.Severity.ToString(),
                ["result"] = result.ToString(),
            });
            return result;
        }
        catch (InvalidOperationException ex)
        {
            _logger.Error("dialog.failed", "The dialog could not be shown; it counts as Cancel", ex, new Dictionary<string, object?>
            {
                ["severity"] = request.Severity.ToString(),
            });
            return DialogResult.Cancel;
        }
    }
}
