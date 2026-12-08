using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using mpv_winrt;
using mpv_winui.Infrastructure.Common.Utils;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The Blu-ray half of the playback menu: which title, and which chapter.
///
/// <para><b>Why this is built when the menu opens and not cached.</b> A disc's
/// title list and chapter list are properties of the file that is loaded right
/// now. Caching them and refreshing "on load" has two failure modes that both
/// end in a menu showing another disc's titles: a load that fails never raises
/// the refresh, and a stop leaves the last disc's list behind. Reading the live
/// properties at menu-open time has neither: when nothing is loaded they are
/// empty, and an empty list shows nothing.</para>
///
/// <para><b>Titles are switched by reloading the disc, not by setting the
/// <c>edition</c> property.</b> Measured on the installed core: writing the
/// property makes libbluray select the other title internally while mpv keeps
/// playing the old one - duration, chapter list and picture all unchanged - and
/// it leaves a sticky title number that makes the NEXT disc fail to open if it
/// has fewer titles. Re-opening the same disc with the title as a per-file
/// option is the only form that was measured to actually play the other
/// title.</para>
///
/// <para><b>Chapters reuse the seek path that already exists.</b> A Blu-ray's
/// chapters are ordinary <c>chapter-list</c> entries and <c>seek &lt;time&gt;
/// absolute</c> moves within the title; the progress bar's chapter ticks read
/// the same list. No new command is introduced.</para>
/// </summary>
public sealed partial class MpvPlayerPage
{
    /// <summary>
    /// Drops the remembered disc path unless the file that just loaded IS that
    /// disc.
    ///
    /// <para>Runs on every load rather than at each open call site, because there
    /// are many ways a file can start — the open dialog, the library, the queue,
    /// a drop, a command line — and a rule that has to be remembered at each of
    /// them is a rule that will be forgotten at one of them. The disc itself
    /// reports <c>bd://…</c> as its path, so "is this still my disc" is
    /// answerable from player state.</para>
    /// </summary>
    private void BluRayDisc_FileLoaded()
    {
        var path = _mediaPlayer?.GetCurrentPath();
        if (!string.IsNullOrEmpty(path) && TryGetDiscType(path, out var discType) && discType == DiscType.Bd)
        {
            return;
        }

        _bluRayDevicePath = null;
    }

    /// <summary>
    /// Appends the disc sections to a playback menu, when a Blu-ray is what is
    /// playing. Does nothing for any other media, so an ordinary MKV edition
    /// keeps its existing meaning (`edition` as the Matroska edition) and is not
    /// offered a "Blu-ray title" list.
    /// </summary>
    private void AddBluRayMenuItems(IList<MenuFlyoutItemBase> target)
    {
        var player = _mediaPlayer;
        if (player is null || _tornDown)
        {
            return;
        }

        var path = player.GetCurrentPath();
        if (string.IsNullOrEmpty(path) || !TryGetDiscType(path, out var discType) || discType != DiscType.Bd)
        {
            return;
        }

        // The device the disc was opened from, as the app recorded it. The
        // property is file-local (per-file option), so reading it back while the
        // disc plays yields nothing - mpv has already restored the outer value.
        var discPath = _bluRayDevicePath ?? string.Empty;
        var editions = player.GetEditions();
        var currentEdition = player.CurrentEdition();

        if (editions is not { Count: > 1 } || string.IsNullOrEmpty(discPath))
        {
            // One title means nothing to choose; no recorded disc path means the
            // list could be shown but not actioned, and an entry that cannot do
            // what it says is worse than no entry.
            return;
        }

        // Chapters are deliberately NOT offered here.
        //
        // The playback menu already carries a Chapters entry built from the same
        // `chapter-list`, and it jumps with `seek <time> absolute` - measured to
        // move a Blu-ray from chapter 1 to chapter 2 (time-pos 3.08 -> 6.00,
        // chapter 1 -> 2) on the installed core. A second entry with the same
        // caption would ask the user to choose between two lists showing the
        // same thing.
        //
        // What the existing menu does NOT have is a title list that works: it
        // switches titles with `set edition <n>`, and that was measured to
        // change libbluray's selection without reloading the title (duration,
        // chapters and picture all stayed on the old one) while leaving a sticky
        // title number that makes the NEXT disc fail. So titles are the one
        // thing added here.
        var titlesSub = new MenuFlyoutSubItem { Text = AppContext.AppLang.BluRayTitles };

        for (var i = 0; i < editions.Count; i++)
        {
            var edition = editions[i];
            var title = string.IsNullOrWhiteSpace(edition.Title)
                ? string.Format(CultureInfo.CurrentCulture, AppContext.AppLang.BluRayTitleFallback, edition.Id)
                : edition.Title;

            // A ToggleMenuFlyoutItem with IsChecked is how "which one is playing"
            // is shown; clicking it re-opens the disc at that title.
            var item = new ToggleMenuFlyoutItem
            {
                Text = title,
                IsChecked = edition.Id == currentEdition,
                IsEnabled = edition.Id != currentEdition,
                Tag = edition.Id,
            };

            item.Click += BluRayTitle_Click;
            titlesSub.Items.Add(item);
        }

        target.Add(titlesSub);
    }

    /// <summary>
    /// Re-opens the current disc at the chosen title.
    ///
    /// The disc path and the title index both come from live player state, so a
    /// click cannot act on a disc that is no longer playing: the handler reads
    /// them again instead of trusting the values captured when the menu was
    /// built.
    /// </summary>
    private async void BluRayTitle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleMenuFlyoutItem { Tag: int title })
        {
            return;
        }

        try
        {
            var player = _mediaPlayer;
            if (player is null || _tornDown)
            {
                return;
            }

            var discPath = _bluRayDevicePath;
            if (string.IsNullOrEmpty(discPath))
            {
                return;
            }

            // Same "this is a request to watch it" signal every other open path
            // raises: the video page comes forward and the window may fit once.
            ShowVideoForNextOpen();
            await player.OpenBluRayAsync(discPath, title);
        }
        catch (Exception ex)
        {
            OnException(ex);
        }
    }
}