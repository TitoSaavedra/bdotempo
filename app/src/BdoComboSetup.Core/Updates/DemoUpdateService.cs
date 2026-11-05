using BdoComboSetup.Core.Logging;

namespace BdoComboSetup.Core.Updates;

/// <summary>
/// The update service of the demo mode. The check goes through the demo feed (no network). The download never fetches
/// anything: it shows a fake progress up to 40 % and waits until the user cancels, so no installer is downloaded or started.
/// </summary>
public sealed class DemoUpdateService(IUpdateService inner, AppLogger logger) : IUpdateService
{
    private readonly IUpdateService _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly AppLogger _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public Task<UpdateCheckResult> CheckAsync(UpdateTrigger trigger, CancellationToken cancellationToken) =>
        _inner.CheckAsync(trigger, cancellationToken);

    public async Task<UpdatePackage> DownloadAsync(ReleaseInfo release, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        _logger.Info("update.demo.download", "Demo download: fake progress only, nothing is downloaded");
        for (var step = 0; step <= 40; step += 4)
        {
            progress?.Report(step / 100.0);
            await Task.Delay(TimeSpan.FromMilliseconds(300), cancellationToken);
        }

        // The demo stops here; only the cancel button ends the wait (it raises OperationCanceledException).
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new OperationCanceledException(cancellationToken);
    }

    public void LaunchInstaller(UpdatePackage package) =>
        _logger.Info("update.demo.install", "Demo install: nothing is launched");
}
