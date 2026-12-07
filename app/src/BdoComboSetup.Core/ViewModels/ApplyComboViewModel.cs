using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using BdoComboSetup.Core.Assets;
using BdoComboSetup.Core.Characters;
using BdoComboSetup.Core.Confirmation;
using BdoComboSetup.Core.Combo;
using BdoComboSetup.Core.Game;
using BdoComboSetup.Core.Localization;
using BdoComboSetup.Core.Logging;
using BdoComboSetup.Core.Notifications;
using BdoComboSetup.Core.Operations;
using BdoComboSetup.Core.Search;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BdoComboSetup.Core.ViewModels;

/// <summary>
/// The "Apply combo" page: the character, the class and spec (each with its guide from the catalog), the working copy
/// of the guide (<see cref="Editor"/>), and saving, restoring and applying it to the character.
/// <para>
/// Applying is two steps. "Apply to character" runs a dry run and opens the review (the diff of the character file);
/// "Write to character" then writes it through the real applier, which takes a verified backup first. The write is
/// refused when the working copy changed after the review.
/// </para>
/// </summary>
public sealed partial class ApplyComboViewModel : ObservableObject
{
    private readonly ICombosCatalog _catalog;
    private readonly ICharacterSource _characters;
    private readonly WriteConfirmation _confirmation;
    private readonly IComboProfileStore _profiles;
    private readonly IComboApplier _applier;
    private readonly ILocalizer _localizer;
    private readonly CultureInfo _culture;
    private readonly AppLogger _logger;
    private readonly ClassSkillSource? _classSkills;
    private readonly Dictionary<(int ClassType, string SpecId), ComboEditorViewModel> _editors = new();

    /// <summary>The slot shown for each guide, so switching back to a class shows the same custom combo.</summary>
    private readonly Dictionary<(int ClassType, string SpecId), int> _selectedSlots = new();
    private ComboEditorViewModel? _observedEditor;
    private int _loadVersion;
    private bool _initialized;
    private Dictionary<string, CharacterEntry> _entries = new(StringComparer.Ordinal);

    /// <summary>The request that the open review was computed for, and its signature, to refuse a write after an edit.</summary>
    private ComboApplyRequest? _reviewedRequest;
    private string? _reviewedSignature;

    /// <summary>The pcid of the character chosen last. It is the preferred one when the characters are read, and it is saved when it changes.</summary>
    private string? _lastCharacterPcid;

    private readonly Action<string>? _rememberCharacter;
    private readonly GuideTexts? _guideTexts;
    private readonly CharacterComboReader? _currentCombo;
    private readonly INotificationService _notifications;

    /// <summary>The notification that shows the outcome of the last action. A new outcome replaces it.</summary>
    private Guid? _statusNoticeId;

    public ApplyComboViewModel(
        ICombosCatalog catalog,
        IAssetProvider assets,
        ICharacterSource characters,
        IComboProfileStore profiles,
        IComboApplier applier,
        WriteConfirmation confirmation,
        ILocalizer localizer,
        CultureInfo culture,
        AppLogger logger,
        INotificationService notifications,
        ClassSkillSource? classSkills = null,
        string? lastCharacterPcid = null,
        Action<string>? rememberCharacter = null,
        GuideTexts? guideTexts = null,
        CharacterComboReader? currentCombo = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(characters);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(applier);
        ArgumentNullException.ThrowIfNull(confirmation);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(notifications);

        _catalog = catalog;
        _notifications = notifications;
        _lastCharacterPcid = lastCharacterPcid;
        _rememberCharacter = rememberCharacter;
        _characters = characters;
        _confirmation = confirmation;
        _profiles = profiles;
        _applier = applier;
        _localizer = localizer;
        _culture = culture;
        _logger = logger;
        _classSkills = classSkills;
        _guideTexts = guideTexts;
        _currentCombo = currentCombo;

        Characters = new ObservableCollection<CharacterOption>();
        RosterCharacters = new ObservableCollection<CharacterOption>();
        Classes = new ObservableCollection<ClassOptionViewModel>(
            catalog.Classes.Select(info => new ClassOptionViewModel(info, culture, assets, option => SelectClassByUserAsync(option))));
        ClassChoices = catalog.Classes
            .Select(info => new ClassChoice(info.ClassType, info.Name.For(culture), () => assets.OpenClassIcon(info.ClassType), info.Name))
            .ToList();
        FilteredClasses = new ObservableCollection<ClassOptionViewModel>();
        RefreshClassFilter();
        Specs = new ObservableCollection<SpecOptionViewModel>();
        ReviewLines = new ObservableCollection<string>();
        ComboSlots = new ObservableCollection<ComboSlotOption>(
            Enumerable.Range(ComboProfileSlot.FirstSlot, ComboProfileSlot.SlotCount)
                .Select(slot => new ComboSlotOption(slot, localizer)));
        SelectedComboSlot = ComboSlots[0];
    }

    /// <summary>The characters that can be chosen (their game data is there), in the game's order. Filled by RefreshCharactersAsync.</summary>
    public ObservableCollection<CharacterOption> Characters { get; }

    /// <summary>Every character of the account, ready or not, in the game's order: the Settings list. Filled by RefreshCharactersAsync.</summary>
    public ObservableCollection<CharacterOption> RosterCharacters { get; }

    /// <summary>The characters without game data: listed, dimmed and never selectable. Filled by RefreshCharactersAsync.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnreadyCharacters), nameof(UnreadyText))]
    private IReadOnlyList<CharacterOption> _unreadyCharacters = [];

    public bool HasUnreadyCharacters => UnreadyCharacters.Count > 0;

    /// <summary>"2 personajes necesitan entrar una vez al juego", or the singular form.</summary>
    public string UnreadyText => UnreadyCharacters.Count == 1
        ? _localizer.Get("Apply.UnreadyOne")
        : _localizer.Format("Apply.UnreadyCount", UnreadyCharacters.Count);

    /// <summary>Every class that can be picked in the character editor (all classes with a guide, in classType order).</summary>
    public IReadOnlyList<ClassChoice> ClassChoices { get; }

    /// <summary>The account the character list comes from. Null when no account can be found.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveAccountText))]
    private string? _activeAccount;

    /// <summary>The label in the page header: the active account, or "No account found".</summary>
    public string ActiveAccountText => ActiveAccount is null
        ? _localizer.Get("Apply.NoAccount")
        : _localizer.Format("Apply.ActiveAccount", ActiveAccount);

    /// <summary>Why the character list is empty (no account, or no live character). Empty when there are characters.</summary>
    [ObservableProperty]
    private string _charactersMessage = string.Empty;

    /// <summary>Every class that has a guide, in classType order.</summary>
    public ObservableCollection<ClassOptionViewModel> Classes { get; }

    /// <summary>The class grid's quick filter text. Matches the class name in Spanish or English.</summary>
    [ObservableProperty]
    private string _classSearchText = string.Empty;

    /// <summary>The classes that match <see cref="ClassSearchText"/>, in classType order (the grid shows these).</summary>
    public ObservableCollection<ClassOptionViewModel> FilteredClasses { get; }

    partial void OnClassSearchTextChanged(string value) => RefreshClassFilter();

    /// <summary>True when the class grid's search matches no class (the grid shows the empty-state text).</summary>
    public bool NoClassMatches => FilteredClasses.Count == 0;

    private void RefreshClassFilter()
    {
        FilteredClasses.Clear();
        foreach (var option in SearchText.Filter(Classes, ClassSearchText, option => SearchFields.ForClass(option.Info)))
        {
            FilteredClasses.Add(option);
        }

        OnPropertyChanged(nameof(NoClassMatches));
    }

    /// <summary>
    /// The texts a character is searched by: its name and its class in both languages. The class comes from the catalog,
    /// so the search finds "Tamer" and "Domadora" alike whatever the UI language is.
    /// </summary>
    public IEnumerable<string?> CharacterSearchTexts(CharacterOption character)
    {
        ArgumentNullException.ThrowIfNull(character);
        var classInfo = character.ClassType is int classType
            ? Classes.FirstOrDefault(option => option.ClassType == classType)?.Info
            : null;
        return SearchFields.ForCharacter(character, classInfo);
    }

    /// <summary>The specs of the selected class. Each one has its own guide.</summary>
    public ObservableCollection<SpecOptionViewModel> Specs { get; }

    /// <summary>The ten custom combo slots of the selected guide, empty or filled.</summary>
    public ObservableCollection<ComboSlotOption> ComboSlots { get; }

    /// <summary>The slot the buttons save into, load from and delete.</summary>
    [ObservableProperty]
    private ComboSlotOption? _selectedComboSlot;

    /// <summary>The name the combo is saved with. Empty means "no name" (the slot shows "unnamed").</summary>
    [ObservableProperty]
    private string _comboName = string.Empty;

    /// <summary>Choosing another slot shows its name in the box, so saving without typing keeps the name.</summary>
    partial void OnSelectedComboSlotChanged(ComboSlotOption? value)
    {
        ComboName = value?.Name ?? string.Empty;
        var editor = Editor;
        if (editor is not null && value is not null)
        {
            _selectedSlots[(editor.ClassType, editor.SpecId)] = value.Slot;
        }
    }

    /// <summary>Chooses a slot from the page's slot picker.</summary>
    public void SelectComboSlot(ComboSlotOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        SelectedComboSlot = option;
    }

    /// <summary>The lines of the open review: one per changed slot, memo and quick slot.</summary>
    public ObservableCollection<string> ReviewLines { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRun), nameof(IsClassMismatch), nameof(ClassMismatchText))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(DryRunCommand))]
    private CharacterOption? _selectedCharacter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClassName), nameof(CanRun), nameof(IsClassMismatch), nameof(ClassMismatchText))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(DryRunCommand))]
    private ClassOptionViewModel? _selectedClass;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpecName))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(DryRunCommand))]
    private SpecOptionViewModel? _selectedSpec;

    /// <summary>The working copy of the selected guide. Null while loading or when the catalog has no guide for it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEditor), nameof(IsGuideMissing), nameof(ProfileStateText), nameof(CanRun))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(DryRunCommand), nameof(SaveProfileCommand), nameof(LoadProfileCommand), nameof(DeleteProfileCommand), nameof(RestoreBaseCommand))]
    private ComboEditorViewModel? _editor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGuideMissing))]
    private bool _isLoading;

    /// <summary>True while a dry run or a write is running. Every action waits for it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRun))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(DryRunCommand), nameof(ConfirmWriteCommand), nameof(CancelReviewCommand))]
    private bool _isBusy;

    /// <summary>Which parts of the combo are written. The three checkboxes of the write options.</summary>
    [ObservableProperty]
    private bool _includeCooldownBar = true;

    [ObservableProperty]
    private bool _includeMemos = true;

    [ObservableProperty]
    private bool _includeQuickSlots = true;

    /// <summary>True while the review of the character file is shown.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmWriteCommand), nameof(CancelReviewCommand))]
    private bool _isReviewOpen;

    /// <summary>The review summary: "no changes", or the number of changes. Empty when no review is open.</summary>
    [ObservableProperty]
    private string _reviewSummary = string.Empty;

    /// <summary>True when the review has changes that a write would make. A review without changes has no write button.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmWriteCommand))]
    private bool _reviewHasChanges;

    public bool HasEditor => Editor is not null;

    /// <summary>A spec is selected, its guide is not loading, and the catalog has no guide for it.</summary>
    public bool IsGuideMissing => !IsLoading && Editor is null && SelectedSpec is not null;

    /// <summary>A character and a guide are selected, and nothing is running.</summary>
    public bool CanRun => SelectedCharacter is not null && Editor is not null && !IsBusy && !IsClassMismatch;

    /// <summary>The selected character is of a known class that is not the class of the open rotation: nothing can be applied.</summary>
    public bool IsClassMismatch =>
        SelectedCharacter?.ClassType is int characterClass && SelectedClass is { } selectedClass && characterClass != selectedClass.ClassType;

    /// <summary>Tells why the apply buttons are off: the rotation is of another class than the character. Empty when they match.</summary>
    public string ClassMismatchText => IsClassMismatch
        ? _localizer.Format("Apply.ClassMismatch", SelectedCharacter!.Name, SelectedClass!.Name)
        : string.Empty;

    public string ClassName => SelectedClass?.Name ?? string.Empty;

    public string SpecName => SelectedSpec?.Label ?? string.Empty;

    /// <summary>
    /// Which copy is on screen: unsaved changes or the user's saved combo. Empty for the plain bdoclasshub guide (the source link
    /// already says it) and without a guide.
    /// </summary>
    public string ProfileStateText
    {
        get
        {
            if (Editor is null || (!Editor.HasUnsavedChanges && !Editor.HasSavedProfile))
            {
                return string.Empty;
            }

            return _localizer.Get(Editor.HasUnsavedChanges ? "Apply.StateUnsaved" : "Apply.StateSaved");
        }
    }

    /// <summary>
    /// Selects the startup class and spec, once. Without them the character's class is used, then the first class.
    /// The spec falls back to the first spec of the class.
    /// </summary>
    public async Task InitializeAsync(string? classSlug = null, string? specId = null)
    {
        if (_initialized)
        {
            await RefreshCharactersAsync();
            return;
        }

        _initialized = true;
        await RefreshCharactersAsync();
        ClassOptionViewModel? option = null;
        if (!string.IsNullOrWhiteSpace(classSlug))
        {
            option = Classes.FirstOrDefault(item => string.Equals(item.Slug, classSlug, StringComparison.OrdinalIgnoreCase));
        }

        if (option is null && SelectedCharacter?.ClassType is int classType)
        {
            option = Classes.FirstOrDefault(item => item.ClassType == classType);
        }

        option ??= Classes.FirstOrDefault();
        if (option is null)
        {
            _logger.Warn("apply.catalog.empty", "The combo catalog has no classes with a guide");
            return;
        }

        // The character chosen before stays when it is of the class; otherwise the first character of the class is chosen.
        if (SelectedCharacter?.ClassType != option.ClassType)
        {
            var character = Characters.FirstOrDefault(item => item.ClassType == option.ClassType);
            if (character is not null)
            {
                SelectedCharacter = character;
            }
        }

        await SelectClassAsync(option, specId);
    }

    /// <summary>
    /// Reloads the characters of the active account (the account can change in the settings, and a name or class can change
    /// in the editor). Only the characters with game data can be chosen; the others are in <see cref="RosterCharacters"/>.
    /// The selected character is kept when it is still there; its class follows it when it changed.
    /// </summary>
    public async Task RefreshCharactersAsync()
    {
        string? account = null;
        IReadOnlyList<CharacterEntry> entries = [];
        try
        {
            account = _characters.ActiveAccount();
            if (account is not null)
            {
                // On the UI thread: the names come from the resource loader, which is used from the UI thread only.
                entries = _characters.Load(account);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("apply.characters.failed", "The characters could not be read", ex);
            ShowStatus(NotificationKind.Error, "Apply.StatusCharactersFailed");
        }

        var previous = SelectedCharacter?.Pcid ?? _lastCharacterPcid;
        ActiveAccount = account;
        _entries = entries.ToDictionary(entry => entry.Pcid, StringComparer.Ordinal);
        // The selectable list is filled first: the roster's change event (the Settings list and its count) reads both lists.
        var roster = entries.Select(entry => new CharacterOption(entry.Name, entry.Pcid, entry.ClassType, entry.HasGameData)).ToList();
        Characters.Clear();
        foreach (var option in roster.Where(option => option.HasGameData))
        {
            Characters.Add(option);
        }

        RosterCharacters.Clear();
        foreach (var option in roster)
        {
            RosterCharacters.Add(option);
        }

        UnreadyCharacters = roster.Where(option => !option.HasGameData).ToList();
        CharactersMessage = account is null
            ? _localizer.Get("Apply.NoAccount")
            : Characters.Count == 0 ? _localizer.Get("Apply.NoCharacters") : string.Empty;

        var kept = Characters.FirstOrDefault(item => item.Pcid == previous) ?? Characters.FirstOrDefault();
        SelectedCharacter = kept;
        if (kept is not null && kept.Pcid != previous && kept.ClassType is int classType)
        {
            var target = Classes.FirstOrDefault(item => item.ClassType == classType);
            if (target is not null && !ReferenceEquals(target, SelectedClass))
            {
                await SelectClassAsync(target);
            }
        }

        _logger.Info("apply.characters.refreshed", "Character list refreshed", new Dictionary<string, object?>
        {
            ["characters"] = RosterCharacters.Count,
            ["selectable"] = Characters.Count,
            ["account_found"] = account is not null,
        });
    }

    /// <summary>What the editor starts from for a character: the resolved name and class, and where each one comes from.</summary>
    public CharacterEntry? EntryOf(CharacterOption option) => _entries.GetValueOrDefault(option.Pcid);

    /// <summary>
    /// Forgets the names and classes the user set for the active account (for example the result of an old scan), so the
    /// characters go back to the game data. Only the app's characters.json is written.
    /// </summary>
    /// <returns>How many characters were reset, or -1 when there is no account.</returns>
    public int ResetCharacterOverrides()
    {
        var account = ActiveAccount ?? _characters.ActiveAccount();
        if (account is null)
        {
            ShowStatus(NotificationKind.Warning, "Apply.StatusCharacterNoAccount");
            return -1;
        }

        try
        {
            var cleared = _characters.ResetOverrides(account);
            _logger.Info("apply.characters.reset", "The user reset the names and classes of the account", new Dictionary<string, object?>
            {
                ["characters"] = cleared,
            });
            return cleared;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("apply.characters.reset_failed", "The names and classes could not be reset", ex);
            return -1;
        }
    }

    /// <summary>
    /// Saves the name and class the user set for a character. A null name or class clears that part, so the roster falls
    /// back to the in-game label and the inferred class. The class must be one of ClassChoices.
    /// </summary>
    public async Task SaveCharacterEditAsync(CharacterOption option, string? name, int? classType)
    {
        ArgumentNullException.ThrowIfNull(option);
        var account = ActiveAccount;
        if (account is null)
        {
            ShowStatus(NotificationKind.Warning, "Apply.StatusCharacterNoAccount");
            return;
        }

        if (classType is int chosen && ClassChoices.All(choice => choice.ClassType != chosen))
        {
            _logger.Warn("apply.character.class_unknown", "The chosen class is not in the catalog; nothing saved");
            ShowStatus(NotificationKind.Warning, "Apply.StatusCharacterInvalid");
            return;
        }

        try
        {
            _characters.SaveOverride(account, option.Pcid, name, classType);
            _logger.Info("apply.character.saved", "Character name or class saved from the editor");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.Error("apply.character.save_failed", "The character name or class could not be saved", ex);
            ShowStatus(NotificationKind.Error, "Apply.StatusCharacterFailed");
            return;
        }

        ShowStatus(NotificationKind.Success, "Apply.StatusCharacterSaved");
        await RefreshCharactersAsync();
    }

    /// <summary>Clears the name and class the user set for a character: the game files decide them again.</summary>
    public Task ResetCharacterEditAsync(CharacterOption option) => SaveCharacterEditAsync(option, null, null);

    /// <summary>
    /// Asks which of several characters to use. Given the candidates and the class, it returns the chosen one, or null when the
    /// user cancels. The Combos page sets it (a dialog); without it the character already selected, or the first one, is used.
    /// </summary>
    public Func<IReadOnlyList<CharacterOption>, ClassOptionViewModel?, Task<CharacterOption?>>? CharacterChooser { get; set; }

    /// <summary>
    /// The user chose a class: the guide opens, then the character is settled. One character of that class is selected without
    /// asking; with two or more the user is asked which one to apply to, once, before anything else.
    /// </summary>
    private async Task SelectClassByUserAsync(ClassOptionViewModel option)
    {
        await SelectClassAsync(option);
        var candidates = Characters.Where(item => item.ClassType == option.ClassType).ToList();
        if (candidates.Count == 1)
        {
            SelectedCharacter = candidates[0];
        }
        else if (candidates.Count > 1)
        {
            await AskCharacterAsync(candidates, option);
        }
    }

    /// <summary>"Change" next to the character: asks again among the characters of the open class (all of them when none matches).</summary>
    public async Task ChangeCharacterAsync()
    {
        var candidates = SelectedClass is { } option
            ? Characters.Where(item => item.ClassType == option.ClassType).ToList()
            : [];
        if (candidates.Count == 0)
        {
            candidates = Characters.ToList();
        }

        await AskCharacterAsync(candidates, SelectedClass);
    }

    private async Task AskCharacterAsync(IReadOnlyList<CharacterOption> candidates, ClassOptionViewModel? option)
    {
        var chosen = CharacterChooser is null
            ? candidates.FirstOrDefault(item => item.Pcid == SelectedCharacter?.Pcid) ?? candidates.FirstOrDefault()
            : await CharacterChooser(candidates, option);
        if (chosen is not null)
        {
            SelectedCharacter = chosen;
        }
    }

    /// <summary>
    /// Chooses the character. The open rotation stays: when the character is of another class, the apply buttons turn off
    /// (<see cref="IsClassMismatch"/>) instead of the rotation changing.
    /// </summary>
    [RelayCommand]
    private void SelectCharacter(CharacterOption? option)
    {
        if (option is not null)
        {
            SelectedCharacter = option;
        }
    }

    /// <summary>
    /// Saves the working copy into the selected slot, with the name of the name box. Slots are always a copy: the
    /// bdoclasshub guide is never written. Saving into a filled slot replaces it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasEditor))]
    private async Task SaveProfile()
    {
        var editor = Editor;
        var slot = SelectedComboSlot;
        if (editor is null || slot is null)
        {
            return;
        }

        try
        {
            var saved = await _profiles.SaveSlotAsync(
                editor.ClassType,
                editor.SpecId,
                slot.Slot,
                ComboName,
                editor.ToProfile().Chains);
            editor.MarkSaved();
            _selectedSlots[(editor.ClassType, editor.SpecId)] = slot.Slot;
            slot.Refresh(saved);
            ComboName = saved.Name ?? string.Empty;
            ShowStatus(NotificationKind.Success, "Apply.StatusSaved");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("apply.profile.save_failed", "The combo could not be saved", ex, new Dictionary<string, object?>
            {
                ["class_type"] = editor.ClassType,
                ["spec"] = editor.SpecId,
                ["slot"] = slot.Slot,
            });
            ShowStatus(NotificationKind.Error, "Apply.StatusSaveFailed");
        }
    }

    /// <summary>Replaces the working copy with the combo kept in the selected slot.</summary>
    [RelayCommand(CanExecute = nameof(HasEditor))]
    private async Task LoadProfile()
    {
        var editor = Editor;
        var slot = SelectedComboSlot;
        if (editor is null || slot is null)
        {
            return;
        }

        try
        {
            var saved = await _profiles.GetSlotAsync(editor.ClassType, editor.SpecId, slot.Slot);
            if (saved is null)
            {
                _logger.Info("apply.slot.load_empty", "The user tried to load an empty slot", new Dictionary<string, object?>
                {
                    ["slot"] = slot.Slot,
                });
                ShowStatus(NotificationKind.Warning, "Apply.StatusSlotEmpty");
                return;
            }

            editor.ApplyProfile(saved.ToProfile());
            editor.MarkSaved();
            _selectedSlots[(editor.ClassType, editor.SpecId)] = slot.Slot;
            slot.Refresh(saved);
            ComboName = saved.Name ?? string.Empty;
            CloseReview();
            ShowStatus(NotificationKind.Success, "Apply.StatusLoaded");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("apply.profile.load_failed", "The saved combo could not be read", ex, new Dictionary<string, object?>
            {
                ["class_type"] = editor.ClassType,
                ["spec"] = editor.SpecId,
                ["slot"] = slot.Slot,
            });
            ShowStatus(NotificationKind.Error, "Apply.StatusFailed");
        }
    }

    /// <summary>
    /// Empties the selected slot. What is on screen stays, but it is no longer saved anywhere, so the page marks it as
    /// changed. The other slots of the guide are not touched.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasEditor))]
    private void DeleteProfile()
    {
        var editor = Editor;
        var slot = SelectedComboSlot;
        if (editor is null || slot is null)
        {
            return;
        }

        try
        {
            if (!_profiles.DeleteSlot(editor.ClassType, editor.SpecId, slot.Slot))
            {
                ShowStatus(NotificationKind.Warning, "Apply.StatusSlotEmpty");
                return;
            }

            slot.Refresh(null);
            ComboName = string.Empty;
            editor.MarkNotSaved();
            CloseReview();
            ShowStatus(NotificationKind.Success, "Apply.StatusSlotDeleted");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("apply.profile.delete_failed", "The saved combo could not be deleted", ex, new Dictionary<string, object?>
            {
                ["class_type"] = editor.ClassType,
                ["spec"] = editor.SpecId,
                ["slot"] = slot.Slot,
            });
            ShowStatus(NotificationKind.Error, "Apply.StatusFailed");
        }
    }

    /// <summary>
    /// Imports the combo that the selected character has in the game into the working copy of its class guide. When the
    /// character is of another class, that class's guide is opened first. The file is read off the UI thread and nothing is
    /// written: the working copy is unsaved until the user saves it to a slot.
    /// </summary>
    [RelayCommand]
    private async Task ImportCurrentCombo()
    {
        if (IsBusy)
        {
            return;
        }

        var reader = _currentCombo;
        var character = SelectedCharacter;
        var account = ActiveAccount;
        if (reader is null || character is null || account is null || !reader.IsDataFolderReady)
        {
            ShowStatus(NotificationKind.Warning, "Apply.StatusImportUnavailable");
            return;
        }

        using var scope = _logger.BeginOperation("apply.import", new Dictionary<string, object?>
        {
            ["class_type"] = character.ClassType,
            ["selected_class"] = SelectedClass?.ClassType,
        });
        IsBusy = true;
        try
        {
            var pcid = character.Pcid;
            var combo = await Task.Run(() => reader.Read(account, pcid));
            if (combo is null)
            {
                ShowStatus(NotificationKind.Error, "Apply.StatusImportFailed");
                return;
            }

            if (character.ClassType is not int classType)
            {
                ShowStatus(NotificationKind.Warning, "Apply.StatusImportNoClass");
                return;
            }

            var option = Classes.FirstOrDefault(item => item.ClassType == classType);
            if (option is null)
            {
                ShowStatus(NotificationKind.Warning, "Apply.StatusImportOtherClass");
                return;
            }

            if (!ReferenceEquals(option, SelectedClass))
            {
                await SelectClassAsync(option);
            }

            var editor = Editor;
            if (editor is null)
            {
                ShowStatus(NotificationKind.Error, "Apply.StatusFailed");
                return;
            }

            var count = editor.ImportCharacterCombo(combo);
            CloseReview();
            ShowStatus(NotificationKind.Success, "Apply.StatusImported", count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            scope.Fail(ex);
            _logger.Error("apply.import.failed", "The character's combo could not be imported", ex);
            ShowStatus(NotificationKind.Error, "Apply.StatusFailed");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Throws away the working copy changes and shows the bdoclasshub guide again. The saved slots are kept.</summary>
    [RelayCommand(CanExecute = nameof(HasEditor))]
    private void RestoreBase()
    {
        var editor = Editor;
        if (editor is null)
        {
            return;
        }

        editor.ResetToBase();
        CloseReview();
        ShowStatus(NotificationKind.Success, "Apply.StatusRestored");
    }

    /// <summary>Updates the ten slot rows of a guide with what the store holds, and selects the remembered slot.</summary>
    private async Task RefreshComboSlotsAsync(ComboEditorViewModel editor)
    {
        IReadOnlyList<ComboProfileSlot> saved;
        try
        {
            saved = await _profiles.ListSlotsAsync(editor.ClassType, editor.SpecId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("apply.profile.list_failed", "The saved combos could not be listed", ex, new Dictionary<string, object?>
            {
                ["class_type"] = editor.ClassType,
                ["spec"] = editor.SpecId,
            });
            return;
        }

        var bySlot = saved.ToDictionary(item => item.Slot);
        foreach (var option in ComboSlots)
        {
            option.Refresh(bySlot.GetValueOrDefault(option.Slot));
        }

        var wanted = _selectedSlots.GetValueOrDefault(
            (editor.ClassType, editor.SpecId),
            ComboProfileSlot.FirstSlot);
        var selected = ComboSlots.FirstOrDefault(option => option.Slot == wanted) ?? ComboSlots[0];
        SelectedComboSlot = selected;
        ComboName = selected.Name ?? string.Empty;
    }

    /// <summary>Computes the changes the write would make and shows them. Writes nothing.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task DryRun() => ReviewAsync(allowWrite: false);

    /// <summary>Computes the changes and opens the review, where they can be written to the character.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task Apply() => ReviewAsync(allowWrite: true);

    /// <summary>Writes the reviewed changes. Refused when the working copy changed after the review.</summary>
    [RelayCommand(CanExecute = nameof(CanConfirmWrite))]
    private async Task ConfirmWrite()
    {
        var editor = Editor;
        var character = SelectedCharacter;
        if (editor is null || character is null || _reviewedRequest is null || _reviewedSignature is null)
        {
            CloseReview();
            return;
        }

        var request = BuildRequest(editor, character);
        if (!string.Equals(Signature(request), _reviewedSignature, StringComparison.Ordinal))
        {
            _logger.Warn("apply.review.stale", "The working copy changed after the review; the write was refused");
            CloseReview();
            ShowStatus(NotificationKind.Warning, "Apply.StatusStale");
            return;
        }

        IsBusy = true;
        try
        {
            // The reminder comes first: Cancel writes nothing and keeps the review open.
            if (!await _confirmation.ConfirmAsync())
            {
                _logger.Info("apply.write.declined", "The write was not confirmed; nothing was written");
                return;
            }

            _logger.Info("apply.write.requested", "User confirmed the write to the character", new Dictionary<string, object?>
            {
                ["class_type"] = editor.ClassType,
                ["spec"] = editor.SpecId,
                ["cooldown_slots"] = request.CooldownSlots.Count,
                ["quick_slots"] = request.QuickSlots.Count,
            });
            var result = await _applier.ApplyAsync(request);
            ShowResult(result);
            if (result.Outcome is OperationOutcome.Written or OperationOutcome.Unchanged)
            {
                CloseReview();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.Error("apply.failed", "Combo write request failed", ex);
            ShowStatus(NotificationKind.Error, "Apply.StatusFailed");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancelReview))]
    private void CancelReview()
    {
        CloseReview();
        _logger.Info("apply.review.cancelled", "Review closed without writing");
    }

    private bool CanConfirmWrite() => IsReviewOpen && ReviewHasChanges && !IsBusy;

    private bool CanCancelReview() => IsReviewOpen && !IsBusy;

    /// <summary>
    /// Picks a class. Its guides (specs, in catalog order) are listed as pills and the first one is selected and loaded, unless
    /// a startup spec names another guide of the class. The user switches guide with the pills. Picking another class selects
    /// that class's first guide. Picking the class that is already picked keeps its guide.
    /// </summary>
    private async Task SelectClassAsync(ClassOptionViewModel option, string? preferredSpecId = null)
    {
        if (ReferenceEquals(option, SelectedClass) && preferredSpecId is null)
        {
            return;
        }

        foreach (var item in Classes)
        {
            item.IsSelected = ReferenceEquals(item, option);
        }

        SelectedClass = option;
        Specs.Clear();
        foreach (var info in option.Info.Specs)
        {
            Specs.Add(new SpecOptionViewModel(info, _culture, spec => SelectSpecAsync(spec)));
        }

        var spec = Specs.FirstOrDefault(item => string.Equals(item.Id, preferredSpecId, StringComparison.Ordinal)) ?? Specs.FirstOrDefault();
        SetSelectedSpec(spec);
        _logger.Info("apply.class.selected", "Class selected", new Dictionary<string, object?>
        {
            ["class_type"] = option.ClassType,
            ["specs"] = Specs.Count,
        });
        await LoadEditorAsync();
    }

    private async Task SelectSpecAsync(SpecOptionViewModel spec)
    {
        if (ReferenceEquals(spec, SelectedSpec))
        {
            return;
        }

        SetSelectedSpec(spec);
        _logger.Info("apply.spec.selected", "Spec selected", new Dictionary<string, object?>
        {
            ["class_type"] = SelectedClass?.ClassType,
            ["spec"] = spec.Id,
        });
        await LoadEditorAsync();
    }

    private void SetSelectedSpec(SpecOptionViewModel? spec)
    {
        foreach (var item in Specs)
        {
            item.IsSelected = ReferenceEquals(item, spec);
        }

        SelectedSpec = spec;
    }

    /// <summary>
    /// Loads the guide of the selected class and spec, and the user's profile on top of it, unless a working copy is already
    /// open for it. A response that arrives after a newer selection is dropped.
    /// </summary>
    private async Task LoadEditorAsync()
    {
        var version = ++_loadVersion;
        var classOption = SelectedClass;
        var spec = SelectedSpec;
        CloseReview();
        if (classOption is null || spec is null)
        {
            Editor = null;
            return;
        }

        IsLoading = true;
        try
        {
            var key = (classOption.ClassType, spec.Id);
            if (!_editors.TryGetValue(key, out var editor))
            {
                var guide = await _catalog.LoadGuideAsync(classOption.ClassType, spec.Id);
                if (version != _loadVersion)
                {
                    return;
                }

                if (guide is null)
                {
                    Editor = null;
                    return;
                }

                var slotNumber = _selectedSlots.GetValueOrDefault(key, ComboProfileSlot.FirstSlot);
                var savedSlot = await _profiles.GetSlotAsync(classOption.ClassType, spec.Id, slotNumber);
                if (version != _loadVersion)
                {
                    return;
                }

                var profile = savedSlot?.ToProfile();
                editor = ComboEditorViewModel.Create(
                    classOption.ClassType,
                    spec.Id,
                    guide,
                    profile,
                    _localizer,
                    _culture,
                    _logger,
                    classSkills: _classSkills,
                    texts: _guideTexts);
                _editors[key] = editor;
            }

            if (version == _loadVersion)
            {
                Editor = editor;
                await RefreshComboSlotsAsync(editor);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.Error("apply.guide.load_failed", "The guide could not be loaded", ex, new Dictionary<string, object?>
            {
                ["class_type"] = classOption.ClassType,
                ["spec"] = spec.Id,
            });
            Editor = null;
            ShowStatus(NotificationKind.Error, "Apply.StatusFailed");
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    partial void OnEditorChanged(ComboEditorViewModel? value)
    {
        if (_observedEditor is not null)
        {
            _observedEditor.PropertyChanged -= OnEditorPropertyChanged;
        }

        _observedEditor = value;
        if (value is not null)
        {
            value.PropertyChanged += OnEditorPropertyChanged;
        }

        CloseReview();
    }

    partial void OnSelectedCharacterChanged(CharacterOption? value)
    {
        CloseReview();
        if (value is not null && value.Pcid != _lastCharacterPcid)
        {
            _lastCharacterPcid = value.Pcid;
            _rememberCharacter?.Invoke(value.Pcid);
        }
    }

    partial void OnIncludeCooldownBarChanged(bool value) => CloseReview();

    partial void OnIncludeMemosChanged(bool value) => CloseReview();

    partial void OnIncludeQuickSlotsChanged(bool value) => CloseReview();

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ComboEditorViewModel.HasUnsavedChanges) or nameof(ComboEditorViewModel.HasSavedProfile))
        {
            OnPropertyChanged(nameof(ProfileStateText));
        }
    }

    /// <summary>Runs a dry run with the current working copy and opens the review with its changes.</summary>
    private async Task ReviewAsync(bool allowWrite)
    {
        var editor = Editor;
        var character = SelectedCharacter;
        if (editor is null || character is null)
        {
            return;
        }

        var request = BuildRequest(editor, character);
        _logger.Info("apply.requested", "User requested a combo review", new Dictionary<string, object?>
        {
            ["allow_write"] = allowWrite,
            ["class_type"] = editor.ClassType,
            ["spec"] = editor.SpecId,
            ["cooldown_slots"] = request.CooldownSlots.Count,
            ["quick_slots"] = request.QuickSlots.Count,
        });

        IsBusy = true;
        try
        {
            var result = await _applier.DryRunAsync(request);
            if (result.Outcome is OperationOutcome.Refused or OperationOutcome.Failed)
            {
                CloseReview();
                ShowResult(result);
                return;
            }

            OpenReview(request, result, allowWrite);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.Error("apply.failed", "Combo dry run failed", ex);
            CloseReview();
            ShowStatus(NotificationKind.Error, "Apply.StatusFailed");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Fills the review from a dry run. The write button is offered only when there is a change to write, and the
    /// request is kept with its signature so the write can check that nothing changed since.
    /// </summary>
    private void OpenReview(ComboApplyRequest request, ComboApplyResult result, bool allowWrite)
    {
        ReviewLines.Clear();
        var diff = result.Diff;
        var changed = diff is { Changed: true };
        if (diff is not null)
        {
            foreach (var slot in diff.Slots.OrderBy(item => item.Slot))
            {
                ReviewLines.Add(_localizer.Format(
                    "Apply.Review.Slot",
                    slot.Slot + 1,
                    NameOrEmpty(slot.OldName, slot.OldSkillNo),
                    NameOrEmpty(slot.NewName, slot.NewSkillNo)));
            }

            foreach (var memo in diff.Memos.Where(item => item.Status != MemoStatus.Unchanged))
            {
                ReviewLines.Add(_localizer.Format("Apply.Review.Memo", SkillName(memo.SkillNo), memo.NewMemo));
            }

            foreach (var quick in diff.QuickSlots.OrderBy(item => item.Position))
            {
                ReviewLines.Add(_localizer.Format(
                    "Apply.Review.Quick",
                    QuickSlotKeys.ComboLabel(quick.Position),
                    NameOrEmpty(null, quick.OldSkillNo),
                    NameOrEmpty(null, quick.NewSkillNo)));
            }
        }

        ReviewSummary = changed
            ? _localizer.Format("Apply.Review.Summary", ReviewLines.Count)
            : _localizer.Get("Apply.Review.NoChanges");

        _reviewedRequest = request;
        _reviewedSignature = Signature(request);
        ReviewHasChanges = changed && allowWrite;
        IsReviewOpen = true;
        _logger.Info("apply.review.opened", "Review of the character file opened", new Dictionary<string, object?>
        {
            ["changed"] = changed,
            ["lines"] = ReviewLines.Count,
            ["allow_write"] = allowWrite,
        });
    }

    private void CloseReview()
    {
        if (!IsReviewOpen && _reviewedRequest is null)
        {
            return;
        }

        IsReviewOpen = false;
        ReviewHasChanges = false;
        ReviewLines.Clear();
        ReviewSummary = string.Empty;
        _reviewedRequest = null;
        _reviewedSignature = null;
    }

    private ComboApplyRequest BuildRequest(ComboEditorViewModel editor, CharacterOption character) =>
        ComboApplyRequestBuilder.Build(
            editor,
            character.Pcid,
            new ComboWriteOptions(IncludeCooldownBar, IncludeMemos, IncludeQuickSlots));

    /// <summary>Everything the applier is given, as text. Two requests with the same signature write the same bytes.</summary>
    private static string Signature(ComboApplyRequest request)
    {
        var parts = new List<string>
        {
            request.Pcid,
            request.ClassId.ToString(CultureInfo.InvariantCulture),
            request.WriteCooldownBar ? "1" : "0",
            request.WriteMemos ? "1" : "0",
            request.WriteQuickSlots ? "1" : "0",
        };
        parts.AddRange(request.CooldownSlots.Select(slot => $"c{slot.Slot}:{slot.SkillNo}:{slot.SkillName}:{slot.Memo}"));
        parts.AddRange(request.QuickSlots.Select(slot => $"q{slot.Position}:{slot.SkillNo}"));
        return string.Join("|", parts);
    }

    /// <summary>Shows the outcome and the backup path in the status bar.</summary>
    private void ShowResult(ComboApplyResult result)
    {
        var diff = result.Diff;
        var lines = new List<string>();
        var severity = NotificationKind.Information;
        switch (result.Outcome)
        {
            case OperationOutcome.DryRun:
                lines.Add(diff is { Changed: true }
                    ? _localizer.Format("Apply.Result.DryRun", ChangeCount(diff))
                    : _localizer.Get("Apply.Result.DryRunUnchanged"));
                break;
            case OperationOutcome.Written:
                severity = NotificationKind.Success;
                lines.Add(_localizer.Format("Apply.Result.Written", ChangeCount(diff)));
                break;
            case OperationOutcome.Unchanged:
                lines.Add(_localizer.Get("Apply.Result.Unchanged"));
                break;
            case OperationOutcome.Refused:
                severity = NotificationKind.Warning;
                lines.Add(_localizer.Format("Apply.Result.Refused", ProblemText(result)));
                break;
            case OperationOutcome.RolledBack:
                severity = NotificationKind.Error;
                lines.Add(_localizer.Format("Apply.Result.RolledBack", ProblemText(result)));
                break;
            default:
                severity = NotificationKind.Error;
                lines.Add(_localizer.Format("Apply.Result.Failed", ProblemText(result)));
                break;
        }

        if (result.BackupPath is not null)
        {
            lines.Add(_localizer.Format("Apply.Result.Backup", result.BackupPath));
        }

        if (result.Warnings.Count > 0)
        {
            lines.Add(_localizer.Format("Apply.Result.Warnings", result.Warnings.Count));
        }

        // The first line is the outcome; the backup path and the warning count go under it.
        PublishStatus(severity, lines[0], lines.Count > 1 ? string.Join(Environment.NewLine, lines.Skip(1)) : null);
    }

    private static int ChangeCount(CharacterDiff? diff) =>
        diff is null ? 0 : diff.Slots.Count + diff.Memos.Count(memo => memo.Status != MemoStatus.Unchanged) + diff.QuickSlots.Count;

    private string ProblemText(ComboApplyResult result)
    {
        var title = _localizer.Get(ProblemKey(result.Problem));
        return string.IsNullOrEmpty(result.ProblemDetail)
            ? title
            : _localizer.Format("Apply.ProblemDetail", title, result.ProblemDetail);
    }

    /// <summary>The resource key of an applier problem. Each key is written out, so the resource check can see every one.</summary>
    private static string ProblemKey(OperationProblem problem) => problem switch
    {
        OperationProblem.None => "Apply.Problem.None",
        OperationProblem.InvalidRequest => "Apply.Problem.InvalidRequest",
        OperationProblem.AccountNotFound => "Apply.Problem.AccountNotFound",
        OperationProblem.CharacterNotFound => "Apply.Problem.CharacterNotFound",
        OperationProblem.SkillTableMissing => "Apply.Problem.SkillTableMissing",
        OperationProblem.SkillMismatch => "Apply.Problem.SkillMismatch",
        OperationProblem.UnsupportedLayout => "Apply.Problem.UnsupportedLayout",
        OperationProblem.QuickSlotRefused => "Apply.Problem.QuickSlotRefused",
        OperationProblem.ValidationFailed => "Apply.Problem.ValidationFailed",
        OperationProblem.GameRunning => "Apply.Problem.GameRunning",
        OperationProblem.BackupFailed => "Apply.Problem.BackupFailed",
        OperationProblem.WriteFailed => "Apply.Problem.WriteFailed",
        OperationProblem.RollbackFailed => "Apply.Problem.RollbackFailed",
        _ => "Apply.Problem.UnexpectedError",
    };

    private string NameOrEmpty(string? name, int? skillNo)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            return name!;
        }

        return skillNo is > 0 ? SkillName(skillNo.Value) : _localizer.Get("Apply.Review.Empty");
    }

    private string SkillName(int skillNo)
    {
        var option = Editor?.AvailableSkills.FirstOrDefault(item => item.SkillNo == skillNo);
        return option?.Name ?? _localizer.Format("Apply.Review.UnknownSkill", skillNo);
    }

    private void ShowStatus(NotificationKind severity, string messageKey, params object[] args)
    {
        var text = args.Length == 0 ? _localizer.Get(messageKey) : _localizer.Format(messageKey, args);
        PublishStatus(severity, text, null);
    }

    /// <summary>
    /// Publishes the outcome of the last action as a notification. A new outcome replaces the one shown before, so the corner
    /// holds one outcome of this page at a time, as the old status bar did.
    /// </summary>
    private void PublishStatus(NotificationKind severity, string title, string? message)
    {
        if (_statusNoticeId is { } previous)
        {
            _notifications.Close(previous, NotificationCloseReason.ClosedByApp);
        }

        _statusNoticeId = _notifications.Show(severity, title, message);
    }
}

/// <summary>A class in the character editor's picker: its id, its name in the page language, and its icon.</summary>
public sealed record ClassChoice(int ClassType, string Name, Func<Stream?> OpenIcon, BilingualText Names);
