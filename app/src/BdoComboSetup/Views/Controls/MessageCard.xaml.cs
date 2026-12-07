using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace BdoComboSetup.Views.Controls;

/// <summary>The kind of a message card: its icon glyph and tint (accent, green, amber or red).</summary>
public enum MessageSeverity
{
    Information,
    Success,
    Warning,
    Error,
}

/// <summary>
/// A reusable message card: a rounded glass card with a round severity icon, a title, an optional line of text
/// (<see cref="Message"/>, collapsed when empty), an optional progress bar (<see cref="ShowProgress"/>), an optional row of
/// actions (<see cref="Actions"/>) and an optional close button (<see cref="IsClosable"/>, <see cref="CloseRequested"/>).
/// The owner sets the texts (already localized) and the state; the control has no logic of its own about the message.
/// Its one resource is the accessible name of the close button.
/// </summary>
public sealed partial class MessageCard : UserControl
{
    public static readonly DependencyProperty SeverityProperty = DependencyProperty.Register(
        nameof(Severity),
        typeof(MessageSeverity),
        typeof(MessageCard),
        new PropertyMetadata(MessageSeverity.Information, OnSeverityChanged));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title),
        typeof(string),
        typeof(MessageCard),
        new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message),
        typeof(string),
        typeof(MessageCard),
        new PropertyMetadata(string.Empty, OnMessageChanged));

    public static readonly DependencyProperty IconGlyphProperty = DependencyProperty.Register(
        nameof(IconGlyph),
        typeof(string),
        typeof(MessageCard),
        new PropertyMetadata(null, OnIconGlyphChanged));

    public static readonly DependencyProperty ShowProgressProperty = DependencyProperty.Register(
        nameof(ShowProgress),
        typeof(bool),
        typeof(MessageCard),
        new PropertyMetadata(false));

    public static readonly DependencyProperty ProgressValueProperty = DependencyProperty.Register(
        nameof(ProgressValue),
        typeof(double),
        typeof(MessageCard),
        new PropertyMetadata(0.0));

    public static readonly DependencyProperty IsIndeterminateProperty = DependencyProperty.Register(
        nameof(IsIndeterminate),
        typeof(bool),
        typeof(MessageCard),
        new PropertyMetadata(false));

    public static readonly DependencyProperty ActionsProperty = DependencyProperty.Register(
        nameof(Actions),
        typeof(object),
        typeof(MessageCard),
        new PropertyMetadata(null, OnActionsChanged));

    public static readonly DependencyProperty BodyProperty = DependencyProperty.Register(
        nameof(Body),
        typeof(object),
        typeof(MessageCard),
        new PropertyMetadata(null, OnBodyChanged));

    public static readonly DependencyProperty IsClosableProperty = DependencyProperty.Register(
        nameof(IsClosable),
        typeof(bool),
        typeof(MessageCard),
        new PropertyMetadata(false));

    public MessageCard()
    {
        InitializeComponent();
        AutomationProperties.SetName(CloseButton, App.Services.Localizer.Get("MessageCard.CloseName"));
        ApplySeverity();
        ApplyMessage();
        ApplyBody();
        ApplyActions();
    }

    /// <summary>The kind of the message: the icon glyph (unless <see cref="IconGlyph"/> is set) and the icon tint.</summary>
    public MessageSeverity Severity
    {
        get => (MessageSeverity)GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    /// <summary>The bold line at the top of the card.</summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The optional secondary line under the title. Collapsed when empty.</summary>
    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    /// <summary>A Segoe Fluent Icons glyph for the icon. Null: the glyph of <see cref="Severity"/>.</summary>
    public string? IconGlyph
    {
        get => (string?)GetValue(IconGlyphProperty);
        set => SetValue(IconGlyphProperty, value);
    }

    /// <summary>Shows the progress bar under the message (for example while a download runs).</summary>
    public bool ShowProgress
    {
        get => (bool)GetValue(ShowProgressProperty);
        set => SetValue(ShowProgressProperty, value);
    }

    /// <summary>The progress of the bar, from 0 to 100.</summary>
    public double ProgressValue
    {
        get => (double)GetValue(ProgressValueProperty);
        set => SetValue(ProgressValueProperty, value);
    }

    /// <summary>True when the progress is unknown: the bar runs without a value.</summary>
    public bool IsIndeterminate
    {
        get => (bool)GetValue(IsIndeterminateProperty);
        set => SetValue(IsIndeterminateProperty, value);
    }

    /// <summary>
    /// The row of buttons at the bottom of the card: any content (the owner puts a primary button, subtle buttons, or a
    /// panel that switches between them). Collapsed when null.
    /// </summary>
    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }

    /// <summary>
    /// The body of the card: any content between the message and the actions (a list of rows, a text). Collapsed when null.
    /// It is named Body, not Content: a UserControl already has a Content property.
    /// </summary>
    public object? Body
    {
        get => GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }

    /// <summary>Shows the close (X) button at the top right. Its click raises <see cref="CloseRequested"/>.</summary>
    public bool IsClosable
    {
        get => (bool)GetValue(IsClosableProperty);
        set => SetValue(IsClosableProperty, value);
    }

    /// <summary>Raised when the close button is clicked. The card does not hide itself: the owner decides.</summary>
    public event EventHandler? CloseRequested;

    private void CloseButton_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);

    private static void OnSeverityChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((MessageCard)sender).ApplySeverity();

    private static void OnIconGlyphChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((MessageCard)sender).ApplyGlyph();

    private static void OnMessageChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((MessageCard)sender).ApplyMessage();

    private static void OnActionsChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((MessageCard)sender).ApplyActions();

    private void ApplySeverity()
    {
        var state = Severity switch
        {
            MessageSeverity.Success => "SuccessState",
            MessageSeverity.Warning => "WarningState",
            MessageSeverity.Error => "ErrorState",
            _ => "InformationState",
        };
        VisualStateManager.GoToState(this, state, false);
        ApplyGlyph();
    }

    private void ApplyGlyph() => IconFont.Glyph = IconGlyph ?? Severity switch
    {
        MessageSeverity.Success => "",
        MessageSeverity.Warning => "",
        MessageSeverity.Error => "",
        _ => "",
    };

    private void ApplyMessage() => MessageText.Visibility = string.IsNullOrEmpty(Message) ? Visibility.Collapsed : Visibility.Visible;

    private static void OnBodyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((MessageCard)sender).ApplyBody();

    private void ApplyBody() => BodyHost.Visibility = Body is null ? Visibility.Collapsed : Visibility.Visible;

    private void ApplyActions() => ActionsHost.Visibility = Actions is null ? Visibility.Collapsed : Visibility.Visible;
}
