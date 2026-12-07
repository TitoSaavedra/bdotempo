using BdoComboSetup.Core.Notifications;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BdoComboSetup.Views.Controls;

/// <summary>
/// Picks the card of a notification: the template with the accent button when the notification has an action, the plain one
/// otherwise. A MessageCard's action slot collapses only when it is null, so the two cases need two templates (a plain card
/// would keep a gap under its text). Both templates are set in the window's resources.
/// </summary>
public sealed class NotificationTemplateSelector : DataTemplateSelector
{
    /// <summary>The card of a notification without an action.</summary>
    public DataTemplate? PlainTemplate { get; set; }

    /// <summary>The card of a notification with an action button.</summary>
    public DataTemplate? ActionTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item) => Choose(item);

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) => Choose(item);

    private DataTemplate Choose(object item)
    {
        var template = item is NotificationItem { ActionLabel: not null } ? ActionTemplate : PlainTemplate;
        return template ?? throw new InvalidOperationException("The notification card templates are not set in XAML.");
    }
}
