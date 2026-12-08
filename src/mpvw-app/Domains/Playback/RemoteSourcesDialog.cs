using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Platform.AppModel;
using NLog;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The network-source manager, shared by both libraries.
///
/// <para><b>What it edits.</b> A working copy of the source list: add, edit,
/// remove and test a connection, with every change held in memory until the
/// dialog's primary button. That is what makes the save one whole-batch write -
/// <see cref="RemoteMediaSourceStore.SaveAsync"/> validates the entire list - and
/// what makes Cancel mean "nothing happened" rather than "some of it happened".</para>
///
/// <para><b>What it does not do.</b> It does not scan. Testing a connection is a
/// probe: it answers reachable / refused / unreachable / no answer, and it
/// deliberately does not fill the library, because a test that replaced the grid
/// with an empty listing would look like a successful scan that found nothing. The
/// page rescans after a save.</para>
///
/// <para><b>Built in code, not XAML.</b> Every string comes from <c>AppLang</c> at
/// construction, so there is no per-language markup to keep in step, and the rows
/// are built from data whose count is not known until it opens. Brushes are
/// resolved through <see cref="ThemeResource.Brush(FrameworkElement, string)"/>
/// rather than from <c>Application.Current.Resources</c>: the shell can run a light
/// window over a dark system, and the application dictionary answers for the
/// system.</para>
/// </summary>
internal sealed partial class RemoteSourcesDialog : ContentDialog
{
    /// <summary>
    /// The dialog's own logger.
    ///
    /// <para>It exists because a dialog that reports every failure as one sentence about the
    /// ACCOUNT has no way to say which failure it was. The four ways a sign-in can end - a
    /// 401, no loopback socket, a failure inside the shared client, an unusable address - need
    /// four fixes, and only the log can tell them apart after the fact.</para>
    /// </summary>
    private static readonly Logger _logger = LogManager.GetLogger("RemoteSourcesDialog");
    private readonly IReadOnlyList<RemoteMediaSource> _original;
    private readonly List<RemoteMediaSource> _sources;
    private readonly StackPanel _rows = new() { Spacing = 8 };
    private readonly TextBlock _empty = new() { TextWrapping = TextWrapping.Wrap };
    private readonly InfoBar _status = new() { IsClosable = false, IsOpen = false };
    private readonly StackPanel _editor = new() { Spacing = 8, Visibility = Visibility.Collapsed };
    private readonly TextBox _name = new() { MaxLength = RemoteMediaSource.MaxNameLength };
    private readonly TextBox _root = new();
    private readonly CheckBox _music = new() { MinWidth = 0 };
    private readonly CheckBox _video = new() { MinWidth = 0 };
    private readonly HyperlinkButton _test = new();
    private readonly StackPanel _editorActions = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly Button _addButton = new();
    private readonly Button _commitButton = new();
    private readonly Border _editorDivider;
    private readonly List<Border> _rowFrames = [];
    private readonly List<TextBlock> _rowDetails = [];
    private readonly List<TextBlock> _rowStatuses = [];

    // ---- WebDAV -------------------------------------------------------------------
    // The protocol is chosen first and everything below it follows: the root is an
    // address instead of a share path from that point on, and the credential fields
    // appear only for a protocol that has them.

    private readonly ComboBox _protocol = new() { MinWidth = 200 };
    private readonly TextBox _davUser = new() { MaxLength = WebDavCredential.MaxFieldLength };
    private readonly PasswordBox _davPassword = new() { MaxLength = WebDavCredential.MaxFieldLength };
    private readonly CheckBox _davAnonymous = new() { MinWidth = 0 };
    private readonly TextBlock _davCredentialsNote = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _davCredentials = new() { Spacing = 8, Visibility = Visibility.Collapsed };

    // ---- Jellyfin ------------------------------------------------------------------
    // A media server rather than a folder. Three things make it different enough to need its
    // own controls: it authenticates once and keeps a session token, its root is a server
    // rather than a collection, and "sign in" is an explicit step whose result is a fact
    // (which account, on which server) rather than a field the person can mistype.

    private readonly StackPanel _jellyfinFields = new() { Spacing = 8, Visibility = Visibility.Collapsed };
    private readonly TextBox _jellyfinUser = new() { MaxLength = 128 };
    private readonly PasswordBox _jellyfinPassword = new() { MaxLength = JellyfinCredential.MaxFieldLength };
    private readonly HyperlinkButton _jellyfinSignIn = new();
    private readonly TextBlock _jellyfinNote = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _jellyfinState = new() { TextWrapping = TextWrapping.Wrap };

    /// <summary>
    /// The session this dialog obtained for a source, applied by the page on accept.
    ///
    /// <para><b>Held here rather than written on sign-in.</b> The dialog's whole contract is
    /// "nothing happened until the primary button": a session written the moment a test
    /// succeeds would survive a Cancel, which would leave a credential for a source the list
    /// never accepted. A null value means "this source has no session" - signed out, or
    /// stopped being Jellyfin.</para>
    /// </summary>
    private readonly Dictionary<Guid, JellyfinCredential?> _jellyfinSessions = [];

    /// <summary>What the last sign-in attempt in the editor produced, if anything.</summary>
    private JellyfinCredential? _pendingJellyfinSession;

    /// <summary>The user id that session signed in as, for the record.</summary>
    private string _pendingJellyfinUserId = string.Empty;

    /// <summary>The session decision for one source as the editor last resolved it.</summary>
    private Guid _pendingJellyfinSource = Guid.Empty;

    // ---- Emby ----------------------------------------------------------------------
    // The fourth protocol, and the second media server. It gets its own fields rather than
    // sharing Jellyfin's, because the two sign in against different servers with different
    // headers and a source is exactly one of them at a time: one set of boxes would have to
    // remember which protocol the text in it belonged to.

    private readonly StackPanel _embyFields = new() { Spacing = 8, Visibility = Visibility.Collapsed };
    private readonly TextBox _embyUser = new() { MaxLength = 128 };
    private readonly PasswordBox _embyPassword = new() { MaxLength = EmbyCredential.MaxFieldLength };
    private readonly HyperlinkButton _embySignIn = new();
    private readonly TextBlock _embyNote = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _embyState = new() { TextWrapping = TextWrapping.Wrap };

    /// <summary>
    /// The Emby session decisions the accepted edit made, keyed by source.
    ///
    /// <para>A null value means "this source has no session": signed out, or it stopped being
    /// Emby. A source with no entry here was not edited, and its stored session is left alone -
    /// which is what makes an edit that only renames a source cost no sign-in.</para>
    /// </summary>
    private readonly Dictionary<Guid, EmbyCredential?> _embySessions = [];

    /// <summary>What the last Emby sign-in attempt in the editor produced, if anything.</summary>
    private EmbyCredential? _pendingEmbySession;

    /// <summary>The Emby account id that session signed in as, for the record.</summary>
    private string _pendingEmbyUserId = string.Empty;

    /// <summary>The Emby server id the login reported, for the record.</summary>
    private string _pendingEmbyServerId = string.Empty;

    // ---- Plex ----------------------------------------------------------------------
    // The fifth protocol and the third media server - but its editor is SHORTER than the other
    // two, and that difference is the point: this round's entry point is "a server address plus a
    // token the account has already authorised", so there is no user name, no password and no
    // sign-in. The box is a PasswordBox even though nothing exchanges it: a token IS the secret,
    // and a plain TextBox would print it on screen and hand it to any screen reader.

    private readonly StackPanel _plexFields = new() { Spacing = 8, Visibility = Visibility.Collapsed };
    private readonly PasswordBox _plexToken = new() { MaxLength = PlexCredential.MaxFieldLength };
    private readonly HyperlinkButton _plexCheck = new();
    private readonly TextBlock _plexNote = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _plexState = new() { TextWrapping = TextWrapping.Wrap };

    /// <summary>
    /// The Plex token decisions the accepted edit made, keyed by source.
    ///
    /// <para>A null value means "this source has no token": cleared, or it stopped being Plex. A
    /// source with no entry here was not edited, and its stored token is left alone - which is what
    /// makes an edit that only renames a source cost no re-paste.</para>
    /// </summary>
    private readonly Dictionary<Guid, PlexCredential?> _plexTokens = [];

    /// <summary>What the last token check in the editor produced, if anything.</summary>
    private PlexCredential? _pendingPlexToken;

    /// <summary>
    /// True when the editor holds a token configuration that was typed or kept in THIS edit.
    ///
    /// <para><b>Why a flag rather than a null test.</b> "No pending token" and "a pending token that
    /// the person then cleared" are different states, and the second one has to reach the store as
    /// a deletion. This flag is what tells <see cref="CommitEditor"/> that a decision was made.
    /// </para>
    /// </summary>
    private bool _plexTokenDecided;

    private Guid _editing = Guid.Empty;
    private CancellationTokenSource? _probe;
    private bool _closed;

    /// <summary>
    /// The password typed in the editor for the source being edited, if it changed.
    ///
    /// <para><b>Why a separate field.</b> The record cannot carry a credential - it is
    /// the thing written to the JSON file - so the dialog holds the edited secret and
    /// hands it to the page on accept. Null means "leave whatever is stored alone",
    /// which is what an untouched password box means: the box is empty because a
    /// PasswordBox cannot show a stored value, and reading that as "delete the
    /// password" would silently make every edit anonymous.</para>
    /// </summary>
    private string? _pendingPassword;

    /// <summary>True when the person asked to replace the stored password with nothing.</summary>
    private bool _clearPassword;

    /// <summary>True when the checked protocol is a single protocol, not "unchanged".</summary>
    private string _editingProtocol = RemoteProtocols.Smb;

    private readonly Func<Guid, bool>? _hasCredential;

    /// <summary>Credential decisions made in this dialog, applied by the page on accept.</summary>
    private readonly Dictionary<Guid, WebDavCredential?> _credentialChanges = [];

    internal RemoteSourcesDialog(
        IReadOnlyList<RemoteMediaSource> sources,
        Func<Guid, RemoteSourceState?>? statusOf,
        Func<Guid, bool>? hasCredential = null)
    {
        _original = sources ?? [];
        _sources = [.. _original];
        _statusOf = statusOf;
        _hasCredential = hasCredential;

        var lang = AppContext.AppLang;

        Title = lang.RemoteLibrarySources;
        PrimaryButtonText = lang.Save;
        CloseButtonText = lang.Cancel;
        DefaultButton = ContentDialogButton.Primary;

        _name.Header = lang.RemoteLibrarySourceName;
        _root.Header = lang.RemoteLibraryUncPath;
        _root.PlaceholderText = @"\\server\share\folder";

        _music.Content = lang.RemoteLibraryKindMusic;
        _video.Content = lang.RemoteLibraryKindVideo;

        _test.Content = lang.RemoteLibraryTestAction;
        _test.Click += async (_, _) => await TestAsync();

        _addButton.Content = lang.RemoteLibraryAdd;
        _addButton.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        _addButton.Click += (_, _) => BeginAdd();

        _commitButton.Content = lang.RemoteLibraryAdd;
        _commitButton.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        _commitButton.Click += (_, _) => CommitEditor();

        foreach (var (element, id) in new (UIElement Element, string Id)[]
        {
            (_name, "RemoteSourceName"),
            (_root, "RemoteSourceRoot"),
            (_music, "RemoteSourceMusic"),
            (_video, "RemoteSourceVideo"),
            (_test, "RemoteSourceTest"),
            (_addButton, "RemoteSourceAdd"),
            (_commitButton, "RemoteSourceSave"),
            (_status, "RemoteSourceStatus"),
            (_rows, "RemoteSourceRows"),
            (_protocol, "RemoteSourceProtocol"),
            (_davUser, "RemoteSourceDavUser"),
            (_davPassword, "RemoteSourceDavPassword"),
            (_davAnonymous, "RemoteSourceDavAnonymous"),
            (_jellyfinUser, "RemoteSourceJellyfinUser"),
            (_jellyfinPassword, "RemoteSourceJellyfinPassword"),
            (_jellyfinSignIn, "RemoteSourceJellyfinSignIn"),
            (_embyUser, "RemoteSourceEmbyUser"),
            (_embyPassword, "RemoteSourceEmbyPassword"),
            (_embySignIn, "RemoteSourceEmbySignIn"),
            (_plexToken, "RemoteSourcePlexToken"),
            (_plexCheck, "RemoteSourcePlexCheck"),
        })
            AutomationProperties.SetAutomationId(element, id);

        AutomationProperties.SetName(_music, lang.RemoteLibraryKindMusic);
        AutomationProperties.SetName(_video, lang.RemoteLibraryKindVideo);
        AutomationProperties.SetName(_name, lang.RemoteLibrarySourceName);
        AutomationProperties.SetName(_root, lang.RemoteLibraryUncPath);
        AutomationProperties.SetName(_addButton, lang.RemoteLibraryAdd);
        AutomationProperties.SetName(_test, lang.RemoteLibraryTestAction);
        AutomationProperties.SetName(_status, lang.RemoteLibrarySources);
        AutomationProperties.SetName(_rows, lang.RemoteLibrarySources);
        AutomationProperties.SetName(_protocol, lang.RemoteLibraryProtocolLabel);
        AutomationProperties.SetName(_davUser, lang.RemoteLibraryDavUser);
        AutomationProperties.SetName(_davPassword, lang.RemoteLibraryDavPassword);
        AutomationProperties.SetName(_davAnonymous, lang.RemoteLibraryDavAnonymous);
        AutomationProperties.SetName(_jellyfinUser, lang.RemoteLibraryJellyfinUser);
        AutomationProperties.SetName(_jellyfinPassword, lang.RemoteLibraryJellyfinPassword);
        AutomationProperties.SetName(_jellyfinSignIn, lang.RemoteLibraryJellyfinSignIn);
        AutomationProperties.SetName(_jellyfinState, lang.RemoteLibraryJellyfinSignIn);
        AutomationProperties.SetName(_embyUser, lang.RemoteLibraryJellyfinUser);
        AutomationProperties.SetName(_embyPassword, lang.RemoteLibraryJellyfinPassword);
        AutomationProperties.SetName(_embySignIn, lang.RemoteLibraryEmbySignIn);
        AutomationProperties.SetName(_embyState, lang.RemoteLibraryEmbySignIn);
        AutomationProperties.SetName(_plexToken, lang.RemoteLibraryPlexToken);
        AutomationProperties.SetName(_plexCheck, lang.RemoteLibraryPlexTokenCheck);
        AutomationProperties.SetName(_plexState, lang.RemoteLibraryPlexTokenCheck);

        _protocol.Items.Add(new ComboBoxItem { Content = lang.RemoteLibraryProtocolSmb, Tag = RemoteProtocols.Smb });
        _protocol.Items.Add(new ComboBoxItem { Content = lang.RemoteLibraryProtocolWebDav, Tag = RemoteProtocols.WebDav });
        _protocol.Items.Add(new ComboBoxItem { Content = lang.RemoteLibraryProtocolJellyfin, Tag = RemoteProtocols.Jellyfin });
        _protocol.Items.Add(new ComboBoxItem { Content = lang.RemoteLibraryProtocolEmby, Tag = RemoteProtocols.Emby });
        _protocol.Items.Add(new ComboBoxItem { Content = lang.RemoteLibraryProtocolPlex, Tag = RemoteProtocols.Plex });
        _protocol.SelectedIndex = 0;

        // The protocol decides three things at once: which root field is shown, whether
        // the credential fields are shown, and which normaliser validates what was
        // typed. Wiring it to one handler is what keeps those three from disagreeing.
        _protocol.SelectionChanged += (_, _) => ApplyProtocolChrome();

        _davUser.Header = lang.RemoteLibraryDavUser;
        _davPassword.Header = lang.RemoteLibraryDavPassword;
        _davAnonymous.Content = lang.RemoteLibraryDavAnonymous;
        _davCredentialsNote.Text = lang.RemoteLibraryDavCredentialsNote;

        _davAnonymous.Checked += (_, _) => ApplyProtocolChrome();
        _davAnonymous.Unchecked += (_, _) => ApplyProtocolChrome();

        _davCredentials.Children.Add(_davUser);
        _davCredentials.Children.Add(_davPassword);
        _davCredentials.Children.Add(_davAnonymous);
        _davCredentials.Children.Add(_davCredentialsNote);

        // ---- Jellyfin ----------------------------------------------------------
        _jellyfinUser.Header = lang.RemoteLibraryJellyfinUser;
        _jellyfinPassword.Header = lang.RemoteLibraryJellyfinPassword;
        _jellyfinNote.Text = lang.RemoteLibraryJellyfinCredentialsNote;
        _jellyfinSignIn.Content = lang.RemoteLibraryJellyfinSignIn;
        _jellyfinSignIn.Click += async (_, _) => await SignInJellyfinAsync();

        _jellyfinFields.Children.Add(_jellyfinUser);
        _jellyfinFields.Children.Add(_jellyfinPassword);
        _jellyfinFields.Children.Add(_jellyfinSignIn);
        _jellyfinFields.Children.Add(_jellyfinState);
        _jellyfinFields.Children.Add(_jellyfinNote);

        // ---- Emby --------------------------------------------------------------
        _embyUser.Header = lang.RemoteLibraryJellyfinUser;
        _embyPassword.Header = lang.RemoteLibraryJellyfinPassword;
        _embyNote.Text = lang.RemoteLibraryEmbyCredentialsNote;
        _embySignIn.Content = lang.RemoteLibraryEmbySignIn;
        _embySignIn.Click += async (_, _) => await SignInEmbyAsync();

        _embyFields.Children.Add(_embyUser);
        _embyFields.Children.Add(_embyPassword);
        _embyFields.Children.Add(_embySignIn);
        _embyFields.Children.Add(_embyState);
        _embyFields.Children.Add(_embyNote);

        // ---- Plex ---------------------------------------------------------------
        _plexToken.Header = lang.RemoteLibraryPlexToken;
        _plexNote.Text = lang.RemoteLibraryPlexTokenNote;
        _plexCheck.Content = lang.RemoteLibraryPlexTokenCheck;
        _plexCheck.Click += async (_, _) => await CheckPlexTokenAsync();

        _plexFields.Children.Add(_plexToken);
        _plexFields.Children.Add(_plexCheck);
        _plexFields.Children.Add(_plexState);
        _plexFields.Children.Add(_plexNote);

        _editorActions.Children.Add(_commitButton);
        _editorActions.Children.Add(_test);

        var kinds = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        kinds.Children.Add(new TextBlock
        {
            Text = lang.RemoteLibraryKindsLabel,
            VerticalAlignment = VerticalAlignment.Center,
        });
        kinds.Children.Add(_music);
        kinds.Children.Add(_video);

        _editor.Children.Add(_name);
        _editor.Children.Add(_protocol);
        _editor.Children.Add(_root);
        _editor.Children.Add(_davCredentials);
        _editor.Children.Add(_jellyfinFields);
        _editor.Children.Add(_embyFields);
        _editor.Children.Add(_plexFields);
        _editor.Children.Add(kinds);
        _editor.Children.Add(_editorActions);

        _editorDivider = new Border
        {
            BorderThickness = new Thickness(1, 0, 0, 0),
            Padding = new Thickness(12, 0, 0, 0),
            Child = _editor,
        };

        var body = new StackPanel { Spacing = 12, MaxWidth = 560 };
        body.Children.Add(_addButton);
        body.Children.Add(_status);
        body.Children.Add(_rows);
        body.Children.Add(_empty);
        body.Children.Add(_editorDivider);

        Content = new ScrollViewer
        {
            HorizontalScrollMode = ScrollMode.Disabled,
            Content = body,
        };

        Closed += (_, _) =>
        {
            _closed = true;
            _probe?.Cancel();
        };

        Opened += (_, _) => ApplyBrushes();

        PrimaryButtonClick += (_, args) =>
        {
            // The editor is open with something typed in it: closing would throw
            // that row away, which is not what pressing Save means. Commit it
            // first, and stay open only when it is refused.
            if (_editor.Visibility == Visibility.Visible && !CommitEditor())
                args.Cancel = true;
            else
                Accept();
        };

        RebuildRows();
    }

    private readonly Func<Guid, RemoteSourceState?>? _statusOf;

    /// <summary>The edited list, once the dialog was accepted; otherwise null.</summary>
    internal IReadOnlyList<RemoteMediaSource>? Result { get; private set; }

    /// <summary>
    /// The credential decisions the accepted edit made, keyed by source.
    ///
    /// <para>A null value means "this source has no credential": either the person
    /// checked the anonymous box, or the source stopped being WebDAV. A source with no
    /// entry in this dictionary was not edited, and its stored credential is left
    /// exactly as it was.</para>
    ///
    /// <para>The page applies these AFTER the source file is saved, so a failed save
    /// cannot leave a credential for a source the file never accepted.</para>
    /// </summary>
    internal IReadOnlyDictionary<Guid, WebDavCredential?> CredentialChanges => _credentialChanges;

    /// <summary>
    /// The Jellyfin session decisions the accepted edit made, keyed by source.
    ///
    /// <para>A null value means "this source has no session": the person signed out, or the
    /// source stopped being Jellyfin. A source with no entry here was not edited, and its
    /// stored session is left exactly as it was - which is what makes an edit that only
    /// renames a source cost no sign-in.</para>
    ///
    /// <para>The page applies these AFTER the source file is saved, so a failed save cannot
    /// leave a session for a source the file never accepted.</para>
    /// </summary>
    internal IReadOnlyDictionary<Guid, JellyfinCredential?> JellyfinSessionChanges => _jellyfinSessions;

    /// <summary>
    /// The Emby session decisions the accepted edit made, keyed by source.
    ///
    /// <para>The page applies these AFTER the source file is saved, so a failed save cannot
    /// leave a session for a source the file never accepted.</para>
    /// </summary>
    internal IReadOnlyDictionary<Guid, EmbyCredential?> EmbySessionChanges => _embySessions;

    /// <summary>
    /// The Plex token decisions the accepted edit made, keyed by source.
    ///
    /// <para>The page applies these AFTER the source file is saved, so a failed save cannot leave
    /// a token for a source the file never accepted.</para>
    /// </summary>
    internal IReadOnlyDictionary<Guid, PlexCredential?> PlexTokenChanges => _plexTokens;

    /// <summary>Sources the accepted edit removed, whose credentials must go with them.</summary>
    internal IReadOnlyList<Guid> RemovedIds =>
        _original
            .Select(source => source.Id)
            .Where(id => !_sources.Any(source => source.Id == id))
            .ToList();

    /// <summary>True when the list differs from the one the dialog opened with.</summary>
    internal bool HasChanges =>
        _sources.Count != _original.Count
        || _sources.Any(source => _original.FirstOrDefault(other => other.Id == source.Id) != source)
        || _credentialChanges.Count > 0
        || _jellyfinSessions.Count > 0
        || _embySessions.Count > 0
        || _plexTokens.Count > 0;

    private void Accept() => Result = _sources.ToList();

    private void ApplyBrushes()
    {
        if (!_closed && _editorDivider is not null)
            _editorDivider.BorderBrush = ThemeResource.Brush(this, "CardStrokeColorDefaultBrush");

        var fill = ThemeResource.Brush(this, "CardBackgroundFillColorDefaultBrush");
        var stroke = ThemeResource.Brush(this, "CardStrokeColorDefaultBrush");
        var secondary = ThemeResource.Brush(this, "TextFillColorSecondaryBrush");

        foreach (var frame in _rowFrames)
        {
            frame.Background = fill;
            frame.BorderBrush = stroke;
        }

        foreach (var detail in _rowDetails)
            detail.Foreground = secondary;

        // The status line takes the LIGHTER ink: the root above it identifies the
        // share and is the line a person checks, while the status is a timestamp -
        // present, readable, and not competing for the same weight.
        foreach (var status in _rowStatuses)
            status.Foreground = secondary;
    }

    private void RebuildRows()
    {
        _rows.Children.Clear();
        _rowFrames.Clear();
        _rowDetails.Clear();
        _rowStatuses.Clear();

        _empty.Visibility = _sources.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _empty.Text = AppContext.AppLang.RemoteLibraryNoSources;

        foreach (var source in _sources)
            _rows.Children.Add(BuildRow(source));

        RefreshEditorChrome();

        if (XamlRoot is not null)
            ApplyBrushes();
    }

    private UIElement BuildRow(RemoteMediaSource source)
    {
        var lang = AppContext.AppLang;

        var title = new TextBlock
        {
            Text = source.Name,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        // Three lines, and the split is not cosmetic: a UNC root or a collection URL is
        // long, so a single line put the status after it and trimmed the status away -
        // the one fact the row exists for. Root and status each get their own line, and
        // the status line is last so it is never the thing that gets cut.
        var detail = new TextBlock
        {
            Text = source.Root,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var status = new TextBlock
        {
            Text = $"{ProtocolText(source)}  ·  {KindsText(source.Kinds)}  ·  {StatusText(source)}",
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        _rowDetails.Add(detail);
        _rowStatuses.Add(status);

        var texts = new StackPanel { Spacing = 2 };
        texts.Children.Add(title);
        texts.Children.Add(detail);
        texts.Children.Add(status);

        var edit = new Button { Content = lang.RemoteLibraryEdit, Padding = new Thickness(12, 6, 12, 6) };
        var test = new Button { Content = lang.RemoteLibraryTestAction, Padding = new Thickness(12, 6, 12, 6) };
        var remove = new Button { Content = lang.Remove, Padding = new Thickness(12, 6, 12, 6) };

        // The visible text is the verb, which is the same on every row; the name is
        // what makes the control addressable, for UIA and for a test.
        AutomationProperties.SetName(edit, $"{lang.RemoteLibraryEdit}: {source.Name}");
        AutomationProperties.SetName(test, $"{lang.RemoteLibraryTestAction}: {source.Name}");
        AutomationProperties.SetName(remove, $"{lang.Remove}: {source.Name}");
        AutomationProperties.SetAutomationId(edit, "RemoteSourceEdit");
        AutomationProperties.SetAutomationId(test, "RemoteSourceTestRow");
        AutomationProperties.SetAutomationId(remove, "RemoteSourceRemove");

        edit.Click += (_, _) => BeginEdit(source);

        // Test on a saved row, without opening the editor: the common question is
        // "is this share reachable right now", and making that cost an edit session
        // would be a button that looks like a manager and behaves like a wizard.
        //
        // The probe is the PROTOCOL's: a row's Test used to open the root as a share whatever
        // the row was, which for a media server means asking the redirector to open
        // http://… as a UNC path - a failure that says nothing about the server. The two media
        // servers are tested by the request that needs a token, because that is the smallest one
        // that proves the host, the address and the account together.
        test.Click += async (_, _) => await TestSourceAsync(source);

        remove.Click += (_, _) => Remove(source);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
        };
        buttons.Children.Add(edit);
        buttons.Children.Add(test);
        buttons.Children.Add(remove);

        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(texts, 0);
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(texts);
        grid.Children.Add(buttons);

        var frame = new Border
        {
            Padding = new Thickness(12, 8, 12, 8),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Child = grid,
        };

        _rowFrames.Add(frame);

        return frame;
    }

    private string KindsText(RemoteMediaKinds kinds)
    {
        var lang = AppContext.AppLang;

        return kinds switch
        {
            RemoteMediaKinds.Music => lang.RemoteLibraryKindMusic,
            RemoteMediaKinds.Video => lang.RemoteLibraryKindVideo,
            _ => $"{lang.RemoteLibraryKindMusic} + {lang.RemoteLibraryKindVideo}",
        };
    }

    /// <summary>The protocol word for a row: the four sources on one list are not one kind of thing.</summary>
    private static string ProtocolText(RemoteMediaSource source)
    {
        var lang = AppContext.AppLang;

        return source.IsJellyfin ? lang.RemoteLibraryProtocolJellyfin
            : source.IsEmby ? lang.RemoteLibraryProtocolEmby
            : source.IsPlex ? lang.RemoteLibraryProtocolPlex
            : source.IsWebDav ? lang.RemoteLibraryProtocolWebDav
            : lang.RemoteLibraryProtocolSmb;
    }

    /// <summary>
    /// What this source's last answer was, from the page's cache.
    ///
    /// <para>Read through the page rather than probed here: the list is a status
    /// view, and asking the network about every row would make opening the dialog
    /// cost one connection per source.</para>
    ///
    /// <para>"Offline" alone leaves the obvious question unanswered - how old are
    /// the cards I am looking at - so a source that has never answered and one
    /// whose last answer is twenty minutes old read differently. The count is the
    /// number of files the page holds for it, which is what the grid would show.</para>
    /// </summary>
    private string StatusText(RemoteMediaSource source)
    {
        // A Plex record that was saved without a verified token configuration says so instead
        // of reporting a scan result: there is nothing to report from, and "unknown" would hide
        // the one action that fixes it. Two states reach this - a credential write the store
        // refused, and a record written before revisions were recorded - and neither is a
        // refused token or an offline server, so neither of those sentences would be true.
        if (source.IsPlex && !source.HasPlexCredentialBinding)
            return AppContext.AppLang.RemoteLibraryPlexReverifyNeeded;

        if (_statusOf?.Invoke(source.Id) is not { } state)
            return AppContext.AppLang.RemoteLibraryStatusUnknown;

        if (!state.HasAnswer)
            return AppContext.AppLang.RemoteLibraryStatusUnknown;

        var status = StatusText(state.Status);

        if (state.LastSuccessAt is not { } at)
            return status;

        var stamp = at.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture);

        // "Available · 3 files · 14:32" - one line, each part optional, so a refused
        // share that has never been listed reads "Access denied" and nothing else.
        return state.FileCount > 0
            ? $"{status}  ·  {state.FileCount}  ·  {stamp}"
            : $"{status}  ·  {stamp}";
    }

    private static string StatusText(RemoteScanStatus status)
    {
        var lang = AppContext.AppLang;

        return status switch
        {
            RemoteScanStatus.Available => lang.RemoteLibraryStatusAvailable,
            RemoteScanStatus.AccessDenied => lang.RemoteLibraryStatusAccessDenied,
            RemoteScanStatus.TimedOut => lang.RemoteLibraryStatusTimedOut,
            RemoteScanStatus.Missing => lang.RemoteLibraryStatusMissing,
            RemoteScanStatus.Malformed => lang.RemoteLibraryStatusMalformed,
            _ => lang.RemoteLibraryStatusUnavailable,
        };
    }

    private void BeginAdd()
    {
        _editing = Guid.Empty;

        _name.Text = string.Empty;
        _root.Text = string.Empty;
        _music.IsChecked = true;
        _video.IsChecked = false;

        SelectProtocol(RemoteProtocols.Smb);

        _davUser.Text = string.Empty;
        _davPassword.Password = string.Empty;
        _davAnonymous.IsChecked = false;
        _pendingPassword = null;
        _clearPassword = false;

        _jellyfinUser.Text = string.Empty;
        _jellyfinPassword.Password = string.Empty;
        _pendingJellyfinSession = null;
        _pendingJellyfinUserId = string.Empty;
        _pendingJellyfinSource = Guid.Empty;
        ApplyJellyfinState(null);

        _embyUser.Text = string.Empty;
        _embyPassword.Password = string.Empty;
        _pendingEmbySession = null;
        _pendingEmbyUserId = string.Empty;
        _pendingEmbyServerId = string.Empty;
        ApplyEmbyState(null);

        _plexToken.Password = string.Empty;
        _pendingPlexToken = null;
        _plexTokenDecided = false;
        ApplyPlexState(null);

        ShowEditor();
    }

    private void BeginEdit(RemoteMediaSource source)
    {
        _editing = source.Id;

        _name.Text = source.Name;
        _root.Text = source.Root;
        _music.IsChecked = source.IncludesMusic;
        _video.IsChecked = source.IncludesVideo;

        SelectProtocol(source.Protocol);

        // The user name is readable on purpose - it is not the secret - and the stored
        // password is NOT loaded into the box: it never leaves the credential store, and
        // an empty box therefore has to mean "keep it" (see _pendingPassword).
        _davUser.Text = StoredUserName(source.Id);
        _davPassword.Password = string.Empty;
        _davAnonymous.IsChecked = _hasCredential?.Invoke(source.Id) != true;
        _pendingPassword = null;
        _clearPassword = false;

        // A Jellyfin source is edited with its session ALREADY resolved: the token is not
        // shown, the account name is, and leaving both fields alone means "keep this
        // session". That is what makes an edit that only renames the source cost no
        // sign-in.
        _jellyfinUser.Text = StoredJellyfinUser(source.Id);
        _jellyfinPassword.Password = string.Empty;

        _pendingJellyfinSession = null;
        _pendingJellyfinUserId = source.JellyfinUserId;
        _pendingJellyfinSource = Guid.Empty;

        ApplyJellyfinState(source.IsJellyfin ? StoredJellyfinSession(source.Id) : null);

        // An Emby source is edited the same way: the session is resolved already, the account
        // name is shown, and leaving both boxes alone means "keep this session".
        _embyUser.Text = StoredEmbyUser(source.Id);
        _embyPassword.Password = string.Empty;

        _pendingEmbySession = null;
        _pendingEmbyUserId = source.EmbyUserId;
        _pendingEmbyServerId = source.EmbyServerId;

        ApplyEmbyState(source.IsEmby ? StoredEmbySession(source.Id) : null);

        // A Plex source is edited the same way and is even simpler: the token box is empty because
        // a stored one is never shown, and leaving it empty means "keep this token" for this
        // server.
        _plexToken.Password = string.Empty;
        _pendingPlexToken = null;
        _plexTokenDecided = false;

        ApplyPlexState(source.IsPlex ? StoredPlexToken(source.Id) : null);

        ShowEditor();
    }

    /// <summary>
    /// The user name saved with a Jellyfin source's session, for the editor to prefill.
    ///
    /// <para>Only the NAME: the store keeps the token and the account in one entry, and this
    /// asks it for the half that is not a secret.</para>
    /// </summary>
    private static string StoredJellyfinUser(Guid id)
    {
        try
        {
            return JellyfinCredentials.Read(id)?.User ?? string.Empty;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>The session already stored for a source, or null.</summary>
    private static JellyfinCredential? StoredJellyfinSession(Guid id)
    {
        if (id == Guid.Empty)
            return null;

        try
        {
            return JellyfinCredentials.Read(id) is { IsUsable: true } stored
                ? new JellyfinCredential(
                    stored.User, stored.Token, stored.Authority, JellyfinClient.DeviceIdFor(id))
                : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// The Emby account name saved with a source's session, for the editor to prefill.
    ///
    /// <para>Only the NAME: the store keeps the token and the ids in one entry, and this asks
    /// it for the half that is not a secret.</para>
    /// </summary>
    private static string StoredEmbyUser(Guid id)
    {
        try
        {
            return EmbyCredentials.Read(id)?.User ?? string.Empty;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>The Emby session already stored for a source, or null.</summary>
    private static EmbyCredential? StoredEmbySession(Guid id)
    {
        if (id == Guid.Empty)
            return null;

        try
        {
            return EmbyCredentials.Read(id) is { IsUsable: true } stored
                ? new EmbyCredential(
                    stored.User,
                    stored.UserId,
                    stored.Token,
                    stored.ServerId,
                    stored.ServerPath,
                    EmbyClient.DeviceIdFor(id))
                : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Shows whether the editor currently holds a usable Emby session for the address on
    /// screen.
    ///
    /// <para><b>The address, the base path and the account are all part of the answer.</b> A
    /// session was minted for one server AND one account, so editing either has to read as "sign
    /// in again" rather than as "signed in" - otherwise the first request would be a token
    /// offered to a server, or spent as an account, it was never issued for.</para>
    /// </summary>
    private void ApplyEmbyState(EmbyCredential? session)
    {
        var lang = AppContext.AppLang;

        var applies = session is { IsUsable: true } usable
            && EmbyServerUri.TryNormalize(_root.Text, out var server, out _)
            && usable.AppliesTo(server)
            && (usable.UserId.Equals(_pendingEmbyUserId, StringComparison.OrdinalIgnoreCase)
                || _pendingEmbyUserId.Length == 0);

        _embyState.Text = applies
            ? $"{lang.RemoteLibraryEmbySignedIn}: {session!.Value.User}"
            : session is null ? string.Empty : lang.RemoteLibraryEmbySignInNeeded;

        _embyState.Visibility = _embyState.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Shows whether the editor currently holds a usable session for the address on screen.
    ///
    /// <para><b>The address is part of the answer.</b> A session was minted for one server,
    /// so editing the address to a different one has to read as "sign in again" rather than
    /// as "signed in" - otherwise the first request would be a token offered to a host it was
    /// never issued for.</para>
    /// </summary>
    private void ApplyJellyfinState(JellyfinCredential? session)
    {
        var lang = AppContext.AppLang;

        var applies = session is { IsUsable: true } usable
            && JellyfinServerUri.TryNormalize(_root.Text, out var server, out _)
            && usable.AppliesTo(server);

        _jellyfinState.Text = applies
            ? $"{lang.RemoteLibraryJellyfinSignedIn}: {session!.Value.User}"
            : session is null ? string.Empty : lang.RemoteLibraryJellyfinSignInNeeded;

        _jellyfinState.Visibility = _jellyfinState.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// The user name saved with a source's credential, for the editor to prefill.
    ///
    /// <para>Only the NAME: the store keeps both halves in one entry, and this asks it
    /// for the half that is not a secret. A store that refuses answers "no name", which
    /// is the same thing an anonymous source shows.</para>
    /// </summary>
    private static string StoredUserName(Guid id)
    {
        try
        {
            return WebDavCredentials.Read(id)?.User ?? string.Empty;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// The Plex token configuration already stored for a source, or null.
    ///
    /// <para><b>Read back whole, including the revision.</b> A revision identifies one token
    /// configuration and is how a playback relay recognises that the token it holds was replaced -
    /// so an edit that only renames a source must keep the stored revision rather than minting a new
    /// one, which would end a grant for an edit that changed nothing about the token.</para>
    /// </summary>
    private static PlexCredential? StoredPlexToken(Guid id)
    {
        if (id == Guid.Empty)
            return null;

        try
        {
            return PlexCredentials.Read(id) is { IsUsable: true } stored
                ? new PlexCredential(
                    stored.Token, stored.ServerPath, stored.MachineIdentifier, stored.Revision)
                : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// The revision a checked token configuration gets, delegated to the credential type so the
    /// rule is a pure function that can be asserted without a window.
    ///
    /// <para><b>Why "the same secret" keeps the old revision.</b> A revision identifies one token
    /// configuration, and everything that grants authority is compared against it: a running
    /// relay ends when it changes, and the listing cache is invalidated when it changes. Re-checking
    /// an unchanged token - which the editor's Check button does by design, since it is also the
    /// row's Test - must therefore not look like a replacement. Minting a fresh revision per press
    /// would cut a playback for nothing, and would throw away a listing for a check that changed
    /// nothing the person can see.</para>
    ///
    /// <para><b>Editing no source passes no stored credential</b>, so a new source always gets a
    /// fresh revision - see <see cref="PlexCredential.RevisionForCheckedToken"/>.</para>
    /// </summary>
    private string PlexRevisionForCheckedToken(string token, PlexServer server, string machineIdentifier) =>
        PlexCredential.RevisionForCheckedToken(
            _editing == Guid.Empty ? null : StoredPlexToken(_editing),
            token,
            server,
            machineIdentifier);

    /// <summary>
    /// Shows whether the editor currently holds a usable Plex token for the address on screen.
    ///
    /// <para><b>The address is part of the answer, and so is the server.</b> A token was configured
    /// for one deployment, so editing the address has to read as "paste a token again" rather than
    /// as "connected" - otherwise the first request would be a token offered to a server it was
    /// never authorised for. The server identity cannot be re-read here without a request, so the
    /// state line reports what the ADDRESS comparison says and the server identity is checked at
    /// scan time; the wording claims no more than that.</para>
    /// </summary>
    private void ApplyPlexState(PlexCredential? session)
    {
        var lang = AppContext.AppLang;

        var applies = session is { IsUsable: true } usable
            && PlexServerUri.TryNormalize(_root.Text, out var server, out _)
            && usable.AppliesTo(server);

        _plexState.Text = applies ? lang.RemoteLibraryPlexTokenAccepted : string.Empty;

        _plexState.Visibility = _plexState.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// The Plex token configuration the editor's current contents stand for, or null when there is
    /// none.
    ///
    /// <para><b>Three cases, and the order matters.</b> The person just pressed Check with this
    /// token - then that configuration is what the editor means. The token box was left empty and a
    /// configuration is already stored for this address - then that one is kept, which is what makes
    /// a rename or a library change cost no re-paste. Anything else is "no configuration", and the
    /// caller refuses - with a sentence chosen by <see cref="PlexTokenRefusal"/> so that a token
    /// which was typed but never verified is not reported as a missing one.</para>
    ///
    /// <para><b>A kept configuration keeps its revision.</b> Minting a new one on every edit would
    /// make an unchanged token look replaced, and end a playback relay for an edit that never
    /// touched the secret.</para>
    /// </summary>
    private PlexCredential? ResolvePlexTokenForEditor()
    {
        if (!PlexServerUri.TryNormalize(_root.Text, out var server, out _))
            return null;

        // Just checked during this edit session, and for the address now on screen.
        if (_pendingPlexToken is { IsUsable: true } typed && typed.AppliesTo(server))
            return typed;

        // Nothing typed in the token box: keep whatever is stored, for this address only.
        if (_plexToken.Password.Length == 0 && _editing != Guid.Empty)
        {
            var stored = StoredPlexToken(_editing);

            if (stored is { IsUsable: true } kept && kept.AppliesTo(server))
                return kept;
        }

        return null;
    }

    /// <summary>
    /// Which sentence a refused Plex token deserves.
    ///
    /// <para><b>Two states, two remedies.</b> A token typed but never checked needs one button
    /// press; an empty box needs a token - whether because nothing was ever stored, or because what
    /// was stored belongs to the address this source used to name. Reporting the first as "you have
    /// not entered a token" is false, and the person would go looking for a field they had already
    /// filled.</para>
    /// </summary>
    private string PlexTokenRefusal() =>
        _plexToken.Password.Length > 0
            ? AppContext.AppLang.RemoteLibraryPlexTokenCheckNeeded
            : AppContext.AppLang.RemoteLibraryPlexTokenNeeded;

    /// <summary>
    /// Verifies the token in the editor against the server in the editor, and holds the result for
    /// Accept.
    ///
    /// <para><b>What "check" means here, stated exactly.</b> Nothing is exchanged and no account is
    /// bound: the button reads <c>GET /</c> for the server's identity, then lists the library
    /// sections. Those two requests answer the only three questions this entry point can answer -
    /// the host speaks PMS, the token is accepted, and the account behind it may read a library.
    /// The token is spent on exactly those requests and is not written anywhere until the dialog is
    /// accepted.</para>
    ///
    /// <para><b>Why the identity is read first.</b> A token configuration is bound to a
    /// deployment, not just to an address. Recording the identifier the server reports is what
    /// lets a later scan tell a rebuilt container from the one this token belongs to.</para>
    ///
    /// <para>A second press cancels the first, exactly like the other protocols' tests: the answer
    /// to a question the person has already changed is not worth waiting for.</para>
    /// </summary>
    private async Task CheckPlexTokenAsync()
    {
        if (!PlexServerUri.TryNormalize(_root.Text, out var server, out _))
        {
            ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryPlexInvalidUrl);

            return;
        }

        var typed = _plexToken.Password;

        // An empty box means "check what is already stored" on an edit - the same convention the
        // other protocols use - and "nothing to check" on a new source.
        var token = typed.Length > 0
            ? typed
            : _editing == Guid.Empty ? string.Empty : StoredPlexToken(_editing)?.Token ?? string.Empty;

        if (token.Length == 0)
        {
            ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryPlexTokenNeeded);

            return;
        }

        if (_probe is not null)
        {
            _probe.Cancel();

            return;
        }

        var cts = new CancellationTokenSource();
        _probe = cts;

        _plexCheck.IsEnabled = false;
        ShowStatus(InfoBarSeverity.Informational, AppContext.AppLang.RemoteLibraryScanning);

        try
        {
            // A throwaway id for the client identifier when this is a new source: the record has no
            // id yet, and the identifier is re-derived from the record's eventual id on accept. It
            // therefore only has to be unique for this attempt.
            var provisional = _editing != Guid.Empty ? _editing : Guid.NewGuid();

            var identity = await PlexClient.ReadIdentityAsync(
                server, token, provisional, PlexClient.ProbeTimeout, cts.Token);

            if (_closed)
                return;

            if (!identity.IsUsable)
            {
                FailPlexCheck(identity.Status, server);
                return;
            }

            // The identity is good, so the deployment is a PMS. Now prove the TOKEN is accepted
            // and that this account may read something: the sections request is the cheapest
            // authenticated one, and it is what the first scan will ask for anyway.
            //
            // The revision of THAT configuration: a re-check of the token already stored for this
            // server keeps it, and anything else - a new token, another account's token for the
            // same machine, a first check - mints a fresh one. Minting on every check would end a
            // running playback's grant for a press that changed nothing about the secret, which is
            // the same mistake the keep-path below avoids.
            var revision = PlexRevisionForCheckedToken(token, server, identity.MachineIdentifier);

            var credential = new PlexCredential(
                token,
                PlexCredential.IdentityOf(server),
                identity.MachineIdentifier,
                revision);

            var sections = await PlexClient.ListSectionsAsync(
                server, credential, token, provisional, PlexClient.ProbeTimeout, cts.Token);

            if (_closed)
                return;

            if (sections.Status != PlexStatus.Available)
            {
                FailPlexCheck(sections.Status, server);
                return;
            }

            _pendingPlexToken = credential;
            _plexTokenDecided = true;
            _editingProtocol = RemoteProtocols.Plex;

            // The token is not needed in the box any more and is not kept there: it was spent on
            // two requests, and leaving it on screen is one more place it can be read.
            _plexToken.Password = string.Empty;

            ShowStatus(
                InfoBarSeverity.Success,
                $"{AppContext.AppLang.RemoteLibraryPlexTokenAccepted}: {server.Uri.Authority}"
                + $"  ·  {sections.Entries.Count}");

            ApplyPlexState(credential);
        }
        catch (OperationCanceledException)
        {
            // The dialog closed, or the button was pressed again.
        }
        catch (Exception ex)
        {
            // LOGGED, not just shown: one sentence about the TOKEN sends a person to fetch a new
            // one when the real problem was an unusable address or a client that never sent a
            // request. The token itself is never in the message.
            _logger.Warn(ex, "plex token check failed");

            if (!_closed)
                ShowStatus(InfoBarSeverity.Warning, AppContext.AppLang.RemoteLibraryPlexTokenNeeded);
        }
        finally
        {
            if (ReferenceEquals(_probe, cts))
                _probe = null;

            cts.Dispose();

            if (!_closed)
                _plexCheck.IsEnabled = true;
        }
    }

    /// <summary>
    /// Reports why a token check did not produce a usable configuration, and clears any pending
    /// one.
    ///
    /// <para><b>Five sentences, because they are five different problems.</b> A rejected token
    /// (fetch a current one), an account that may not read this (ask whoever owns the server), a
    /// server that is starting up (wait), a server that could not be reached (check the address and
    /// the network) and an answer this client could not read (check what is listening on that
    /// port, and whether it is Plex at all). Reporting all five as "the token was refused" sends
    /// four of them to a fix that cannot work.</para>
    /// </summary>
    private void FailPlexCheck(PlexStatus status, PlexServer server)
    {
        _pendingPlexToken = null;
        _plexTokenDecided = false;

        var message = status switch
        {
            PlexStatus.TokenRejected => AppContext.AppLang.RemoteLibraryPlexTokenRefused,
            PlexStatus.AccessDenied => AppContext.AppLang.RemoteLibraryStatusAccessDenied,
            PlexStatus.Maintenance => AppContext.AppLang.RemoteLibraryPlexMaintenance,
            PlexStatus.TimedOut => AppContext.AppLang.RemoteLibraryStatusTimedOut,
            PlexStatus.Unreachable => AppContext.AppLang.RemoteLibraryStatusUnavailable,
            PlexStatus.Malformed => AppContext.AppLang.RemoteLibraryPlexUnreadable,
            PlexStatus.Missing => AppContext.AppLang.RemoteLibraryPlexInvalidUrl,
            _ => AppContext.AppLang.RemoteLibraryPlexTokenNeeded,
        };

        _logger.Warn(
            "plex token check ended as {Status} for {Address}", status, server.Uri.Authority);

        ShowStatus(
            status == PlexStatus.TokenRejected ? InfoBarSeverity.Warning : InfoBarSeverity.Error,
            message);

        ApplyPlexState(null);
    }

    /// <summary>True when one source has a stored Plex token, for the editor and removal.</summary>
    private static bool HasPlexToken(Guid id)
    {
        try
        {
            return PlexCredentials.Exists(id);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private void SelectProtocol(string? protocol)
    {
        var normalized = RemoteMediaSource.NormalizeProtocol(protocol);

        _editingProtocol = normalized;

        _protocol.SelectedIndex = normalized switch
        {
            var value when string.Equals(value, RemoteProtocols.WebDav, StringComparison.OrdinalIgnoreCase) => 1,
            var value when string.Equals(value, RemoteProtocols.Jellyfin, StringComparison.OrdinalIgnoreCase) => 2,
            var value when string.Equals(value, RemoteProtocols.Emby, StringComparison.OrdinalIgnoreCase) => 3,
            var value when string.Equals(value, RemoteProtocols.Plex, StringComparison.OrdinalIgnoreCase) => 4,
            _ => 0,
        };

        ApplyProtocolChrome();
    }

    private string SelectedProtocol =>
        _protocol.SelectedItem is ComboBoxItem { Tag: string tag }
            ? tag
            : RemoteProtocols.Smb;

    /// <summary>
    /// Shows the fields the chosen protocol has, and relabels the root field.
    ///
    /// <para>The root field's header and placeholder change with the protocol because a
    /// share path, a collection address and a server address are not three spellings of one
    /// thing: a person who sees <c>\\server\share</c> while the protocol says Jellyfin has
    /// been told two contradictory things at once.</para>
    /// </summary>
    private void ApplyProtocolChrome()
    {
        var lang = AppContext.AppLang;
        var protocol = SelectedProtocol;
        var dav = string.Equals(protocol, RemoteProtocols.WebDav, StringComparison.OrdinalIgnoreCase);
        var jellyfin = string.Equals(protocol, RemoteProtocols.Jellyfin, StringComparison.OrdinalIgnoreCase);
        var emby = string.Equals(protocol, RemoteProtocols.Emby, StringComparison.OrdinalIgnoreCase);
        var plex = string.Equals(protocol, RemoteProtocols.Plex, StringComparison.OrdinalIgnoreCase);

        _root.Header = plex
            ? lang.RemoteLibraryPlexUrl
            : emby ? lang.RemoteLibraryEmbyUrl
            : jellyfin ? lang.RemoteLibraryJellyfinUrl
            : dav ? lang.RemoteLibraryDavUrl
            : lang.RemoteLibraryUncPath;

        _root.PlaceholderText = plex
            ? lang.RemoteLibraryPlexUrlPlaceholder
            : emby ? lang.RemoteLibraryEmbyUrlPlaceholder
            : jellyfin ? lang.RemoteLibraryJellyfinUrlPlaceholder
            : dav ? lang.RemoteLibraryDavUrlPlaceholder
            : @"\\server\share\folder";

        AutomationProperties.SetName(_root, _root.Header as string ?? string.Empty);

        _davCredentials.Visibility = dav ? Visibility.Visible : Visibility.Collapsed;
        _jellyfinFields.Visibility = jellyfin ? Visibility.Visible : Visibility.Collapsed;
        _embyFields.Visibility = emby ? Visibility.Visible : Visibility.Collapsed;
        _plexFields.Visibility = plex ? Visibility.Visible : Visibility.Collapsed;

        // "Connect without a password" disables the two fields instead of hiding them:
        // hiding the user name would look like the source has no account at all, and an
        // account with a blank password is a real thing this must not silently change.
        var anonymous = _davAnonymous.IsChecked == true;

        _davUser.IsEnabled = dav && !anonymous;
        _davPassword.IsEnabled = dav && !anonymous;

        // A session obtained for the protocol that is no longer selected cannot be handed to
        // the page: switching a source from Jellyfin to a share must not leave a Jellyfin
        // token for it - and switching it to Emby must not leave the Jellyfin token as the
        // Emby one either.
        if (!jellyfin)
        {
            _pendingJellyfinSession = null;
            _pendingJellyfinUserId = string.Empty;
            _pendingJellyfinSource = Guid.Empty;
        }

        if (!emby)
        {
            _pendingEmbySession = null;
            _pendingEmbyUserId = string.Empty;
            _pendingEmbyServerId = string.Empty;
        }

        // A token obtained for the protocol that is no longer selected cannot be handed to the
        // page either: switching a source from Plex to a share must not leave a Plex token for it.
        if (!plex)
        {
            _pendingPlexToken = null;
            _plexTokenDecided = false;
        }

        ClearStatus();
    }

    private void ShowEditor()
    {
        ClearStatus();

        _editor.Visibility = Visibility.Visible;

        RefreshEditorChrome();

        _name.Focus(FocusState.Programmatic);
    }

    private void HideEditor()
    {
        _editor.Visibility = Visibility.Collapsed;
        _editing = Guid.Empty;

        ClearStatus();
    }

    private void RefreshEditorChrome()
    {
        var lang = AppContext.AppLang;
        var adding = _editing == Guid.Empty;
        var editing = _editor.Visibility == Visibility.Visible;

        _commitButton.Content = adding ? lang.RemoteLibraryAdd : lang.RemoteLibrarySaveAction;
        _addButton.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;

        AutomationProperties.SetName(_commitButton, _commitButton.Content as string ?? lang.RemoteLibrarySaveAction);
    }

    /// <summary>
    /// Reads the editor into a source, or reports what is wrong with it.
    ///
    /// <para>Validation is the record's own (<see cref="RemoteMediaSource.TryCreate"/>),
    /// not a second copy here: the dialog can only refuse what the store would
    /// refuse, which is what keeps "the dialog accepted it and the save rejected it"
    /// from being a reachable state. The one rule the dialog does NOT restate is the
    /// duplicate root, which needs the whole list and is checked by
    /// <see cref="RemoteMediaSourceStore.Upsert"/> in <see cref="CommitEditor"/>.</para>
    /// </summary>
    private bool TryReadEditor(out RemoteMediaSource? source)
    {
        source = null;

        var kinds = RemoteMediaKinds.None;

        if (_music.IsChecked == true)
            kinds |= RemoteMediaKinds.Music;

        if (_video.IsChecked == true)
            kinds |= RemoteMediaKinds.Video;

        var protocol = SelectedProtocol;
        var dav = string.Equals(protocol, RemoteProtocols.WebDav, StringComparison.OrdinalIgnoreCase);
        var jellyfin = string.Equals(protocol, RemoteProtocols.Jellyfin, StringComparison.OrdinalIgnoreCase);
        var emby = string.Equals(protocol, RemoteProtocols.Emby, StringComparison.OrdinalIgnoreCase);
        var plex = string.Equals(protocol, RemoteProtocols.Plex, StringComparison.OrdinalIgnoreCase);

        if (kinds == RemoteMediaKinds.None)
        {
            ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryInvalidSource);

            return false;
        }

        if (!RemoteMediaSource.TryCreate(_name.Text, _root.Text, kinds, protocol, out var created, out var error))
        {
            // The five protocols fail for different reasons, so they get different sentences:
            // telling a person to enter a Windows share path when the field holds a server address
            // is advice that cannot be followed.
            ShowStatus(
                InfoBarSeverity.Error,
                plex ? AppContext.AppLang.RemoteLibraryPlexInvalidUrl
                    : emby ? AppContext.AppLang.RemoteLibraryEmbyInvalidUrl
                    : jellyfin ? AppContext.AppLang.RemoteLibraryJellyfinInvalidUrl
                    : error == RemoteSourceError.InvalidWebDavRoot || dav
                        ? AppContext.AppLang.RemoteLibraryDavInvalidUrl
                        : AppContext.AppLang.RemoteLibraryInvalidSource);

            return false;
        }

        // Editing keeps the ID, which is what makes a rename keep the cache and the
        // row's position. Creating a new record from an edit would look identical on
        // screen and silently start a second source.
        source = _editing == Guid.Empty ? created : created! with { Id = _editing };

        // A Jellyfin source needs an account and a session: without one the scan can only
        // say "sign in", and a row that can never show anything is worse than a refusal at
        // the point where the person can still do something about it. The session is not part
        // of the record - it is held here and applied on Accept.
        if (jellyfin)
        {
            var session = ResolveJellyfinSessionForEditor();

            if (session is not { IsUsable: true })
            {
                ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryJellyfinSignInNeeded);

                return false;
            }

            _pendingJellyfinSession = session;

            if (_pendingJellyfinUserId.Length == 0)
            {
                ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryJellyfinSignInNeeded);

                return false;
            }

            source = source! with { JellyfinUserId = _pendingJellyfinUserId };
            _pendingJellyfinSource = source.Id;
        }
        else
        {
            _pendingJellyfinSession = null;
            _pendingJellyfinUserId = string.Empty;
            _pendingJellyfinSource = Guid.Empty;
        }

        // The same rule for Emby: without an account and a session the scan can only say
        // "sign in", and a row that can never show anything is worse than a refusal at the
        // point where the person can still do something about it.
        if (emby)
        {
            var session = ResolveEmbySessionForEditor();

            if (session is not { IsUsable: true })
            {
                ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryEmbySignInNeeded);

                return false;
            }

            if (_pendingEmbyUserId.Length == 0)
            {
                ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryEmbySignInNeeded);

                return false;
            }

            _pendingEmbySession = session;

            source = source! with
            {
                EmbyUserId = _pendingEmbyUserId,
                EmbyServerId = _pendingEmbyServerId,
            };
        }
        else
        {
            _pendingEmbySession = null;
            _pendingEmbyUserId = string.Empty;
            _pendingEmbyServerId = string.Empty;
        }

        // The Plex rule, with one difference and one deliberately missing step. The difference:
        // the record carries the SERVER's identity rather than an account's, because a PMS token
        // answers nothing about whose account it is. The missing step: there is no exchange, so
        // what is required is a token configuration the person has already obtained - and a source
        // saved without one would be a row that can never answer.
        if (plex)
        {
            var token = ResolvePlexTokenForEditor();

            if (token is not { IsUsable: true } resolved)
            {
                ShowStatus(InfoBarSeverity.Error, PlexTokenRefusal());

                return false;
            }

            _pendingPlexToken = resolved;
            _plexTokenDecided = true;

            // BOTH halves of the binding are written from the token configuration that was just
            // resolved: which server this is, and WHICH token configuration it is. The second is
            // not decoration - two accounts on one server have one machine identifier, so a
            // record carrying only the first cannot tell the person's new token from the old one,
            // and every cache keyed on "same server" would keep the previous account's listing.
            source = source! with
            {
                PlexMachineIdentifier = resolved.MachineIdentifier,
                PlexCredentialRevision = resolved.Revision,
            };
        }
        else
        {
            _pendingPlexToken = null;
            _plexTokenDecided = false;
        }

        // The secret never enters the record. It is held here and applied on Accept,
        // which is also where "the box was left empty" is resolved: unchanged means
        // keep, and only the anonymous check box clears.
        _pendingPassword = null;
        _clearPassword = false;

        if (dav)
        {
            var anonymous = _davAnonymous.IsChecked == true;
            var typedPassword = _davPassword.Password;
            var stored = _editing == Guid.Empty ? null : StoredCredential(_editing);
            var typedUser = _davUser.Text.Trim();

            if (anonymous)
            {
                _clearPassword = true;
            }
            else if (typedPassword.Length > 0)
            {
                _pendingPassword = typedPassword;
            }
            else if (stored is { IsUsable: true } kept)
            {
                // The password box is empty because a stored secret is never shown, so an
                // empty box means "keep the stored password" - but only for the account it
                // was stored for. Sending the previous account's secret to a different
                // account is exactly the "one source's credential reaching another"
                // failure this feature must not have, so a changed user name with no new
                // password is REFUSED rather than silently kept or silently dropped.
                if (!string.Equals(typedUser, kept.User, StringComparison.Ordinal))
                {
                    ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryDavPasswordNeeded);

                    return false;
                }
            }
            else if (typedUser.Length > 0)
            {
                // A user name with no password and nothing stored: half a credential is
                // not one, and guessing that the person meant anonymous would make the
                // source fail with a 401 nobody asked for.
                ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryDavPasswordNeeded);

                return false;
            }
            else
            {
                // Nothing typed and nothing stored: an anonymous source, which is what
                // the fields already say. Recorded so a protocol switch cannot leave a
                // credential the file no longer mentions.
                _clearPassword = true;
            }
        }

        return true;
    }

    /// <summary>Validates the editor and, when it is usable, adds or replaces one row.</summary>
    private bool CommitEditor()
    {
        if (_editor.Visibility != Visibility.Visible)
            return true;

        if (!TryReadEditor(out var source))
            return false;

        IReadOnlyList<RemoteMediaSource> next;

        try
        {
            next = RemoteMediaSourceStore.Upsert(_sources, source!);
        }
        catch (InvalidDataException)
        {
            // The only thing Upsert refuses once the record's own fields passed:
            // another source already uses this root.
            ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryDuplicateRoot);

            return false;
        }

        // The credential decision is recorded HERE rather than at Accept, because this
        // is the moment the record's id is known: a new source gets its id from
        // TryCreate, and the store is keyed by that id.
        var id = source!.Id;

        if (source.IsWebDav)
        {
            if (_clearPassword)
            {
                _credentialChanges[id] = null;
            }
            else if (_pendingPassword is { Length: > 0 } typed)
            {
                _credentialChanges[id] = new WebDavCredential(_davUser.Text.Trim(), typed);
            }
        }
        else if (_hasCredential?.Invoke(id) == true)
        {
            // Switching an existing source to SMB or Jellyfin takes its WebDAV password with
            // it: a secret kept for a protocol the source no longer uses is a secret nothing
            // will ever read or delete. Recorded ONLY when there is something to remove -
            // recording a deletion for every edited share would write to the credential store
            // on edits that have nothing to do with credentials.
            _credentialChanges[id] = null;
        }

        // The session decision, keyed by the same id. A Jellyfin record gets the session the
        // editor resolved; anything else records a deletion only if a session existed, so
        // editing a share never writes to the Jellyfin store.
        if (source.IsJellyfin)
        {
            _jellyfinSessions[id] = _pendingJellyfinSession;
        }
        else if (HasJellyfinSession(id))
        {
            _jellyfinSessions[id] = null;
        }

        // And the Emby decision, on its own store: a source switched between the two media
        // servers records a deletion for the one it left, so neither store keeps a token
        // nothing will read.
        if (source.IsEmby)
        {
            _embySessions[id] = _pendingEmbySession;
        }
        else if (HasEmbySession(id))
        {
            _embySessions[id] = null;
        }

        // And the Plex decision, on its own store. Recorded only when the editor actually made one -
        // a token was checked, or kept, or the source stopped being Plex - so editing a share never
        // writes to the Plex store.
        if (source.IsPlex && _plexTokenDecided)
        {
            _plexTokens[id] = _pendingPlexToken;
        }
        else if (!source.IsPlex && HasPlexToken(id))
        {
            _plexTokens[id] = null;
        }

        _pendingJellyfinSession = null;
        _pendingJellyfinUserId = string.Empty;
        _pendingJellyfinSource = Guid.Empty;

        _pendingEmbySession = null;
        _pendingEmbyUserId = string.Empty;
        _pendingEmbyServerId = string.Empty;

        _pendingPlexToken = null;
        _plexTokenDecided = false;

        _sources.Clear();
        _sources.AddRange(next);

        HideEditor();
        RebuildRows();

        return true;
    }

    /// <summary>True when one source has a stored Jellyfin session, for the editor and removal.</summary>
    private static bool HasJellyfinSession(Guid id)
    {
        try
        {
            return JellyfinCredentials.Exists(id);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>True when one source has a stored Emby session, for the editor and removal.</summary>
    private static bool HasEmbySession(Guid id)
    {
        try
        {
            return EmbyCredentials.Exists(id);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private void Remove(RemoteMediaSource source)
    {
        _sources.RemoveAll(candidate => candidate.Id == source.Id);

        // Removing a row removes its credential too, and saying so here is what makes
        // that true even if the dialog is accepted without any other edit. The page
        // applies it after the save, like every other credential decision.
        _credentialChanges[source.Id] = null;

        if (HasJellyfinSession(source.Id))
            _jellyfinSessions[source.Id] = null;

        if (HasEmbySession(source.Id))
            _embySessions[source.Id] = null;

        if (HasPlexToken(source.Id))
            _plexTokens[source.Id] = null;

        if (_editing == source.Id)
            HideEditor();

        RebuildRows();
    }

    /// <summary>
    /// One connection test, against what the editor currently says.
    ///
    /// <para>Probes the ROOT, not the saved record: a row does not have to be saved
    /// to be testable, which is the whole point of a test button beside an editor.
    /// A second press cancels the first.</para>
    /// </summary>
    private async Task TestAsync()
    {
        var protocol = SelectedProtocol;
        var dav = string.Equals(protocol, RemoteProtocols.WebDav, StringComparison.OrdinalIgnoreCase);
        var jellyfin = string.Equals(protocol, RemoteProtocols.Jellyfin, StringComparison.OrdinalIgnoreCase);
        var emby = string.Equals(protocol, RemoteProtocols.Emby, StringComparison.OrdinalIgnoreCase);
        var plex = string.Equals(protocol, RemoteProtocols.Plex, StringComparison.OrdinalIgnoreCase);

        if (jellyfin)
        {
            // A Jellyfin "test" is the sign-in itself: the smallest request that proves the
            // host answers, the account is good AND the address is a Jellyfin server is
            // AuthenticateByName, because nothing else needs a token to reach. Asking for a
            // route that answers anonymously would prove only that something is listening.
            await SignInJellyfinAsync();

            return;
        }

        if (emby)
        {
            // The same reasoning, on the other media server: a sign-in proves the host, the
            // account, and that a route under /emby/ is what it answers.
            await SignInEmbyAsync();

            return;
        }

        if (plex)
        {
            // The same reasoning again, on the protocol with no exchange: two requests - the
            // identity and the section list - prove the host speaks PMS, the token is accepted,
            // and the account may read a library. There is no sign-in to perform, so the editor's
            // Check IS the test.
            await CheckPlexTokenAsync();

            return;
        }

        if (dav)
        {
            if (!WebDavUri.TryNormalize(_root.Text, out var root, out _))
            {
                ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryDavInvalidUrl);

                return;
            }

            // The credential being TESTED is the one in the editor: a row does not have
            // to be saved to be testable, and a test that used a stored password would
            // answer about a different account than the one on screen.
            var typed = _davAnonymous.IsChecked != true && _davPassword.Password.Length > 0
                ? new WebDavCredential(_davUser.Text.Trim(), _davPassword.Password)
                : _davAnonymous.IsChecked == true
                    ? null
                    : StoredCredential(_editing);

            await TestDavAsync(_name.Text, root!.Uri.AbsoluteUri, typed);

            return;
        }

        if (!RemoteMediaSource.TryNormalizeUnc(_root.Text, out var unc))
        {
            ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryInvalidSource);

            return;
        }

        await TestRootAsync(_name.Text, unc);
    }

    /// <summary>The credential already stored for a source, or null.</summary>
    private static WebDavCredential? StoredCredential(Guid id)
    {
        if (id == Guid.Empty)
            return null;

        try
        {
            return WebDavCredentials.Read(id) is { IsUsable: true } stored
                ? new WebDavCredential(stored.User, stored.Password)
                : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// The session the editor's current contents stand for, or null when there is none.
    ///
    /// <para><b>Three cases, and the order matters.</b> The person just pressed Sign in with
    /// this account - then that session is what the editor means. The password box was left
    /// empty and a session is already stored for this address - then that session is kept,
    /// which is what makes a rename or a library change cost no sign-in. Anything else is "no
    /// session", and the caller refuses rather than inventing one.</para>
    ///
    /// <para><b>The address is the check, not the box.</b> A session obtained for
    /// <c>http://host:8096</c> is not offered for a record now pointing at
    /// <c>http://other:8096</c>, because that would be a credential sent somewhere it was
    /// never issued.</para>
    /// </summary>
    private JellyfinCredential? ResolveJellyfinSessionForEditor()
    {
        if (!JellyfinServerUri.TryNormalize(_root.Text, out var server, out _))
            return null;

        // Signed in during this edit session, and for the address now on screen.
        if (_pendingJellyfinSession is { IsUsable: true } typed && typed.AppliesTo(server))
            return typed;

        // Nothing typed in the password box: keep whatever is stored, for this account and
        // this server only.
        if (_jellyfinPassword.Password.Length == 0 && _editing != Guid.Empty)
        {
            var stored = StoredJellyfinSession(_editing);

            if (stored is { IsUsable: true } kept
                && kept.AppliesTo(server)
                && string.Equals(kept.User, _jellyfinUser.Text.Trim(), StringComparison.Ordinal))
            {
                _pendingJellyfinUserId = _pendingJellyfinUserId.Length > 0
                    ? _pendingJellyfinUserId
                    : string.Empty;

                return kept;
            }
        }

        return null;
    }

    /// <summary>
    /// The Emby session the editor's current contents stand for, or null when there is none.
    ///
    /// <para><b>The same three cases and the same order</b> as the Jellyfin resolver: the
    /// session just obtained in this edit session wins if it was minted for the address on
    /// screen; otherwise an untouched password box keeps whatever is stored - but only for the
    /// account AND the server it was stored for, because an Emby token is bound to both.</para>
    /// </summary>
    private EmbyCredential? ResolveEmbySessionForEditor()
    {
        if (!EmbyServerUri.TryNormalize(_root.Text, out var server, out _))
            return null;

        if (_pendingEmbySession is { IsUsable: true } typed && typed.AppliesTo(server))
            return typed;

        if (_embyPassword.Password.Length == 0 && _editing != Guid.Empty)
        {
            var stored = StoredEmbySession(_editing);

            if (stored is { IsUsable: true } kept
                && kept.AppliesTo(server)
                && string.Equals(kept.User, _embyUser.Text.Trim(), StringComparison.Ordinal)
                && (_pendingEmbyUserId.Length == 0 || kept.MatchesAccount(_pendingEmbyUserId)))
            {
                // The ids the stored session already carries are the ones the record needs:
                // an untouched edit keeps them, which is what makes a rename cost no sign-in.
                _pendingEmbyUserId = kept.UserId;
                _pendingEmbyServerId = kept.ServerId;

                return kept;
            }
        }

        return null;
    }

    /// <summary>
    /// Exchanges the typed password for an Emby session token, and holds the result for
    /// Accept.
    ///
    /// <para><b>The password is used here and nowhere else.</b> It is not put on the record, not
    /// written to a file, and not logged; what survives the call is the token, the account ids
    /// the server reported, and the server identity the token was minted for.</para>
    ///
    /// <para><b>Why three ids and not just the token.</b> Emby's routes name the user in the
    /// path, so the account id is needed on every request; the server id is the server's own
    /// answer about which deployment this is. Neither is a secret, and both are recorded on the
    /// source so a later scan can ask for the right account without spending the token to find
    /// out who it belongs to.</para>
    ///
    /// <para>A second press cancels the first, exactly like the connection tests: the answer to
    /// a question the person has already changed is not worth waiting for.</para>
    /// </summary>
    private async Task SignInEmbyAsync()
    {
        if (!EmbyServerUri.TryNormalize(_root.Text, out var server, out _))
        {
            ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryEmbyInvalidUrl);

            return;
        }

        var user = _embyUser.Text.Trim();
        var password = _embyPassword.Password;

        if (user.Length == 0 || password.Length == 0)
        {
            ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryEmbySignInRefused);

            return;
        }

        if (_probe is not null)
        {
            _probe.Cancel();

            return;
        }

        var cts = new CancellationTokenSource();
        _probe = cts;

        _embySignIn.IsEnabled = false;
        ShowStatus(InfoBarSeverity.Informational, AppContext.AppLang.RemoteLibraryScanning);

        try
        {
            // A throwaway id for the sign-in's device id when this is a new source: the record
            // has no id yet, and the token is re-filed under the record's eventual id on accept.
            var provisional = _editing != Guid.Empty ? _editing : Guid.NewGuid();

            var (status, credential) = await EmbyClient.AuthenticateAsync(
                server, provisional, user, password, EmbyClient.ProbeTimeout, cts.Token);

            if (_closed)
                return;

            if (status != EmbyStatus.Available || !credential.IsUsable)
            {
                _pendingEmbySession = null;
                _pendingEmbyUserId = string.Empty;
                _pendingEmbyServerId = string.Empty;

                // Three sentences, because they are three different problems: the account was
                // refused (change it), the server could not be reached or did not answer (check
                // the address and the network), and the server answered something this client
                // could not read (check what is listening on that port, and whether it is Emby
                // rather than something else).
                var message = status switch
                {
                    EmbyStatus.TokenRejected => AppContext.AppLang.RemoteLibraryEmbySignInRefused,
                    EmbyStatus.TimedOut => AppContext.AppLang.RemoteLibraryStatusTimedOut,
                    EmbyStatus.Unreachable => AppContext.AppLang.RemoteLibraryStatusUnavailable,
                    EmbyStatus.Malformed => AppContext.AppLang.RemoteLibraryEmbyUnreadable,
                    EmbyStatus.Missing => AppContext.AppLang.RemoteLibraryJellyfinInvalidUrl,
                    EmbyStatus.AccessDenied => AppContext.AppLang.RemoteLibraryStatusAccessDenied,
                    _ => AppContext.AppLang.RemoteLibraryEmbySignInRefused,
                };

                _logger.Warn(
                    "emby sign-in ended as {Status} for {Address}", status, server.Uri.Authority);

                ShowStatus(
                    status == EmbyStatus.TokenRejected ? InfoBarSeverity.Warning : InfoBarSeverity.Error,
                    message);

                ApplyEmbyState(null);

                return;
            }

            _pendingEmbySession = credential;
            _pendingEmbyUserId = credential.UserId;
            _pendingEmbyServerId = credential.ServerId;
            _editingProtocol = RemoteProtocols.Emby;

            // The password is not needed any more and is not kept in the box: it was spent on
            // one exchange, and leaving it on screen is one more place it can be read.
            _embyPassword.Password = string.Empty;

            ShowStatus(
                InfoBarSeverity.Success,
                $"{AppContext.AppLang.RemoteLibraryEmbySignedIn}: {credential.User}  ·  {server.Uri.Authority}");

            ApplyEmbyState(credential);
        }
        catch (OperationCanceledException)
        {
            // The dialog closed, or the button was pressed again.
        }
        catch (Exception ex)
        {
            // LOGGED, not just shown, for the reason the Jellyfin handler records: one sentence
            // about the ACCOUNT sends a person to a fix that cannot work when the real problem
            // was an unusable address or a client that never sent a request.
            _logger.Warn(ex, "emby sign-in failed");

            if (!_closed)
                ShowStatus(InfoBarSeverity.Warning, AppContext.AppLang.RemoteLibraryEmbySignInRefused);
        }
        finally
        {
            if (ReferenceEquals(_probe, cts))
                _probe = null;

            cts.Dispose();

            if (!_closed)
                _embySignIn.IsEnabled = true;
        }
    }

    /// <summary>
    /// Exchanges the typed password for a session token, and holds the result for Accept.
    ///
    /// <para><b>The password is used here and nowhere else.</b> It is not put on the record,
    /// not written to a file, and not logged; what survives the call is the token. That is the
    /// task's "prefer a per-source session token over the password", and it is also the only
    /// arrangement in which a password typed into a manager dialog does not end up in a
    /// credential file that can sign in as the account.</para>
    ///
    /// <para>A second press cancels the first, exactly like the connection tests: the answer
    /// to a question the person has already changed is not worth waiting for.</para>
    /// </summary>
    private async Task SignInJellyfinAsync()
    {
        if (!JellyfinServerUri.TryNormalize(_root.Text, out var server, out _))
        {
            ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryJellyfinInvalidUrl);

            return;
        }

        var user = _jellyfinUser.Text.Trim();
        var password = _jellyfinPassword.Password;

        if (user.Length == 0 || password.Length == 0)
        {
            ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryJellyfinSignInRefused);

            return;
        }

        if (_probe is not null)
        {
            _probe.Cancel();

            return;
        }

        var cts = new CancellationTokenSource();
        _probe = cts;

        _jellyfinSignIn.IsEnabled = false;
        ShowStatus(InfoBarSeverity.Informational, AppContext.AppLang.RemoteLibraryScanning);

        try
        {
            // A throwaway id for the sign-in's device id when this is a new source: the record
            // has no id yet, and the token is re-filed under the record's eventual id on
            // accept. The device id therefore only has to be unique for this attempt.
            var provisional = _editing != Guid.Empty ? _editing : Guid.NewGuid();

            var (status, credential) = await JellyfinClient.AuthenticateAsync(
                server, provisional, user, password, JellyfinClient.ProbeTimeout, cts.Token);

            if (_closed)
                return;

            if (status != JellyfinStatus.Available || !credential.IsUsable)
            {
                _pendingJellyfinSession = null;
                _pendingJellyfinUserId = string.Empty;

                // Three sentences, because they are three different problems: the account was
                // refused (change it), the server could not be reached or did not answer
                // (check the address and the network), and the server answered something this
                // client could not read (check what is listening on that port). Reporting all
                // three as "the server refused this user name or password" sends two of them
                // to a fix that cannot work.
                var message = status switch
                {
                    JellyfinStatus.TokenRejected => AppContext.AppLang.RemoteLibraryJellyfinSignInRefused,
                    JellyfinStatus.TimedOut => AppContext.AppLang.RemoteLibraryStatusTimedOut,
                    JellyfinStatus.Unreachable => AppContext.AppLang.RemoteLibraryStatusUnavailable,
                    JellyfinStatus.Malformed => AppContext.AppLang.RemoteLibraryJellyfinUnreadable,
                    JellyfinStatus.AccessDenied => AppContext.AppLang.RemoteLibraryStatusAccessDenied,
                    _ => AppContext.AppLang.RemoteLibraryJellyfinSignInRefused,
                };

                _logger.Warn(
                    "jellyfin sign-in ended as {Status} for {Address}", status, server.Uri.Authority);

                ShowStatus(
                    status == JellyfinStatus.TokenRejected ? InfoBarSeverity.Warning : InfoBarSeverity.Error,
                    message);

                ApplyJellyfinState(null);

                return;
            }

            // The account's own id, which the record keeps. It is not a secret and it is what
            // lets a later scan ask for the right user's libraries without spending the token
            // to find out who it belongs to.
            var (meStatus, userId, _) = await JellyfinClient.WhoAmIAsync(
                server, credential, JellyfinClient.ProbeTimeout, cts.Token);

            if (_closed)
                return;

            if (meStatus != JellyfinStatus.Available)
            {
                _pendingJellyfinSession = null;
                _pendingJellyfinUserId = string.Empty;

                ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryJellyfinSignInNeeded);
                ApplyJellyfinState(null);

                return;
            }

            _pendingJellyfinSession = credential;
            _pendingJellyfinUserId = userId;
            _editingProtocol = RemoteProtocols.Jellyfin;

            // The password is not needed any more and is not kept in the box: it was spent on
            // one exchange, and leaving it on screen is one more place it can be read.
            _jellyfinPassword.Password = string.Empty;

            ShowStatus(
                InfoBarSeverity.Success,
                $"{AppContext.AppLang.RemoteLibraryJellyfinSignedIn}: {credential.User}  ·  {server.Uri.Authority}");

            ApplyJellyfinState(credential);
        }
        catch (OperationCanceledException)
        {
            // The dialog closed, or the button was pressed again.
        }
        catch (Exception ex)
        {
            // LOGGED, not just shown. "The server refused this user name or password" is a
            // sentence about the ACCOUNT, and the four ways to reach it - a 401, no loopback
            // socket, a type-initialisation failure in the shared client, an unusable address
            // - are four different problems with four different fixes. Showing the same
            // sentence for all of them sends the person to change a password that was never
            // the issue. Measured: this catch hid a failure that made every sign-in attempt
            // report "refused" while the server never received a request at all.
            _logger.Warn(ex, "jellyfin sign-in failed");

            if (!_closed)
                ShowStatus(InfoBarSeverity.Warning, AppContext.AppLang.RemoteLibraryJellyfinSignInRefused);
        }
        finally
        {
            if (ReferenceEquals(_probe, cts))
                _probe = null;

            cts.Dispose();

            if (!_closed)
                _jellyfinSignIn.IsEnabled = true;
        }
    }

    /// <summary>
    /// One WebDAV connection test.
    ///
    /// <para>A <c>Depth: 0</c> PROPFIND against the collection - the smallest request
    /// that proves both that the host answers and that it accepts this account. Like
    /// the share's probe it records nothing: a test is a question about right now, and
    /// filing its answer would let a probe look like a scan.</para>
    /// </summary>
    private async Task TestDavAsync(string label, string address, WebDavCredential? credential)
    {
        if (_probe is not null)
        {
            _probe.Cancel();

            return;
        }

        if (!WebDavUri.TryNormalize(address, out var root, out _))
        {
            ShowStatus(InfoBarSeverity.Error, AppContext.AppLang.RemoteLibraryDavInvalidUrl);

            return;
        }

        var cts = new CancellationTokenSource();
        _probe = cts;

        _test.IsEnabled = false;
        ShowStatus(InfoBarSeverity.Informational, AppContext.AppLang.RemoteLibraryScanning);

        try
        {
            var status = await WebDavBrowser.ProbeAsync(root, credential, WebDavBrowser.ProbeTimeout, cts.Token);

            if (_closed)
                return;

            ShowStatus(
                status == WebDavScanStatus.Available ? InfoBarSeverity.Success : InfoBarSeverity.Warning,
                $"{label}  ·  {address}  ·  {StatusText(RemoteScanStatusMap.From(status))}");
        }
        catch (OperationCanceledException)
        {
            // The dialog closed, or the button was pressed again.
        }
        catch (Exception)
        {
            if (!_closed)
                ShowStatus(InfoBarSeverity.Warning, $"{label}  ·  {StatusText(RemoteScanStatus.Unavailable)}");
        }
        finally
        {
            if (ReferenceEquals(_probe, cts))
                _probe = null;

            cts.Dispose();

            if (!_closed)
                _test.IsEnabled = true;
        }
    }

    /// <summary>
    /// One connection test against one root, from either button.
    ///
    /// <para>Not cached and not recorded: a test is a question about right now, and
    /// putting its answer into the page's cache would let one test look like a scan
    /// - replacing a source's cards with an empty listing, because a probe lists
    /// nothing.</para>
    /// </summary>
    private async Task TestRootAsync(string label, string root)
    {
        if (_probe is not null)
        {
            _probe.Cancel();

            return;
        }

        var cts = new CancellationTokenSource();
        _probe = cts;

        _test.IsEnabled = false;
        ShowStatus(InfoBarSeverity.Informational, AppContext.AppLang.RemoteLibraryScanning);

        try
        {
            var result = await SmbMediaBrowser.ProbeAsync(root, SmbMediaBrowser.ProbeTimeout, cts.Token);

            if (_closed)
                return;

            ShowStatus(
                result.Status == SmbScanStatus.Available ? InfoBarSeverity.Success : InfoBarSeverity.Warning,
                $"{label}  ·  {root}  ·  {StatusText(RemoteScanStatusMap.From(result.Status))}");
        }
        catch (OperationCanceledException)
        {
            // The dialog closed, or the button was pressed again.
        }
        catch (Exception)
        {
            if (!_closed)
                ShowStatus(InfoBarSeverity.Warning, $"{label}  ·  {StatusText(RemoteScanStatus.Unavailable)}");
        }
        finally
        {
            if (ReferenceEquals(_probe, cts))
                _probe = null;

            cts.Dispose();

            if (!_closed)
                _test.IsEnabled = true;
        }
    }

    private void ShowStatus(InfoBarSeverity severity, string message)
    {
        _status.Severity = severity;
        _status.Message = message;
        _status.IsOpen = true;
    }

    private void ClearStatus()
    {
        _status.Message = string.Empty;
        _status.IsOpen = false;
    }

    /// <summary>
    /// The Test button on a SAVED row, routed by the row's own protocol.
    ///
    /// <para><b>Why this is not one call for every row.</b> A row's root is an address in the
    /// protocol's own shape, and probing it with the wrong protocol's client does not fail
    /// honestly: a share is opened by the redirector, a collection by a PROPFIND, and a media
    /// server by a request that needs a token. Asking the share probe about
    /// <c>http://host:8096</c> answers "invalid share path", which is a sentence about the
    /// person's typing rather than about the server.</para>
    ///
    /// <para><b>The two media servers are probed by their view list.</b> That is the cheapest
    /// request that proves the host answers, the stored session is still live, and the address
    /// routes under the right API root - all three of which a "just sign in again" prompt would
    /// separately discover. A row with no stored session reports "sign in again" without a
    /// request, because there is nothing to prove.</para>
    /// </summary>
    private async Task TestSourceAsync(RemoteMediaSource source)
    {
        if (source.IsJellyfin)
        {
            var session = StoredJellyfinSession(source.Id);

            if (session is not { IsUsable: true } jellyfin || !source.HasJellyfinUser)
            {
                ShowStatus(
                    InfoBarSeverity.Warning,
                    $"{source.Name}  ·  {source.Root}  ·  {AppContext.AppLang.RemoteLibraryJellyfinSignInNeeded}");

                return;
            }

            await TestMediaServerAsync(
                source.Name,
                source.Root,
                async ct =>
                {
                    var listing = await JellyfinBrowser.ListLevelAsync(
                        source, jellyfin, string.Empty, 0, JellyfinClient.ProbeTimeout, ct);

                    return listing.Status == JellyfinStatus.Available
                        ? null
                        : StatusText(RemoteScanStatusMap.From(listing.Status));
                });

            return;
        }

        if (source.IsEmby)
        {
            var session = StoredEmbySession(source.Id);

            if (session is not { IsUsable: true } emby || !source.HasEmbyUser)
            {
                ShowStatus(
                    InfoBarSeverity.Warning,
                    $"{source.Name}  ·  {source.Root}  ·  {AppContext.AppLang.RemoteLibraryEmbySignInNeeded}");

                return;
            }

            await TestMediaServerAsync(
                source.Name,
                source.Root,
                async ct =>
                {
                    var listing = await EmbyBrowser.ListViewsAsync(
                        source, emby, EmbyClient.ProbeTimeout, ct);

                    return listing.Status == EmbyStatus.Available
                        ? null
                        : StatusText(RemoteScanStatusMap.From(listing.Status));
                });

            return;
        }

        if (source.IsPlex)
        {
            var session = StoredPlexToken(source.Id);

            if (session is not { IsUsable: true } plex)
            {
                ShowStatus(
                    InfoBarSeverity.Warning,
                    $"{source.Name}  ·  {source.Root}  ·  {AppContext.AppLang.RemoteLibraryPlexTokenNeeded}");

                return;
            }

            await TestMediaServerAsync(
                source.Name,
                source.Root,
                async ct =>
                {
                    // The same two questions the editor's Check asks, in the same order: which
                    // server is this, and may this token read a library. A row's Test must not
                    // answer a weaker question than the button that created it.
                    var identity = await PlexClient.ReadIdentityAsync(
                        source.PlexServer, plex.Token, source.Id, PlexClient.ProbeTimeout, ct);

                    if (!identity.IsUsable)
                        return StatusText(RemoteScanStatusMap.From(identity.Status));

                    // One address answering as ANOTHER installation is the state the recorded
                    // identifier exists to catch, and it is reported as "enter a token again"
                    // rather than as a connection failure.
                    if (!plex.MatchesServer(identity.MachineIdentifier))
                        return AppContext.AppLang.RemoteLibraryPlexTokenNeeded;

                    var listing = await PlexBrowser.ListSectionsAsync(
                        source, plex, plex.Token, PlexClient.ProbeTimeout, ct);

                    return listing.Status == PlexStatus.Available
                        ? null
                        : StatusText(RemoteScanStatusMap.From(listing.Status));
                });

            return;
        }

        if (source.IsWebDav)
        {
            await TestDavAsync(source.Name, source.Root, StoredCredential(source.Id));

            return;
        }

        await TestRootAsync(source.Name, source.Root);
    }

    /// <summary>
    /// One media-server probe, with the same shape as the other two: at most one in flight, a
    /// status line while it runs, and a sentence for every outcome.
    /// </summary>
    /// <param name="probe">
    /// The request, returning null on success or the failure's sentence.
    /// </param>
    private async Task TestMediaServerAsync(
        string label,
        string address,
        Func<CancellationToken, Task<string?>> probe)
    {
        if (_probe is not null)
        {
            _probe.Cancel();

            return;
        }

        var cts = new CancellationTokenSource();
        _probe = cts;

        _test.IsEnabled = false;
        ShowStatus(InfoBarSeverity.Informational, AppContext.AppLang.RemoteLibraryScanning);

        try
        {
            var failure = await probe(cts.Token);

            if (_closed)
                return;

            ShowStatus(
                failure is null ? InfoBarSeverity.Success : InfoBarSeverity.Warning,
                $"{label}  ·  {address}  ·  {(failure is null
                    ? AppContext.AppLang.RemoteLibraryStatusAvailable
                    : failure)}");
        }
        catch (OperationCanceledException)
        {
            // The dialog closed, or the button was pressed again.
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "media server probe failed");

            if (!_closed)
                ShowStatus(
                    InfoBarSeverity.Warning,
                    $"{label}  ·  {address}  ·  {StatusText(RemoteScanStatus.Unavailable)}");
        }
        finally
        {
            if (ReferenceEquals(_probe, cts))
                _probe = null;

            cts.Dispose();

            if (!_closed)
                _test.IsEnabled = true;
        }
    }
}
