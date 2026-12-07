using BdoComboSetup.Core.Dialogs;
using BdoComboSetup.Core.Notifications;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;

namespace BdoComboSetup.Views.Controls;

/// <summary>
/// The centered dialog layer of the window: a dimmed scrim over the whole window and a <see cref="MessageCard"/> in the middle.
/// It is shown by <see cref="ShowAsync"/> and answers with the button the user chose. One dialog at a time (the queue of the
/// Core's dialog service guarantees it). Keys: Escape cancels, Enter activates the default button (unless a button has the
/// focus, which then takes the key), Tab and Shift+Tab stay inside the card. The scrim takes the clicks and does nothing.
/// When the dialog closes, the focus returns to the element that had it before.
/// </summary>
public sealed partial class DialogHost : UserControl
{
    /// <summary>The share of the window height the body may take before it scrolls.</summary>
    private const double BodyShareOfHeight = 0.5;

    /// <summary>The smallest height the body keeps, even in a short window.</summary>
    private const double MinBodyHeight = 160;

    /// <summary>The space kept free above and below the card, so it never touches the window edges.</summary>
    private const double CardVerticalMargin = 48;

    /// <summary>The order in which a button is chosen when the requested default button is not shown.</summary>
    private static readonly DialogResult[] FallbackDefaultOrder = [DialogResult.Primary, DialogResult.Secondary, DialogResult.Cancel];

    /// <summary>The answer of the dialog on screen; null when no dialog is open.</summary>
    private TaskCompletionSource<DialogResult>? _completion;

    /// <summary>The answer the Enter key gives: the requested default button, or the first button shown.</summary>
    private DialogResult _defaultChoice;

    /// <summary>The button that is focused when the dialog opens.</summary>
    private Button? _defaultButton;

    /// <summary>The body of the dialog on screen: its height is limited so a long body scrolls.</summary>
    private ScrollViewer? _body;

    /// <summary>The element that had the keyboard focus before the dialog opened; it gets the focus back when the dialog closes.</summary>
    private Control? _focusBeforeOpen;

    public DialogHost()
    {
        InitializeComponent();
        Visibility = Visibility.Collapsed;
        KeyDown += OnKeyDown;
        SizeChanged += (_, _) => ApplySizeLimits();
    }

    /// <summary>True while a dialog is on screen.</summary>
    public bool IsOpen => _completion is not null;

    /// <summary>
    /// Shows the dialog over the window and completes with the chosen button. Throws when a dialog is already open, or when the
    /// host is not in the window yet; the dialog service turns both into a Cancel.
    /// </summary>
    public Task<DialogResult> ShowAsync(DialogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (IsOpen)
        {
            throw new InvalidOperationException("A dialog is already open; the dialog queue shows one at a time.");
        }

        if (XamlRoot is null)
        {
            throw new InvalidOperationException("The dialog host is not in the window yet.");
        }

        _focusBeforeOpen = FocusManager.GetFocusedElement(XamlRoot) as Control;
        Card.Severity = ToSeverity(request.Severity);
        Card.Title = request.Title;
        Card.Message = request.Message ?? string.Empty;
        _body = request.Content is null
            ? null
            : new ScrollViewer
            {
                Content = request.Content,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            };
        Card.Body = _body;
        Card.Actions = BuildActions(request);
        ApplySizeLimits();

        var completion = new TaskCompletionSource<DialogResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _completion = completion;
        Visibility = Visibility.Visible;

        // The default button takes the focus once the card has been laid out (the buttons do not exist as laid out elements yet).
        DispatcherQueue.TryEnqueue(() =>
        {
            if (IsOpen && _defaultButton is { } button)
            {
                button.Focus(FocusState.Keyboard);
            }
        });
        return completion.Task;
    }

    /// <summary>Maps the kind of a notification to the icon and tint of the card.</summary>
    private static MessageSeverity ToSeverity(NotificationKind kind) => kind switch
    {
        NotificationKind.Success => MessageSeverity.Success,
        NotificationKind.Warning => MessageSeverity.Warning,
        NotificationKind.Error => MessageSeverity.Error,
        _ => MessageSeverity.Information,
    };

    /// <summary>
    /// The buttons of the card, right aligned: cancel, secondary, primary (the primary at the far right, as in Windows dialogs).
    /// A button whose text is null is not built. Sets the default button; null when the request has no button at all.
    /// </summary>
    private StackPanel? BuildActions(DialogRequest request)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var buttons = new Dictionary<DialogResult, Button>();
        AddButton(row, buttons, DialogResult.Cancel, request.CancelText, request);
        AddButton(row, buttons, DialogResult.Secondary, request.SecondaryText, request);
        AddButton(row, buttons, DialogResult.Primary, request.PrimaryText, request);
        if (buttons.Count == 0)
        {
            _defaultButton = null;
            return null;
        }

        _defaultChoice = buttons.ContainsKey(request.DefaultButton)
            ? request.DefaultButton
            : FallbackDefaultOrder.First(choice => buttons.ContainsKey(choice));
        _defaultButton = buttons[_defaultChoice];
        return row;
    }

    /// <summary>
    /// Adds one button to the row. The primary is the accent button, or the critical-colored one when the action is destructive;
    /// the others are the standard buttons. Clicking a button answers the dialog with its choice.
    /// </summary>
    private void AddButton(StackPanel row, Dictionary<DialogResult, Button> buttons, DialogResult choice, string? text, DialogRequest request)
    {
        if (text is null)
        {
            return;
        }

        var button = new Button { Content = text, MinWidth = 96 };
        if (choice == DialogResult.Primary && request.IsPrimaryDestructive)
        {
            button.Background = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
            button.Foreground = (Brush)Application.Current.Resources["TextOnAccentFillColorPrimaryBrush"];
        }
        else if (choice == DialogResult.Primary)
        {
            button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        }

        button.Click += (_, _) => Finish(choice);
        buttons[choice] = button;
        row.Children.Add(button);
    }

    /// <summary>
    /// Closes the dialog with the answer: the layer collapses, the focus goes back to the element it had, and the caller's task
    /// completes. Does nothing when no dialog is open (a second click or key after the answer).
    /// </summary>
    private void Finish(DialogResult result)
    {
        var completion = _completion;
        if (completion is null)
        {
            return;
        }

        _completion = null;
        _defaultButton = null;
        _body = null;
        Visibility = Visibility.Collapsed;
        Card.Body = null;
        Card.Actions = null;

        var restore = _focusBeforeOpen;
        _focusBeforeOpen = null;
        if (restore is { IsLoaded: true })
        {
            restore.Focus(FocusState.Programmatic);
        }

        completion.SetResult(result);
    }

    /// <summary>
    /// Escape cancels. Enter activates the default button, unless a button has the focus: that button takes the key itself.
    /// Tab moves to the next control of the card, Shift+Tab to the previous one. Handled events of the content (an open
    /// drop-down, for example) never reach this handler.
    /// </summary>
    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!IsOpen)
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Escape:
                Finish(DialogResult.Cancel);
                e.Handled = true;
                break;
            case VirtualKey.Enter when FocusManager.GetFocusedElement(XamlRoot) is not Button:
                Finish(_defaultChoice);
                e.Handled = true;
                break;
            case VirtualKey.Tab:
                MoveFocus(IsShiftDown());
                e.Handled = true;
                break;
        }
    }

    /// <summary>
    /// Moves the focus to the next (or previous) tab stop of the card, wrapping at the ends. A focus outside the card (it should not
    /// happen) goes to the first stop, or the last one for Shift+Tab.
    /// </summary>
    private void MoveFocus(bool backwards)
    {
        var stops = new List<Control>();
        CollectTabStops(Card, stops);
        if (stops.Count == 0)
        {
            return;
        }

        var focused = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
        var index = stops.FindIndex(stop => IsWithin(focused, stop));
        var next = index < 0
            ? (backwards ? stops.Count - 1 : 0)
            : (index + (backwards ? -1 : 1) + stops.Count) % stops.Count;
        stops[next].Focus(FocusState.Keyboard);
    }

    /// <summary>The enabled tab stops under the element, in visual order. A tab stop's own children are not listed separately.</summary>
    private void CollectTabStops(DependencyObject parent, List<Control> stops)
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is Control { IsTabStop: true, IsEnabled: true } control && IsShown(control))
            {
                stops.Add(control);
            }
            else
            {
                CollectTabStops(child, stops);
            }
        }
    }

    /// <summary>True when the element and all its ancestors up to the card are not collapsed.</summary>
    private bool IsShown(DependencyObject element)
    {
        for (var current = element; current is not null && !ReferenceEquals(current, Card); current = VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement { Visibility: Visibility.Collapsed })
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True when the node is the ancestor itself or one of its descendants.</summary>
    private static bool IsWithin(DependencyObject? node, DependencyObject ancestor)
    {
        for (var current = node; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True while a Shift key is held down.</summary>
    private static bool IsShiftDown() =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift) & CoreVirtualKeyStates.Down) == CoreVirtualKeyStates.Down;

    /// <summary>
    /// Keeps the body inside the window: the body scrolls once it takes more than half of the window height, and the card keeps a
    /// margin above and below. The card's own height limit is the fallback when the body is short.
    /// </summary>
    private void ApplySizeLimits()
    {
        if (ActualHeight <= 0)
        {
            return;
        }

        Card.MaxHeight = Math.Max(MinBodyHeight, ActualHeight - CardVerticalMargin);
        if (_body is not null)
        {
            _body.MaxHeight = Math.Max(MinBodyHeight, ActualHeight * BodyShareOfHeight);
        }
    }
}
