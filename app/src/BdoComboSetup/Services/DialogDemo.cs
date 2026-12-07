using BdoComboSetup.Core.Dialogs;
using BdoComboSetup.Core.Notifications;
using Microsoft.UI.Xaml.Controls;

namespace BdoComboSetup.Services;

/// <summary>
/// Demo only (--demo-dialog): opens one sample dialog when the window starts, to check the look of the centered dialog on screen.
/// Its body is two selectable rows built in code, like the character list of the real dialog, with a primary and a cancel button.
/// The character names are demo data; the texts come from the resources.
/// </summary>
public static class DialogDemo
{
    /// <summary>Shows the sample dialog. Its answer is returned, so a caller can log it; the demo does nothing else with it.</summary>
    public static Task<DialogResult> ShowAsync(DialogService dialogs, ResourceLocalizer localizer)
    {
        var rows = new StackPanel { Spacing = 8 };
        var names = new[] { "Demo Shai", "Demo Tamer" };
        for (var i = 0; i < names.Length; i++)
        {
            rows.Children.Add(new RadioButton
            {
                Content = names[i],
                GroupName = "DemoDialogRows",
                IsChecked = i == 0,
            });
        }

        return dialogs.ShowAsync(new DialogRequest(
            NotificationKind.Information,
            localizer.Get("Dialog.Demo.Title"),
            Message: localizer.Get("Dialog.Demo.Message"),
            Content: rows,
            PrimaryText: localizer.Get("Dialog.Demo.Primary"),
            CancelText: localizer.Get("Dialog.Demo.Cancel")));
    }
}
