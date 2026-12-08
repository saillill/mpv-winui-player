using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Platform.AppModel;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The network-source <em>surface</em>: the two buttons on a library's heading row,
/// the source filter, and the offline banner.
///
/// <para>Separate from <see cref="MpvPlayerPage.RemoteLibrary"/> (the file that owns
/// scanning and the cache) because the two answer different questions. This file
/// owns "what can the person press and what does it say"; that one owns "what does
/// the network say and what is cached". The shared state is the cache and the
/// filter, both declared there.</para>
///
/// <para><b>One entry per library, not one per app.</b> Both libraries get the same
/// two commands in the same place, because a share is not a music feature: the
/// report's shape was "the existing music and video libraries should carry a
/// shared network-source entry". They are the SAME two commands - one dialog, one
/// filter - wired twice, so the two libraries cannot drift.</para>
/// </summary>
public sealed partial class MpvPlayerPage
{
    /// <summary>True when the section on screen is one of the two libraries.</summary>
    private bool IsLibraryWithSources =>
        _librarySection is LibrarySectionMusic or LibrarySectionVideos;

    /// <summary>The kinds the section on screen is filtered by, or None.</summary>
    private RemoteMediaKinds SectionRemoteKinds => _librarySection switch
    {
        LibrarySectionMusic => RemoteAudioKinds,
        LibrarySectionVideos => RemoteVideoKinds,
        _ => RemoteMediaKinds.None,
    };

    /// <summary>Labels, glyphs and automation names for the two buttons and the banner.</summary>
    private void ApplyRemoteSourceStrings()
    {
        var lang = AppContext.AppLang;

        RemoteSourcesText.Text = lang.RemoteLibrarySources;
        AutomationProperties.SetName(RemoteSourcesButton, lang.RemoteLibraryManage);
        ToolTipService.SetToolTip(RemoteSourcesButton, lang.RemoteLibraryManage);
        RemoteSourcesIcon.Data = FluentIcons.Geometry(FluentIcons.Globe);

        RemoteRescanText.Text = lang.RemoteLibraryRescan;
        AutomationProperties.SetName(RemoteRescanButton, lang.RemoteLibraryRescan);
        ToolTipService.SetToolTip(RemoteRescanButton, lang.RemoteLibraryRescan);

        // ArrowRepeatAll, not a refresh glyph: the generated icon set has no
        // refresh path, and a FontIcon here would be a third glyph system on a row
        // that already draws two PathIcons.
        RemoteRescanIcon.Data = FluentIcons.Geometry(FluentIcons.ArrowRepeatAll);

        RemoteSourceFilterLabel.Text = $"{lang.RemoteLibraryFilterLabel}\uff1a";
        AutomationProperties.SetName(RemoteSourceFilterButton, lang.RemoteLibraryFilterLabel);
        ToolTipService.SetToolTip(RemoteSourceFilterButton, lang.RemoteLibraryFilterLabel);

        RemoteOfflineBar.Title = lang.RemoteLibraryOfflineTitle;
        RemoteOfflineBar.Message = lang.RemoteLibraryOfflineDetail;
        AutomationProperties.SetName(RemoteOfflineBar, lang.RemoteLibraryOfflineTitle);

        RemoteFilterText.Text = CurrentRemoteFilterLabel();

        ApplyRemoteBanner();
    }

    /// <summary>
    /// Shows or hides the two buttons for the section on screen.
    ///
    /// <para>Called from <see cref="ApplySectionHeader"/>, beside the other toolbar
    /// decisions, so "which section is up" is answered once. The buttons appear on
    /// the two libraries and nowhere else; they are not gated on having a source,
    /// because the button is how the first source gets added.</para>
    /// </summary>
    private void ApplyRemoteSourceChrome()
    {
        var show = IsLibraryWithSources;

        RemoteSourcesButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

        // Rescan is only meaningful once there is something to rescan; with no
        // source the cache has nothing to refresh and the button would appear to do
        // nothing.
        RemoteRescanButton.Visibility = show && HasAnyRemoteSource
            ? Visibility.Visible
            : Visibility.Collapsed;

        // The filter appears as soon as there is one source, not only when there are
        // two: "all sources" and "local files" are already a real choice once one
        // share exists - a person who wants the library they had before can say so -
        // and gating on "> 1" made that unreachable for the common single-share case.
        RemoteSourceFilterButton.Visibility = show && _remoteSources.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        // The cluster itself goes too when the section is not a library. It stands in
        // its own Auto column of the heading grid, and ColumnSpacing is applied
        // between columns whether or not there is anything in them - so leaving it
        // visible over Home, the queue and the playlists put an unexplained gap at
        // the end of the heading row. It stays up on BOTH libraries even with no
        // source, because the manage button is how the first one is added.
        RemoteSourceControls.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

        if (RemoteSourceFilterButton.Flyout is MenuFlyout menu)
            menu.Items.Clear();

        RemoteFilterText.Text = CurrentRemoteFilterLabel();

        // The banner is a statement about the section on screen, so it is refreshed
        // wherever the section's chrome is: one place decides "which section", and
        // everything that depends on it is written from here.
        ApplyRemoteBanner();
    }

    private string CurrentRemoteFilterLabel() => _remoteFilter.Mode switch
    {
        RemoteFilterMode.Local => AppContext.AppLang.RemoteLibraryLocalSources,
        RemoteFilterMode.Source => _remoteSources
            .FirstOrDefault(source => source.Id == _remoteFilter.SourceId)?.Name
            ?? AppContext.AppLang.RemoteLibraryAllSources,
        _ => AppContext.AppLang.RemoteLibraryAllSources,
    };

    /// <summary>
    /// Rebuilds the filter menu each time it opens.
    ///
    /// <para>On open rather than at construction: the vocabulary is the configured
    /// sources, which arrive after the page exists and change while it is up. Same
    /// rule the genre menu follows - a menu filled once would hold the list as it
    /// was on the first frame.</para>
    /// </summary>
    private void RemoteFilter_Opening(object? sender, object e)
    {
        if (sender is not MenuFlyout menu)
            return;

        var lang = AppContext.AppLang;

        menu.Items.Clear();

        menu.Items.Add(FilterItem(lang.RemoteLibraryAllSources, RemoteFilter.All));
        menu.Items.Add(FilterItem(lang.RemoteLibraryLocalSources, RemoteFilter.Local));

        if (_remoteSources.Count > 0)
            menu.Items.Add(new MenuFlyoutSeparator());

        foreach (var source in RemoteSourcesFor(SectionRemoteKinds))
            menu.Items.Add(FilterItem(source.Name, RemoteFilter.Only(source.Id)));
    }

    private RadioMenuFlyoutItem FilterItem(string text, RemoteFilter filter)
    {
        var item = new RadioMenuFlyoutItem
        {
            Text = text,
            GroupName = "RemoteSourceFilter",
            IsChecked = filter == _remoteFilter,
            Style = (Style)Resources["MpvCheckedMenuFlyoutItemStyle"],
        };

        item.Click += (_, _) => SelectRemoteFilter(filter);

        return item;
    }

    private void SelectRemoteFilter(RemoteFilter filter)
    {
        if (filter == _remoteFilter)
            return;

        _remoteFilter = filter;

        RemoteFilterText.Text = CurrentRemoteFilterLabel();

        ApplyRemoteBanner();
        ApplyLibraryFilter();
    }

    /// <summary>
    /// The offline banner: shown when a source that feeds the section on screen has
    /// answered "not available", because the cards still up are the previous scan
    /// and will not play.
    ///
    /// <para>Also carries the damaged-configuration message, which is the other
    /// state where the grid is not what it looks like.</para>
    /// </summary>
    private void ApplyRemoteBanner()
    {
        var lang = AppContext.AppLang;
        var kinds = SectionRemoteKinds;

        if (_remoteLoadProblem is not null && IsLibraryWithSources)
        {
            RemoteOfflineBar.Severity = InfoBarSeverity.Error;
            RemoteOfflineBar.Title = lang.RemoteLibrarySources;
            RemoteOfflineBar.Message = lang.RemoteLibraryDamaged;
            RemoteOfflineBar.IsOpen = true;

            return;
        }

        var offline = kinds != RemoteMediaKinds.None && _remoteCache.AnyOffline(kinds);

        if (!offline)
        {
            RemoteOfflineBar.IsOpen = false;

            return;
        }

        RemoteOfflineBar.Severity = InfoBarSeverity.Warning;
        RemoteOfflineBar.Title = lang.RemoteLibraryOfflineTitle;
        RemoteOfflineBar.Message = lang.RemoteLibraryOfflineDetail;
        RemoteOfflineBar.IsOpen = true;
    }

    /// <summary>The heading row's 网络来源 button: opens the manager.</summary>
    private async void RemoteSources_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await ManageRemoteSourcesAsync();
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "network sources dialog failed");
        }
    }

    /// <summary>The heading row's 重新扫描 button.</summary>
    private void RemoteRescan_Click(object sender, RoutedEventArgs e) =>
        RescanRemoteSources();

    private void RescanRemoteSources()
    {
        if (_tornDown)
            return;

        // A rescan answers about the CONFIGURED roots, so every source goes back to its
        // root. Keeping a trail into a collection below it would leave the next "up"
        // press pointing at a level the rescan just stopped showing. A media-server source
        // goes back to its library views for the same reason.
        foreach (var source in _remoteSources)
        {
            if (source.IsWebDav)
                ResetWebDavBrowse(source.Id);
            else if (source.IsJellyfin)
                ResetJellyfinBrowse(source.Id);
            else if (source.IsEmby)
                ResetEmbyBrowse(source.Id);
            else if (source.IsPlex)
                ResetPlexBrowse(source.Id);
        }

        _ = RefreshRemoteLibraryAsync(_libraryGeneration);
    }

    /// <summary>
    /// Opens the manager and, when it was accepted with a change, saves the whole
    /// batch, then rescans.
    ///
    /// <para><b>Save before rescan, always.</b> The scan reads the filter and the
    /// cache, so a scan started before the save would answer about the previous
    /// list. And the rescan is skipped on a failed save, because the file on disk
    /// is then still the old one - scanning would show the old sources under a
    /// dialog that just said the new ones were refused.</para>
    /// </summary>
    private async Task ManageRemoteSourcesAsync()
    {
        if (_tornDown || XamlRoot is null || (_librarySection is not (LibrarySectionMusic or LibrarySectionVideos)))
            return;

        var dialog = new RemoteSourcesDialog(_remoteSources, RemoteStateOf, HasCredentialFor)
        {
            XamlRoot = XamlRoot,
        };

        var outcome = await dialog.ShowAsync();

        if (_tornDown || outcome != ContentDialogResult.Primary || dialog.Result is not { } sources)
            return;

        if (!dialog.HasChanges)
        {
            // Nothing edited: still rescan, because "open the manager and press Save"
            // is a reasonable way to ask for a fresh scan.
            RescanRemoteSources();

            return;
        }

        try
        {
            await RemoteSourceStore.SaveAsync(sources);

            _remoteLoadProblem = null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _logger.Warn(ex, "saving network sources failed");

            ShowPlaybackInfoBar(
                InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryApplyFailed,
                string.Empty);

            return;
        }

        // Credentials AFTER the file, deliberately: a save that failed has already
        // returned, so this code cannot leave a stored password for a source the file
        // never accepted.
        var stored = ApplyCredentialChanges(dialog);

        // The editor's answer is the new truth; the scan then fills the cache for
        // whichever records are in it.
        _remoteSources = sources;

        SyncRemoteSources(sources);

        // And the playback that was authorized by the OLD answer stops here. What the
        // predicate on the relay does is refuse the credential; this closes the socket,
        // so an edit does not leave a listening port behind until it goes idle. It runs
        // after the credentials were written because that is what the check reads: a
        // re-sign-in that replaced the token ends the grant for exactly the same reason a
        // removal does.
        RetireEmbyRelayIfAuthorityGone();
        RetirePlexRelayIfAuthorityGone();

        ApplyRemoteSourceChrome();
        ApplyRemoteBanner();
        ApplyLibraryFilter();

        // An Emby credential store that refused is the one outcome this dialog must not report
        // as success: the sources were saved, so the banner explains the HALF that failed rather
        // than claiming the whole save did. Reported before the rescan because a rescan of a
        // source whose sign-in was just dropped answers "sign in again" and would bury the
        // reason under it. WebDAV and Jellyfin refusals stay in the log, as they always were.
        if (!stored)
        {
            ShowPlaybackInfoBar(
                InfoBarSeverity.Warning,
                AppContext.AppLang.RemoteLibraryCredentialStoreFailed,
                string.Empty);
        }

        RescanRemoteSources();
    }

    /// <summary>True when one source has a stored WebDAV credential, for the editor.</summary>
    private static bool HasCredentialFor(Guid id)
    {
        try
        {
            return WebDavCredentials.Exists(id);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Writes the dialog's credential decisions and drops the ones whose sources are
    /// gone.
    ///
    /// <para><b>Why a removal is deleted and not merely forgotten.</b> A credential is
    /// keyed by the source id. Removing the source leaves nothing that would ever read
    /// that entry again - so it would sit in the user's credential store for ever,
    /// named after an id they cannot look up. Deleting it is what makes "removing a
    /// source removes its saved password" true, and it is also what keeps the next
    /// source with a recycled-looking id (which cannot happen, but the invariant is
    /// worth stating) from inheriting an account.</para>
    ///
    /// <para><b>Every protocol's secret goes with its source.</b> A source that stops
    /// being WebDAV keeps no WebDAV password, one that stops being Jellyfin keeps no
    /// session, and one that is removed keeps neither - even if the dialog only edited the
    /// other protocol's field, because the id is the same id.</para>
    ///
    /// <para><b>An Emby credential store that refuses does not fail the save, but it is no longer
    /// silent.</b> The source list is already written, and turning a locked credential store
    /// into "your sources were not saved" would be false. What it must not be either is
    /// invisible: an Emby record that says it is signed in while its token was never stored
    /// answers the next playback with "sign in again" and gives a person no way to tell that
    /// from an expired session. So an Emby write failure is reported once, by the caller, as a
    /// warning. WebDAV and Jellyfin are unchanged: a refused write is logged and nothing more,
    /// because their sign-in paths already answer a missing credential.</para>
    /// </summary>
    /// <returns>true when every Emby credential decision reached the store.</returns>
    private bool ApplyCredentialChanges(RemoteSourcesDialog dialog)
    {
        var stored = true;

        foreach (var id in dialog.RemovedIds)
        {
            TryWriteCredential(id, null);
            TryWriteJellyfinSession(id, null);
            stored &= TryWriteEmbySession(id, null);
            stored &= TryWritePlexToken(id, null);
        }

        foreach (var (id, credential) in dialog.CredentialChanges)
        {
            // A source that is being removed was already handled above.
            if (dialog.RemovedIds.Contains(id))
                continue;

            var source = dialog.Result?.FirstOrDefault(candidate => candidate.Id == id);

            if (source is null)
                continue;

            // A record that is no longer WebDAV keeps no WebDAV secret.
            TryWriteCredential(id, source.IsWebDav ? credential : null);
        }

        foreach (var (id, session) in dialog.JellyfinSessionChanges)
        {
            if (dialog.RemovedIds.Contains(id))
                continue;

            var source = dialog.Result?.FirstOrDefault(candidate => candidate.Id == id);

            if (source is null)
                continue;

            // A record that is no longer Jellyfin keeps no session, for the same reason.
            TryWriteJellyfinSession(id, source.IsJellyfin ? session : null);
        }

        foreach (var (id, session) in dialog.EmbySessionChanges)
        {
            if (dialog.RemovedIds.Contains(id))
                continue;

            var source = dialog.Result?.FirstOrDefault(candidate => candidate.Id == id);

            if (source is null)
                continue;

            stored &= TryWriteEmbySession(id, source.IsEmby ? session : null);
        }

        foreach (var (id, session) in dialog.PlexTokenChanges)
        {
            if (dialog.RemovedIds.Contains(id))
                continue;

            var source = dialog.Result?.FirstOrDefault(candidate => candidate.Id == id);

            if (source is null)
                continue;

            // A record that is no longer Plex keeps no Plex token, for the same reason the two
            // above keep no session: a secret kept for a protocol the source no longer uses is a
            // secret nothing will ever read or delete.
            stored &= TryWritePlexToken(id, source.IsPlex ? session : null);
        }

        return stored;
    }

    /// <summary>One WebDAV password, written or deleted. A refusal is logged, not reported.</summary>
    private void TryWriteCredential(Guid id, WebDavCredential? credential)
    {
        try
        {
            WebDavCredentials.Write(
                id,
                credential is { IsUsable: true } usable
                    ? new WebDavCredentials.Credential(usable.User, usable.Password)
                    : null);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException)
        {
            _logger.Warn(ex, "saving a WebDAV credential failed");
        }
    }

    /// <summary>
    /// One Jellyfin session, written or deleted. A null deletes, which is what makes
    /// "sign out", "remove this source" and "this source stopped being Jellyfin" one call.
    /// A refusal is logged, not reported.
    /// </summary>
    private void TryWriteJellyfinSession(Guid id, JellyfinCredential? session)
    {
        try
        {
            JellyfinCredentials.Write(
                id,
                session is { IsUsable: true } usable
                    ? new JellyfinCredentials.Session(usable.User, usable.Token, usable.Authority)
                    : null);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException)
        {
            _logger.Warn(ex, "saving a Jellyfin session failed");
        }
    }

    /// <summary>
    /// One Emby session, written or deleted. A null deletes, which is what makes "sign out",
    /// "remove this source" and "this source stopped being Emby" one call.
    ///
    /// <para><b>Five fields, and the account ids are two of them.</b> The token alone would not
    /// say whose libraries to ask for, and the server identity is what
    /// <see cref="EmbyCredential.AppliesTo"/> compares - so a stored session without them could
    /// only ever be an anonymous one.</para>
    ///
    /// <para>False when the store refused, which is what the caller turns into the warning.</para>
    /// </summary>
    private bool TryWriteEmbySession(Guid id, EmbyCredential? session)
    {
        try
        {
            EmbyCredentials.Write(
                id,
                session is { IsUsable: true } usable
                    ? new EmbyCredentials.Session(
                        usable.User, usable.UserId, usable.Token, usable.ServerId, usable.ServerPath)
                    : null);

            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException)
        {
            _logger.Warn(ex, "saving an Emby session failed");

            return false;
        }
    }

    /// <summary>
    /// One Plex token configuration, written or deleted. A null deletes, which is what makes
    /// "clear this token", "remove this source" and "this source stopped being Plex" one call.
    ///
    /// <para><b>Four fields, and the server identity is two of them.</b> The token alone would say
    /// nothing about where it applies, and a Plex token is bound to a deployment rather than to an
    /// address - so a stored token without the identity string and the server's own id could only
    /// ever be offered to whatever the record happens to name next.</para>
    ///
    /// <para>False when the store refused, which is what the caller turns into the warning.</para>
    /// </summary>
    private bool TryWritePlexToken(Guid id, PlexCredential? session)
    {
        try
        {
            PlexCredentials.Write(
                id,
                session is { IsUsable: true } usable
                    ? new PlexCredentials.Session(
                        usable.Token, usable.ServerPath, usable.MachineIdentifier, usable.Revision)
                    : null);

            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException)
        {
            _logger.Warn(ex, "saving a Plex token failed");

            return false;
        }
    }
}
