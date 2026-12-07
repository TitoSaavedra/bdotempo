using System.Diagnostics;
using BdoComboSetup.Core.Logging;
using Microsoft.UI.Xaml;

namespace BdoComboSetup.Services;

/// <summary>
/// Starts a new copy of the app and closes this one, so a language or folder change applies to every page. Used by the
/// restart warning of the Settings page.
/// </summary>
public static class AppRestarter
{
    /// <summary>Starts the copy and exits. Without a process path (should not happen) nothing is started and the app keeps running.</summary>
    public static void Restart(AppLogger logger)
    {
        var path = Environment.ProcessPath;
        logger.Info("app.restart_requested", "Restart requested by the settings", new Dictionary<string, object?>
        {
            ["can_restart"] = path is not null,
        });
        if (path is null)
        {
            return;
        }

        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        Application.Current.Exit();
    }
}
