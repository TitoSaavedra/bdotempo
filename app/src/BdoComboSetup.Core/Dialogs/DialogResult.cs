namespace BdoComboSetup.Core.Dialogs;

/// <summary>The answer of a dialog: the button the user chose. Escape and any failure to show the dialog give Cancel.</summary>
public enum DialogResult
{
    Primary,
    Secondary,
    Cancel,
}
