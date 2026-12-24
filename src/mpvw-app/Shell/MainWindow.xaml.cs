using mpv_winui.Infrastructure.Common.Media;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Windows.AppLifecycle;
using mpv_winui.Platform.Activation;
using mpv_winui.Platform.AppModel;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Lexicon.Language;
using mpv_winui.Domains.MediaInfo;
using mpv_winui.Domains.Menu.MenuEditor;
using mpv_winui.Domains.Menu.Scene;
using mpv_winui.Domains.MpvConf;
using mpv_winui.Domains.Playback;
using mpv_winui.Domains.Settings;
using mpv_winui.Domains.SettingsModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;

namespace mpv_winui
{
    public sealed partial class MainWindow : BaseWindow
    {
        private readonly WindowsManager _windowsManager;

        public MainWindow()
        {
            InitializeComponent();

            SetupStyle();

            _windowsManager = new WindowsManager();

            // The bar lives in the shell now, so MpvPlayerPage can no longer
            // wire these two in its own XAML. Forwarding through the frame
            // keeps one owner per request, and it is the same path the PiP
            // window takes because it raises the same events on its own bar.
            // The bar can hide itself (overlay idle timer) or reveal itself on
            // pointer activity. When it does, the ROW it sits in has to follow,
            // or the window keeps a 96 DIP strip of bar colour under a picture
            // that has already stopped showing controls - reported as "after the
            // status bar disappears, a solid colour strip is left behind".
            //
            // **Only in the windowed shape.** In full window the bar is moved to row 1
            // (see ChangeFullWindow) and this row is already 0; resizing it here would
            // resize a row the bar is not in and leave the bar with a zero-height cell.
            // Measured: with this handler adjusting the row in full window, the entire
            // control bar left the accessible tree (53 elements / 52 ids -> 15 / 15) and
            // could not be brought back by a click, because the row it had moved to was
            // collapsed by a handler that thought it was still in row 2.
            ShellPlayerBar.OnPanelVisibleChanged += hide =>
            {
                if (_fullWindow)
                {
                    return;
                }

                // The event argument is hide: true while the overlay retracts,
                // false when it is shown or repaired. Grow the row back on
                // false; the old polarity collapsed the whole bar row right
                // after leaving fullscreen.
                ShellBarRow.Height = hide ? new GridLength(0) : MpvShellBarRowLength;
            };

            ShellPlayerBar.OnFullScreenRequest += () =>
                (ShellFrame?.Content as MpvPlayerPage)?.HandleFullScreenRequest() ?? false;
            ShellPlayerBar.OnFullWindowRequest += () =>
                (ShellFrame?.Content as MpvPlayerPage)?.HandleFullWindowRequest() ?? false;

            // The status bar peek asks to go back to the picture. The destination is the
            // shell question, so the bar does not decide it.
            ShellPlayerBar.PlayingPeekRequested += () =>
            {
                if (ShellFrame?.Content is MpvPlayerPage playing)
                {
                    playing.ShowPlayingFromShell();

                    UpdateShellBackButton();

                    UpdateNowPlayingPeek();
                }
            };

            // The client area is the whole window, so the row we draw IS the title row.
            ExtendsContentIntoTitleBar = true;

            // **The drag region is set by hand.** The TitleBar control used to do this
            // (AutoRefreshDragRegions, computed as "the bar minus its interactive
            // children"); without the control there is nothing to compute it, and a
            // client-area window with no drag rectangles cannot be moved by its top edge
            // at all - the defect that started this whole line of change.
            //
            // Called on every resize because a drag rectangle is in physical pixels: the
            // window's width changes, the buttons' own strip does not, and a stale
            // rectangle would either stop short of the right edge or reach into the
            // caption buttons.
            AppWindow.Changed += (_, args) =>
            {
                if (args.DidSizeChange || args.DidPositionChange)
                {
                    ApplyTitleBarDragRegion();
                }
            };

            ApplyTitleBarDragRegion();

            ShellTitleText.Text = PackageHelper.AppName;

            AppWindow.Title = PackageHelper.AppName;
            AppWindow.SetIcon("App.ico");
            var customTitle = AppContext.AppSetting.WindowTitle;
            if (!string.IsNullOrWhiteSpace(customTitle))
            {
                ShellTitleText.Text = customTitle;
                AppWindow.Title = customTitle;
            }

            SetupWindowSize();

            BuildShellNavigation();

            // The tab strip mirrors the player page's playlist, and that
            // playlist only exists once the page has been navigated to.
            ShellFrame.Navigated += ShellFrame_Navigated;
            AppContext.LanguageChanged += MainWindow_LanguageChanged;

            Closed += Window_Closed;
            AppContext.SettingChanged += MainWindow_SettingChanged;

            // Once, for the first frame. SetupStyle (line 34) applies the
            // backdrop, but nothing asks which of the two surface sets to show
            // until a theme or backdrop CHANGE arrives - so the window used to
            // start on whatever the markup had visible, which is the solid set.
            // That is why the main window showed no Mica on launch while the
            // settings window did: the backdrop was there the whole time, under
            // an opaque fill.
            ApplyShellBackdropVeil();

            // Under the Auto setting RequestedTheme is Default, and the element resolves
            // it against the system preference a frame or two later. Everything below
            // that asks the theme a question has to be asked again when that answer
            // arrives, or the window keeps the framework's default surface set for the
            // rest of its life: measured, a pane painting (240,243,249) while the content
            // beside it was (45,46,44), and a collapsing pane that cross-faded light to
            // dark mid-slide. Subscribed here rather than in SetupStyle because it is the
            // shell's surfaces that have to be repainted, not the window manager's.
            if (Content is FrameworkElement themeRoot)
            {
                themeRoot.ActualThemeChanged += (_, _) =>
                {
                    ApplyShellBackdropVeil();
                    ApplyShellThemeSurfaces();
                };
            }
        }

        // ------------------------------------------------------- shell chrome

        /// <summary>
        /// How much of the title bar the fixed chrome owns: the back button and
        /// the app icon cluster, plus room for the system caption buttons. Used
        /// only to bound the title's width, so it errs wide.
        /// </summary>
        private const double TitleChromeReserve = 200;

        /// <summary>
        /// The two chrome row heights, read from the resources the markup uses.
        /// Read rather than repeated: a literal here would stop matching the
        /// moment the title row or the bar is retuned, and the failure mode is
        /// the window changing height when full window is left.
        ///
        /// GridLength, because that is what RowDefinition.Height takes. The
        /// x:Double versions stay for the title row's two keys, which size
        /// themselves rather than a row.
        /// </summary>
        private static GridLength MpvShellTitleRowLength =>
            (GridLength)Application.Current.Resources["MpvShellTitleRowLength"];

        private static GridLength MpvShellBarRowLength =>
            (GridLength)Application.Current.Resources["MpvShellBarRowLength"];

        /// <summary>One entry in the navigation pane's library list.</summary>
        private readonly record struct ShellSection(string Key, string Glyph, Func<AppLang, string> Title);

        /// <summary>
        /// The library sections, in the official Media Player's own order:
        /// Home, the two libraries, the play queue, then Playlists.
        ///
        /// Every glyph was rendered from Segoe Fluent Icons and compared
        /// against the same item in the official player's navigation pane
        /// before it was written down - E80F house, E8D6 double note, E8B2
        /// film frame, EA37 list (queue), E93C record sleeve. That comparison
        /// is the point: a wrong codepoint renders as a blank box, and nothing
        /// in this project's checks would catch it.
        ///
        /// The play queue is the one deliberate mismatch. The official player
        /// draws it as a play triangle beside three lines, at codepoint E93F,
        /// but that glyph is one of the few the player ships in its own
        /// MediaPlayerIcons font on top of the system font: Segoe Fluent Icons
        /// leaves E93F blank, so a nav built from the system font has to use
        /// the nearest glyph it actually has. EA37 (List) is that glyph - the
        /// render comparison is in this round's delivery notes.
        /// </summary>
        private static readonly ShellSection[] ShellSections =
        [
            new("home", "\uE80F", static l => l.ShellNavHome),
            new("music", "\uE8D6", static l => l.ShellNavMusic),
            new("videos", "\uE8B2", static l => l.ShellNavVideos),
            new("queue", "\uEA37", static l => l.ShellNavQueue),

            // The playlists section, which is NOT the thing removed here before.
            // What was deleted was a view of mpv's own playlist - the same rows
            // the queue section and the side panel already show, a third view of
            // one collection with nothing of its own. That judgement still holds
            // and that section is still gone.
            //
            // This one is the user's named lists: one .m3u per list, written by
            // the app, holding whatever they put in them. Different content, its
            // own storage, and the only place a list the user made can be seen.
            new("playlists", "\uE8FD", static l => l.ShellNavPlaylists),
        ];

        /// <summary>
        /// Built per call rather than cached in a static field: WinUI
        /// FontFamily is thread affine, and a static initialiser can be reached
        /// from a background thread (the same trap SettingsPage documents).
        /// </summary>
        private static FontFamily CreateShellIconFont() => new("Segoe Fluent Icons");

        private MpvPlayerPage? ActivePlayer => ShellFrame?.Content as MpvPlayerPage;

        /// <summary>
        /// The selected section is re-applied by key, so a language change can
        /// rebuild the labels without losing the user's place.
        /// </summary>
        private void BuildShellNavigation()
        {
            var lang = AppContext.AppLang;
            var previousKey = (ShellNav.SelectedItem as NavigationViewItem)?.Tag as string;
            previousKey ??= _lastNavKey;

            var preferences = HomeNavigationPreferences
                .Read(AppContext.AppSetting.HomeNavigationPreferences)
                .Normalize();
            var byKey = new Dictionary<string, ShellSection>(StringComparer.Ordinal);
            foreach (var section in ShellSections)
            {
                byKey[section.Key] = section;
            }

            var visible = new List<ShellSection>();
            foreach (var preference in preferences.NavigationItems)
            {
                if (!preference.Visible
                    || !byKey.TryGetValue(preference.Id, out var section)
                    || visible.Contains(section))
                {
                    continue;
                }

                visible.Add(section);
            }

            // Home is already forced visible by the normalized model. This is the
            // last defence against a hand-edited file emptying the sidebar.
            if (!visible.Any(section => string.Equals(section.Key, "home", StringComparison.Ordinal)))
            {
                visible.Insert(0, byKey["home"]);
            }

            if (string.IsNullOrEmpty(previousKey)
                || !visible.Any(section => string.Equals(section.Key, previousKey, StringComparison.Ordinal)))
            {
                previousKey = "home";
            }
            _lastNavKey = previousKey;

            var browseKeys = new HashSet<string>(new[] { "home", "music", "videos" }, StringComparer.Ordinal);
            var playKeys = new HashSet<string>(new[] { "queue", "playlists" }, StringComparer.Ordinal);
            var lastBrowse = -1;
            var firstPlay = -1;
            for (var index = 0; index < visible.Count; index++)
            {
                if (browseKeys.Contains(visible[index].Key))
                {
                    lastBrowse = index;
                }
                if (firstPlay < 0 && playKeys.Contains(visible[index].Key))
                {
                    firstPlay = index;
                }
            }
            var separatorIndex = lastBrowse >= 0 && firstPlay > lastBrowse ? firstPlay : -1;

            ShellNav.MenuItems.Clear();
            NavigationViewItem? restore = null;

            for (var index = 0; index < visible.Count; index++)
            {
                if (index == separatorIndex)
                {
                    ShellNav.MenuItems.Add(new NavigationViewItemSeparator());
                }

                var section = visible[index];
                var item = new NavigationViewItem
                {
                    Content = section.Title(lang),
                    Tag = section.Key,
                    Icon = new FontIcon
                    {
                        Glyph = section.Glyph,
                        FontFamily = CreateShellIconFont(),
                    },
                };

                // The only stable handle a test can reach this item by: the
                // caption is localized, so matching on it works in exactly one
                // language. Attached property, not a member of the control;
                // not rendered, and the accessible name stays the caption.
                AutomationProperties.SetAutomationId(item, "ShellNav_" + section.Key);

                if (string.Equals(section.Key, previousKey, StringComparison.Ordinal))
                {
                    restore = item;
                }

                ShellNav.MenuItems.Add(item);
            }
            ShellSettingsText.Text = lang.SettingsTitle;
            // The button draws an icon + this label, so XAML has no text to
            // derive an accessible name from; set it from the same string.
            AutomationProperties.SetName(ShellSettingsButton, lang.SettingsTitle);

            // The pane's search and the title bar's open button. The icon is set
            // here rather than bound in markup because a PathIcon takes a
            // Geometry, not the path string the icon table holds, and this file
            // already gathers the shell's static text in one place.
            //
            // The box sits in the NavigationView's own AutoSuggestBox slot, and
            // the framework draws the rail's search button out of the same slot
            // - so this one string labels both shapes.
            ShellLibrarySearch.PlaceholderText = lang.ShellSearchPlaceholder;
            AutomationProperties.SetName(ShellLibrarySearch, lang.ShellSearchPlaceholder);

            ApplySearchFieldSurface();
            ShellOpenFileText.Text = lang.LibraryOpenFile;
            // A DropDownButton whose Content is an icon + label: no text for
            // WinUI to derive a name from, so it is set from the same string.
            AutomationProperties.SetName(ShellOpenFileButton, lang.LibraryOpenFile);

            // The title row's hamburger is a bare glyph, so it has neither a
            // name nor a tooltip unless one is set. Its word depends on the
            // pane state, which UpdateShellPaneChrome owns; that method calls
            // this one at startup and on every language change, and calls
            // ApplyPaneToggleText for the state half.
            HookPaneLayout();

            ApplyPaneToggleText();

            BuildShellOpenMenu();
            ShellOpenFileIcon.Data = FluentIcons.Geometry(FluentIcons.Folder);

            ShellNav.SelectedItem = restore
                ?? (ShellNav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault());

            // The pane's chrome follows its state, and this is the one place
            // that runs both at startup and on every language change.
            UpdateShellPaneChrome();
        }

        /// <summary>
        /// True once the pane element's LayoutUpdated has been hooked.
        /// </summary>
        private bool _paneLayoutHooked;

        /// <summary>
        /// Keeps the shell's own pane overlays in step with the framework's animation.
        ///
        /// <para><b>Why a layout hook rather than more events.</b> PaneOpening/Closing/Opened/
        /// Closed fire at the START and END of the NavigationView's animation, and the two
        /// ends are all a step function can represent. The overlays are separate elements -
        /// the surface behind the title row, the seam on the pane's edge, the patch over its
        /// corner - so following the pane means being told about every frame. PaneRoot's
        /// LayoutUpdated is that notification, and it fires exactly while the clip is
        /// changing.</para>
        ///
        /// <para>Hooked lazily because the template has not produced PaneRoot when the
        /// constructor runs, and unhooked never: the element lives as long as the window.</para>
        /// </summary>
        /// <summary>The pane's width as the overlays are drawing it, including mid-transition.</summary>
        private double _paneWidth;

        /// <summary>
        /// True when the pane was opened by the user pressing one of the shell's two hamburger
        /// buttons, rather than by the window growing past a display-mode threshold.
        ///
        /// <para>This is what decides whether the pane is dressed as a FLY-OUT or as a native
        /// column, and it is deliberately about the trigger rather than about the width. The
        /// report is explicit about the distinction: "clicking the hamburger to expand should
        /// give the fly-out look; collapsing by dragging the window stays native". A width-based
        /// rule cannot express that, because the same 900 DIP window can reach its open rail
        /// either way.</para>
        /// </summary>
        private bool _paneOpenedByToggle;

        /// <summary>
        /// Whether the pane should be dressed as a fly-out: rounded, and outlined.
        ///
        /// <para>The flag records a hamburger click, but it only means anything in Minimal. That
        /// is the one display mode where the framework hands the pane to a popup and stops
        /// reporting it through IsPaneOpen, so it is the only one where the flag has to stand in
        /// for the property.</para>
        ///
        /// <para>In Compact and Expanded the framework keeps IsPaneOpen accurate and the pane
        /// collapses to the rail rather than to nothing, so a stale flag there does real damage:
        /// it makes the rail report the open width, which is why MeasurePaneWidth was handing back
        /// 320 for a 48 DIP strip after a Compact close. Gating on the mode keeps the flag to the
        /// single job it was added for.</para>
        /// </summary>
        private bool FloatingByToggle =>
            _paneOpenedByToggle
            && ShellNav.DisplayMode == NavigationViewDisplayMode.Minimal;

        /// <summary>
        /// Whether the open pane is an overlay standing ON TOP of the page, rather than a
        /// column sharing the layout with it.
        ///
        /// <para>Expanded is the only mode that gives the pane a column of its own. Compact
        /// and Minimal both open it over the content, and both need an opaque fill for the
        /// same reason: a translucent fill has only the page behind it, so the page shows
        /// through and the cards stay legible inside the pane. Reported from an 806 DIP
        /// window, where the shell is Compact - the fill condition asked
        /// <see cref="FloatingByToggle"/>, which also demands Minimal, so it declined and
        /// the veil was drawn over the library cards.</para>
        ///
        /// <para>Deliberately NOT <see cref="FloatingByToggle"/> itself: that one guards the
        /// geometry, where the flag has to stay limited to Minimal because Compact keeps
        /// IsPaneOpen accurate and a stale flag there makes the rail report the open
        /// width. This asks only about the fill.</para>
        /// </summary>
        private bool PaneIsOverlay =>
            ShellNav.IsPaneOpen && ShellNav.DisplayMode != NavigationViewDisplayMode.Expanded;

        /// <summary>
        /// Where the pane is standing when no transition is running - the value a new
        /// transition starts from.
        ///
        /// <para>Separate from _paneWidth on purpose. _paneWidth is republished every frame by
        /// SyncPaneOverlays from MeasurePaneWidth(), and that function answers with the
        /// DESTINATION the instant a transition begins: the framework has already decided the
        /// new width when PaneOpening and PaneClosing fire. Reading _paneWidth at that moment
        /// therefore returned the value the animation was heading for, so collapsing started
        /// from 48 and ran 48 -> 48 - one frame, no motion - while expanding escaped it because
        /// the field still held the old value.</para>
        ///
        /// <para>That asymmetry is exactly what was reported: "the expanding animation is
        /// consistent now, but collapsing has the bar lagging badly again".</para>
        /// </summary>
        private double _paneSettledWidth;

        /// <summary>
        /// The pane's own transition durations, and neither is an estimate.
        ///
        /// <para>They are the KeyTimes on the storyboards that animate the SplitView's pane,
        /// and the template does NOT run both directions at one duration. Opening, in
        /// Compact, the ClosedCompactLeft to OpenCompactOverlayLeft transition animates
        /// PaneClipRectangleTransform.TranslateX over 0:0:0.35 (generic.xaml:35174-35176),
        /// and the full-overlay pair Closed to OpenOverlayLeft uses the same 0.35 on
        /// PaneTransform.TranslateX (generic.xaml:35107-35110).</para>
        ///
        /// <para>Closing is three times faster: OpenCompactOverlayLeft to ClosedCompactLeft
        /// animates the same transform back over 0:0:0.12 (generic.xaml:35296-35298), and
        /// OpenOverlayLeft to Closed likewise uses 0.12 (generic.xaml:35233-35237).</para>
        ///
        /// <para>One duration for both directions is what produced the reported collapse
        /// desync: the framework closed in 120ms while the overlays were still running their
        /// 350ms curve, so the pane's body vanished and the strip in the title row kept full
        /// width for another 230ms. Measured from a 30fps capture of HEAD 20c02e5, at the
        /// click: body edge 207px, title-row edge still 321px - 114px apart - and the two only
        /// converged at frame 57, i.e. 250ms after the click.</para>
        ///
        /// <para>Both directions use the same KeySpline="0.1,0.9 0.2,1.0", so only the
        /// duration is direction-dependent and the easing needs no second implementation.
        /// </para>
        /// </summary>
        private const double PaneOpenAnimationMs = 350;

        /// <summary>
        /// The collapse duration; see <see cref="PaneOpenAnimationMs"/> for why it differs.
        /// </summary>
        private const double PaneCloseAnimationMs = 120;

        private Microsoft.UI.Dispatching.DispatcherQueueTimer? _paneTimer;
        private readonly System.Diagnostics.Stopwatch _paneStopwatch = new();
        private double _paneAnimationFrom;
        private double _paneAnimationTarget;
        private double _paneAnimationMs = PaneOpenAnimationMs;

        // True while the template's animated transform can be read, i.e. while the
        // overlays are driven by the framework's own value rather than by the curve.
        private bool _paneAnimationReadable;

        // Last frame's reading of the animated width; NaN until a transition paints its
        // first frame. Used to interpolate back to the frame being painted.
        private double _panePreviousRead = double.NaN;
        private bool _paneAnimating;

        private void HookPaneLayout()
        {
            if (_paneLayoutHooked)
            {
                return;
            }

            if (FindByName(ShellNav, "PaneContentGrid") is not FrameworkElement pane)
            {
                return;
            }

            _paneLayoutHooked = true;

            // The pane's fill, on the SplitView that actually hosts it.
            //
            // NavigationView has no PaneBackground property of its own; its template builds
            // the pane from a SplitView and binds that SplitView's PaneBackground to
            // NavigationViewDefaultPaneBackground, which resolves to
            // AcrylicInAppFillColorDefaultBrush - a translucent tint. Overriding the resource
            // key did nothing, and measured, the pane stayed #F8F9FC while the brush said
            // #F0F3F9. Setting the property on the hosting element is what the earlier
            // resource attempts could not reach.
            if (FindByName(ShellNav, "RootSplitView") is SplitView split)
            {
                // A SplitView the hook has not seen before may already hold a fill from its
                // own style, so the guard starts unknown rather than from the last answer.
                _paneFillOpaque = null;

                ApplyPaneBackground(split);
            }

            // The pane's corners are set on the SPLIT VIEW, not on the NavigationView.
            //
            // The chain was measured, not guessed. NavigationView.CornerRadius is a real
            // property and setting it takes (it read 0,0,8,0 afterwards), but it is not what
            // draws: the pane's visible surface is PaneRoot, a Grid inside RootSplitView, and
            // PaneRoot's CornerRadius is a TemplateBinding to the SplitView's own
            // CornerRadius. The SplitView's Style sets that from the theme resource
            // SplitViewPaneRootCornerRadius (generic.xaml:35088), which is why the resource
            // override this app already carried changed nothing - a Style setter beats a
            // dictionary entry.
            //
            // Measured before the fix: nav=0,0,8,0 but root=0,8,8,0, i.e. the framework's
            // own value was still in force.
            //
            // Only the bottom-right corner has anything to round against: the pane runs to
            // CornerRadius is NOT set here. It depends on which of the pane's three shapes is
            // on screen, so it is assigned from ApplyPaneWidth on every frame - see the note
            // there for which shape gets a corner and why.

            // CompositionTarget.Rendering, not PaneRoot.LayoutUpdated.
            //
            // LayoutUpdated looked like the right notification and is not: measured, the
            // pane's width went 320 -> 48 with the hook installed and SyncPaneOverlays
            // never ran, so the overlays kept the old edge. Rendering fires once per
            // composed frame whether or not anything re-laid-out, which is exactly the
            // guarantee this needs - the NavigationView's pane transition is a COMPOSITION
            // animation (it moves Clip, not layout), so no layout pass happens during it.
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += (_, _) => SyncPaneOverlays();

            DispatcherQueue.TryEnqueue(() =>
            {
            });
        }

        /// <summary>
        /// Draws the pane's overlays at the width the pane currently occupies.
        ///
        /// <para><b>Why this copies the template's number instead of recomputing the
        /// curve.</b> It used to recompute it, and that cannot stay in phase. The template's
        /// overlay durations are asymmetric - 350ms widening, 120ms narrowing
        /// (generic.xaml:35107-35114 and :35233-35237) - and a DispatcherQueueTimer fires
        /// after the frame has already been composed. Measured on the old build, a Compact
        /// collapse left the title-row strip of pane fill 321px wide while the pane below it
        /// had already reached 207px, and the strip hung over the content for about 230ms.
        /// </para>
        ///
        /// <para>The template's intermediate values ARE readable, just not by name:
        /// PaneTransform and PaneClipRectangleTransform are not FrameworkElements, so the
        /// name walk never finds them, but they are reachable through PaneRoot's
        /// RenderTransform and Clip. TryMeasureAnimatedPaneWidth reconciles the two shapes
        /// the two display modes animate, and the result is copied here once per composed
        /// frame, before that frame is built.</para>
        /// </summary>
        private void SyncPaneOverlays()
        {
            if (_paneAnimating)
            {
                // Copy the framework's own number instead of evaluating the same curve
                // in parallel.
                //
                // This runs once per composed frame and BEFORE the frame is built, which
                // is exactly where the animated transform value for that frame can be
                // read. The curve could not know when the frame starts: measured on the
                // previous build, the first tick arrived 13.7 ms in with the framework
                // already at clipX=200.2 while the overlay still read 320, and Compact
                // collapse showed 321 against the pane's 207 in the same frame.
                _paneAnimationReadable = TryMeasureAnimatedPaneWidth(out var live);

                if (_paneAnimationReadable)
                {
                    // The compositor paints this frame with the value the animation had
                    // at the frame's own start; the value reachable from here has already
                    // been advanced to the NEXT frame. Measured, the overlay therefore ran
                    // exactly half a frame ahead in both display modes and both
                    // directions: Compact open 172 px on the title row against 132 px in
                    // the pane with 207 px on the following frame, Minimal open 117 against
                    // 54 with 164 following. Both numbers sample the same curve one frame
                    // apart, so the midpoint of the last two reads is that frame's value.
                    //
                    // On the first frame there is no previous read and the animation has
                    // not been painted yet, so the start value is the right answer there.
                    _paneWidth = double.IsNaN(_panePreviousRead)
                        ? _paneAnimationFrom
                        : (_panePreviousRead + live) * 0.5;

                    _panePreviousRead = live;
                }
            }
            else
            {
                _paneWidth = MeasurePaneWidth();

                // _paneSettledWidth is deliberately NOT refreshed from here.
                //
                // It used to be, and that made it useless: MeasurePaneWidth() answers with the
                // DESTINATION the moment a transition begins, so by the time PaneClosing ran the
                // settled value had already been overwritten with the target, and the collapse
                // started from the value it was heading for. The settled width is owned by the
                // animation - written when a transition lands and seeded by ApplyPaneWidth while
                // nothing is running - so it is always the last width actually drawn.
            }

            ApplyPaneWidth(_paneWidth);

            // Driven from here as well as from UpdateShellPaneChrome, because this runs
            // once per composed frame and is therefore guaranteed to land AFTER the
            // framework has applied its own visual state. Firing only on the state-change
            // event lost the race: measured, the row stayed 0 tall and the key never
            // rendered, because ListSizeCompact had not been applied when the event ran.
            KeepPaneHeaderVisible(_paneWidth > 0);
        }

        /// <summary>
        /// Puts every element that has to follow the pane on one width.
        ///
        /// <para>One method rather than five assignments in two places: the strip in the
        /// title row, the backing column, the seam and the corner patch are one edge seen
        /// four ways, and the reported bug was exactly what happens when they are told
        /// different numbers.</para>
        /// </summary>
        private void ApplyPaneWidth(double width)
        {
            // MARGIN, not Width. The seam is one pixel wide and that is what makes it a line;
            // assigning the pane's width to it turned it into a full-width rectangle, and
            // because the brush is translucent white the whole pane then sat behind a 10%
            // white film. Measured from the report: the pane read (53,55,58) instead of
            // (30,32,36), which is exactly 10% white over the pane colour, and the strip
            // right of the pane read (66,66,65) - 10% white over the CONTENT colour - so the
            // film covered the pane and the content both. That is the "there is an extra
            // layer behind the rounded corner" in the report.
            ShellNavSeam.Margin = new Thickness(width, 0, 0, 0);


            ShellNavColumn.Width = width;
            // Visibility is NOT written here. Whether the pane is a base fill or a
            // veil is a backdrop question, and whether it is on screen at all is a width
            // question; a method that answers only the second cannot answer the pair.
            // ApplyPaneSurfaces answers both, and this just tells it the width.
            _paneWidth = width;
            ApplyPaneSurfaces();

            // Seed the settled width while nothing is running, so the very first transition has a
            // real place to start from. Once a transition has run, the animation owns it.
            if (!_paneAnimating)
            {
                _paneSettledWidth = width;
            }

            // Corners belong to the FLY-OUT, and "fly-out" means "opened from a hamburger".
            //
            // The rule used to be DisplayMode == Minimal, which is a property of the WINDOW WIDTH,
            // so the pane was dressed by how wide the window happened to be - not by what the user
            // did. Reported as two buttons producing two different results: the one on the rail
            // gave a bare column, the one in the title row gave a rounded, outlined panel.
            //
            // _paneOpenedByToggle is set by the click handler and cleared whenever the display
            // mode changes on its own, so:
            //
            //   hamburger, any width        fly-out   rounded, outlined
            //   window dragged past 760     native    square column or rail
            //   window dragged past 1120    native    square expanded pane
            var floating = ShellNav.IsPaneOpen && FloatingByToggle;

            var corner = floating
                ? new CornerRadius(0, 8, 8, 0)
                : new CornerRadius(0);

            ShellNavColumn.CornerRadius = corner;

            // The veil is the same rectangle and gets the same number, so the two can
            // never disagree about where the pane ends. Its Visibility is NOT written
            // here: the backdrop switch owns that (ApplyShellBackdropVeil), and a second
            // writer is how this file's edges drifted apart before. A width of zero
            // paints nothing, which is all a closed pane needs from this side.
            ShellNavColumnVeil.Width = width;
            ShellNavColumnVeil.CornerRadius = corner;

            // ONE edge per shape. The straight rule marks the two in-layout shapes; the stroked
            // outline marks the fly-out, because only the fly-out turns a corner and a straight
            // rule cannot follow it - reported as "the edge is still a straight line, it does
            // not cover the rounded corner".
            ShellNavSeam.Visibility = !floating && width > 0
                ? Visibility.Visible
                : Visibility.Collapsed;

            // Width and height, both taken from the column itself.
            //
            // ShellNavColumn is the pane's fill, so its laid-out size IS the pane's size - there
            // is no second number to get wrong. The outline cannot derive its height from the
            // grid: a Border with no child measures to nothing no matter how it is aligned, and
            // Stretch plus a transparent background did not change that (both measured). The
            // visible result was its bottom curve landing about fifty pixels down, in the middle
            // of the pane, where it read as a second and pointless rounded corner.
            //
            // Column height is available here because the column is laid out before this runs -
            // it is earlier in the same Grid and has a background, so it has a size from the
            // first pass. The guard covers the initial frames where it does not yet.
            ShellNavFlyoutEdge.Width = width;

            // Re-assigned every frame, with NO epsilon and no early-out.
            //
            // The previous version only wrote the height when it differed from the column's by
            // more than half a pixel, and the column reports 0 height on the frames before it has
            // been laid out. So the first write was skipped, the difference was then exactly 0
            // against the never-written 0 default, and the height stayed 0 for good - the outline
            // was given a width and no height, which draws nothing. Measured: the fly-out opened
            // from the rail button had no outline at all (x=321 read (41,42,41), plain content)
            // while the one from the title-row button had it ((76,78,74)).
            var columnHeight = ShellNavColumn.ActualHeight;
            if (columnHeight > 0)
            {
                ShellNavFlyoutEdge.Height = columnHeight;
            }
            ShellNavFlyoutEdge.Visibility = floating && width > 0
                ? Visibility.Visible
                : Visibility.Collapsed;

            // The framework's pane gets ONLY the bottom corner, and never the top one.
            //
            // PaneRoot's CornerRadius is a TemplateBinding to SplitView.CornerRadius, and the
            // SplitView's Style fills that from the theme resource
            // SplitViewPaneRootCornerRadius - a Style setter, so overriding the resource does
            // nothing (measured).
            //
            // It must not get the top corner because the SplitView lives in row 1: its top edge
            // is y=48, not the window's top. Rounding it there drew a SECOND top corner halfway
            // down the pane, right above the search field - measured as the edge stepping in
            // from x=320 to x=316 over five rows at y=49..53. The pane's real top corner is the
            // column's, at y=1..8, because the column spans both rows.
            if (FindByName(ShellNav, "RootSplitView") is SplitView paneHost)
            {
                paneHost.CornerRadius = floating
                    ? new CornerRadius(0, 0, 8, 0)
                    : new CornerRadius(0);
            }

            // ShellNavCornerPatch is gone, and this is why.
            //
            // It was a 24x20 rectangle of CONTENT colour pinned to the top-left of row 1 and
            // pushed right by the pane's width, so it covered the content side of the junction.
            // It existed to hide a rounded corner the framework drew there, antialiased against
            // the backdrop.
            //
            // That corner is now handled by ShellNavColumn, which owns the pane's fill and
            // rounds it itself, so the patch had nothing left to hide and instead drew a square
            // of content colour over the pane's right edge at y=48 - measured, a step from x=320
            // in to x=316 and back over five rows. That is the reported "a useless corner where
            // the title bar meets the pane". Proved by hiding the fly-out outline first: the
            // step survived, so it was never the outline's.
        }

        /// <summary>
        /// Runs the pane transition for the overlays, on the framework's own curve.
        ///
        /// <para>Started by PaneOpening and PaneClosing, which fire at the moment the
        /// framework starts its own animation, so the two begin on the same frame. The
        /// easing is the template's cubic-bezier(0.1, 0.9, 0.2, 1.0), and the duration is
        /// whichever of the template's two applies to this direction - 350ms widening,
        /// 120ms narrowing. See <see cref="PaneOpenAnimationMs"/> for the measurements.
        /// </para>
        ///
        /// <para>A DispatcherQueueTimer rather than a Storyboard: a Storyboard built in code
        /// throws 0x80070578 on this app because its namescope cannot resolve the targets,
        /// and a compositor animation throws 0xc000027b. A timer that writes plain double
        /// properties is the one route that works here, and it also lets the curve be
        /// evaluated exactly.</para>
        /// </summary>
        private void StartPaneWidthAnimation(double from)
        {
            var to = _paneAnimationTarget;

            _paneAnimating = true;
            _paneWidth = from;

            if (_paneTimer is null)
            {
                _paneTimer = DispatcherQueue.CreateTimer();
                _paneTimer.Interval = TimeSpan.FromMilliseconds(16);
                _paneTimer.Tick += (_, _) =>
                {
                    var elapsed = _paneStopwatch.Elapsed.TotalMilliseconds;
                    var progress = Math.Clamp(elapsed / _paneAnimationMs, 0, 1);

                    // Fallback only. While the template's transform is readable,
                    // SyncPaneOverlays owns this value and reads it off the frame that is
                    // about to be built; a timer can only ever read the frame before.
                    if (!_paneAnimationReadable)
                    {
                        var eased = EasePaneCurve(progress);

                        _paneWidth = _paneAnimationFrom + ((_paneAnimationTarget - _paneAnimationFrom) * eased);
                        ApplyPaneWidth(_paneWidth);
                    }

                    if (progress >= 1)
                    {
                        _paneAnimating = false;
                        _paneWidth = _paneAnimationTarget;
                        _paneSettledWidth = _paneAnimationTarget;

                        // Nothing is floating once a collapse has landed, so the click's claim is
                        // dropped here rather than on the click itself.
                        //
                        // "Collapsed" is not "reached zero". In Compact the pane collapses to the
                        // 48 DIP rail, not to nothing, so testing `<= 0.5` left the flag set for
                        // every Compact close - and the flag is what says "dress this as a
                        // fly-out". The result was a rail carrying rounded corners and an outline
                        // frame sized for a 320 wide panel: measured as a rounded, outlined
                        // rectangle around a 48px strip, with the outline drawn past the pane.
                        //
                        // A transition that ends narrower than it started is a collapse, whatever
                        // it ended at.
                        if (_paneAnimationTarget < _paneAnimationFrom - 0.5)
                        {
                            _paneOpenedByToggle = false;
                        }

                        ApplyPaneWidth(_paneWidth);
                        _paneTimer.Stop();
                    }
                };
            }

            _paneAnimationFrom = from;
            _panePreviousRead = double.NaN;

            // A widening transition runs the template's 350ms, a narrowing one its 120ms.
            // BeginPaneTransition has already rejected |from - target| < 0.5, so the two are
            // never equal here and this comparison has no tie to break.
            _paneAnimationMs = to > from ? PaneOpenAnimationMs : PaneCloseAnimationMs;

            // Stop before starting, every time. A DispatcherQueueTimer that is already
            // running keeps the phase it was created with, so Start() on a running timer is
            // a no-op while the stopwatch below has just been reset to zero: the next tick
            // can then arrive almost immediately (whatever was left of the old interval) and
            // the curve is evaluated at a progress it has not reached. That is what made
            // repeated quick toggles drift - reported as "the bar lags the pane a little when
            // collapsing repeatedly", which is a phase error that accumulates, not a wrong
            // duration.
            _paneTimer.Stop();
            _paneStopwatch.Restart();
            _paneTimer.Start();
        }

        /// <summary>
        /// Reads the width the pane is actually showing, out of the template's own
        /// animated values.
        ///
        /// <para>Both overlay transitions move parts that are readable from managed code,
        /// and they move DIFFERENT parts, so the two are reconciled once here rather than
        /// guessed at twice:</para>
        ///
        /// <list type="bullet">
        /// <item>Minimal slides the pane: PaneTransform.TranslateX runs from
        /// -OpenPaneLength to 0 and PaneClipRectangleTransform.TranslateX from
        /// OpenPaneLength to 0 (generic.xaml:35107-35114).</item>
        /// <item>Compact leaves the pane in place and only unclips it:
        /// PaneClipRectangleTransform.TranslateX runs from
        /// NegativeOpenPaneLengthMinusCompactLength to 0 (generic.xaml:35174-35176).</item>
        /// </list>
        ///
        /// <para>Both reduce to <c>translate + width + min(0, clip)</c>: measured at rest
        /// Compact gives 0 + 320 - 272 = 48 and Minimal open gives 0 + 320 + 0 = 320, which
        /// match the values the framework itself reports through UI Automation.</para>
        ///
        /// <para>Returns false when the parts cannot be found, so the caller can fall back
        /// to the curve instead of freezing the overlays.</para>
        /// </summary>
        private bool TryMeasureAnimatedPaneWidth(out double width)
        {
            width = 0;

            if (FindByName(ShellNav, "PaneRoot") is not Grid root)
            {
                return false;
            }

            var paneWidth = root.ActualWidth;

            if (paneWidth <= 0)
            {
                return false;
            }

            // PaneTransform and PaneClipRectangleTransform are not FrameworkElements, so
            // the name walk cannot reach them; the geometry and the render transform are
            // the two handles to the same live objects.
            var translate = (root.RenderTransform as CompositeTransform)?.TranslateX ?? 0.0;
            var clip = (root.Clip as RectangleGeometry)?.Transform as CompositeTransform;
            var clipTranslate = clip?.TranslateX ?? 0.0;

            width = Math.Clamp(translate + paneWidth + Math.Min(0.0, clipTranslate), 0.0, paneWidth);
            return true;
        }

        /// <summary>
        /// The template's easing, evaluated directly.
        ///
        /// <para>cubic-bezier(0.1, 0.9, 0.2, 1.0): the x coordinates are the time parameter
        /// and the y coordinates the output, so the curve has to be solved for t at a given x
        /// before it can be sampled by progress. Eight Newton steps is enough at this
        /// precision; the curve is monotonic in x, which is what makes that safe.</para>
        /// </summary>
        private static double EasePaneCurve(double x)
        {
            const double X1 = 0.1, Y1 = 0.9, X2 = 0.2, Y2 = 1.0;

            double Bezier(double a, double b, double s) =>
                (3 * a * s * ((1 - s) * (1 - s))) + (3 * b * s * s * (1 - s)) + (s * s * s);

            var lo = 0.0;
            var hi = 1.0;
            var t = x;

            for (var i = 0; i < 24; i++)
            {
                var bx = Bezier(X1, X2, t);

                if (Math.Abs(bx - x) < 1e-4)
                {
                    break;
                }

                if (bx < x)
                {
                    lo = t;
                }
                else
                {
                    hi = t;
                }

                t = (lo + hi) / 2;
            }

            return Bezier(Y1, Y2, t);
        }

        /// <summary>
        /// Nothing painted, for the surfaces the shell draws itself.
        ///
        /// <para>Shared rather than built per call because ApplyPaneBackground runs on
        /// every theme change and every backdrop change, and a fresh brush each time
        /// would make the SplitView restyle itself for no visible reason.</para>
        /// </summary>
        private static readonly SolidColorBrush TransparentBrush =
            new(Microsoft.UI.Colors.Transparent);

        /// <summary>
        /// What the SplitView's pane fill was last told, so a repeat of the same answer does
        /// not restyle the SplitView. Null means it has not been told anything yet.
        /// </summary>
        private bool? _paneFillOpaque;

        /// <summary>The theme the current pane fill was resolved for.</summary>
        private ElementTheme _paneFillTheme;

        /// <summary>
        /// Paints the pane for the theme the window is actually on - or, when a backdrop is
        /// in play and the pane sits in the layout, paints nothing and lets the shell's own
        /// column show it.
        ///
        /// <para>The brush has to be resolved per element theme, not through
        /// <c>Application.Current.Resources</c>. That indexer answers for the APPLICATION
        /// theme, and the shell puts <c>RequestedTheme</c> on the window's content root - so a
        /// window on Light under a Dark system got the Dark pane and the whole left column
        /// stayed near-black beside a near-white page. Measured on the Light capture:
        /// <c>(30,32,36)</c> across the pane column while the content read
        /// <c>(242,244,249)</c>.</para>
        ///
        /// <para>A second writer, because this value is not markup: the SplitView is built by
        /// the NavigationView's template, so <c>{ThemeResource}</c> cannot reach it and the
        /// assignment has to be repeated when the theme changes. Besides
        /// <see cref="HookPaneLayout"/> (which runs once per pane shape), callers are the
        /// window's own theme update and the search field's repaint.</para>
        /// </summary>
        private void ApplyPaneBackground(SplitView split)
        {
            // This fill answers the same question the two rects behind it do: is the PAGE
            // behind this pane, or is the pane sitting on a column of its own?
            //
            // With a backdrop and an IN-LAYOUT pane the template must paint NOTHING - the
            // pane's appearance is then the ShellNavColumn / ShellNavColumnVeil pair, which
            // lives in the window's own grid and is the only place the two fills can be
            // swapped without a brush being resolved from code. An opaque PaneBackground
            // there would cover the veil completely and the pane would go straight back to
            // being a block.
            //
            // An OVERLAY pane is the opposite case, and getting it wrong is exactly what the
            // hamburger's pane showed. The shell's two rects are drawn BEHIND the
            // NavigationView, so behind the page as well; a transparent fill here therefore
            // lets the page itself show through the fly-out. Measured with the pane open on
            // an 820x900 window: the library cards' own thumbnails were still readable inside
            // the pane, and the bright-pixel count over the pane's rows was identical open
            // and closed - 6749 against 6749. So the fly-out's opaque fill has to be this
            // one, and ApplyPaneSurfaces calls back into here when the pane opens.
            //
            // Without a backdrop the opaque brush stays either way: it is the same colour the
            // column shows, so the two painters agree and nothing changes on that path.
            var opaque = _styleManager?.HasBackdrop != true || PaneIsOverlay;
            var theme = _styleManager?.EffectiveTheme ?? ElementTheme.Default;

            // Repainting a brush the SplitView already holds makes it restyle itself for no
            // visible reason, and this now runs once per frame of the pane's animation.
            if (_paneFillOpaque == opaque && _paneFillTheme == theme)
            {
                return;
            }

            _paneFillOpaque = opaque;
            _paneFillTheme = theme;

            // An explicit transparent brush, not null: null hands the decision back to the
            // template, whose NavigationViewDefaultPaneBackground alias is pinned to
            // MpvShellPaneBrush - measured, the pane stayed (30,32,36) across its whole
            // width with nothing of the veil showing.
            split.PaneBackground = opaque
                ? ThemeResource.Brush(theme, "MpvShellPaneBrush")
                : TransparentBrush;
        }

        private void ShellNav_PaneOpened(NavigationView sender, object args)
        {
            UpdateShellPaneChrome();

            HookPaneLayout();
        }

        private void ShellNav_PaneClosed(NavigationView sender, object args) => UpdateShellPaneChrome();

        // The two "opening" edges exist for one reason: anything that changes
        // MEASUREMENT has to be settled before the pane starts moving, not after
        // it has arrived. Changing it on PaneOpened is what made the footer
        // label appear a frame after the rest of the pane.
        //
        // They also start the overlays' animation, because this is the moment the
        // framework starts its own: the pane widens (or narrows) from whatever it is
        // drawing now, so that is the value the animation begins at.
        private void ShellNav_PaneOpening(NavigationView sender, object args)
        {
            // Read where the pane is NOW, before the framework moves it, and animate from
            // there. Asking after UpdateShellPaneChrome would read the destination.
            BeginPaneTransition(ShellNav.OpenPaneLength);

            UpdateShellPaneChrome();
        }

        private void ShellNav_PaneClosing(NavigationView sender, object args)
        {
            // Back to the rail in Compact, to nothing in Minimal, and to nothing in Expanded
            // (where the pane has no collapsed shape at all - the toggle is hidden there).
            var target = ShellNav.DisplayMode == NavigationViewDisplayMode.Compact
                ? ShellNav.CompactPaneLength
                : 0;

            BeginPaneTransition(target);

            UpdateShellPaneChrome();
        }

        /// <summary>
        /// Starts the overlays' transition from the width that is on screen right now.
        ///
        /// <para>The start is sampled from the element, not from the previous target: a
        /// transition that is interrupted half-way - open, then close before it settles -
        /// has to continue from the pixels the user is looking at, not snap back to the
        /// value the last transition ended on.</para>
        /// </summary>
        private void BeginPaneTransition(double target)
        {
            // The start comes from _paneWidth - where the overlays ARE - not from
            // MeasurePaneWidth().
            //
            // Measuring here was wrong and is why the strip still arrived first: PaneOpening
            // and PaneClosing fire AFTER the framework has already decided the pane's new
            // width, so the element reports the DESTINATION at the moment these handlers run.
            // Measured: the animation was being started from 320 to 320 and from 48 to 48, so
            // it produced no intermediate frames at all while the pane itself glided.
            //
            // _paneWidth is the value the last animation settled on (or the last value
            // SyncPaneOverlays measured), so it is genuinely where the overlays are standing
            // when this transition starts - and it stays correct if a transition is
            // interrupted half-way.
            // Never MeasurePaneWidth() and never _paneWidth here. MeasurePaneWidth() answers
            // with the DESTINATION at this moment (the framework has already decided the new
            // width when these handlers fire) and _paneWidth is republished from it every
            // frame, so it carries the same contamination. Measured with _paneWidth: collapsing
            // started from 48 - the destination - and ran 48 -> 48, so the overlays snapped
            // while the pane glided, while expanding looked correct because the field still
            // held the old value at that instant.
            //
            // Mid-transition the live value is right: an interrupted transition has to continue
            // from the pixels on screen rather than jump back to where the last one ended.
            var from = _paneAnimating ? _paneWidth : _paneSettledWidth;

            if (Math.Abs(from - target) < 0.5)
            {
                _paneAnimating = false;
                _paneWidth = target;
                ApplyPaneWidth(target);
                return;
            }

            _paneAnimationTarget = target;
            StartPaneWidthAnimation(from);
        }

        private void ShellNav_DisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
        {
            // A display-mode change comes from the window being resized across a threshold, not
            // from the hamburger. Whatever the pane looks like after this is the native shape for
            // that width, so any fly-out styling the last click asked for is no longer the user's
            // intent.
            _paneOpenedByToggle = false;

            UpdateShellPaneChrome();

            // A mode change is driven by the window crossing a threshold, and the
            // framework relays the template out on its own schedule. Measured, the
            // column has been read as the rail width for one frame after the mode
            // already said Expanded - and if nothing asks again the shell's column
            // stays a rail under a pane that has already widened. Ask again once the
            // layout pass has run, and once more if the first answer was still short.
            VerifyPaneWidthForMode();
        }

        /// <summary>
        /// Re-reads the pane width after a mode change, twice, so that an Expanded
        /// mode cannot be left sitting on a rail-width column.
        /// </summary>
        /// <remarks>
        /// This is a re-ASK, not a second opinion: MeasurePaneWidth is the one place
        /// that decides, and calling UpdateShellPaneChrome is what makes the column
        /// follow it. Queued at Background priority so the framework's own layout for
        /// the new mode has run first.
        /// </remarks>
        private void VerifyPaneWidthForMode(int attempt = 0)
        {
            DispatcherQueue.TryEnqueue(
                Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                () =>
                {
                    UpdateShellPaneChrome();

                    var mode = ShellNav.DisplayMode;

                    var shortOfExpanded = mode == NavigationViewDisplayMode.Expanded
                        && _paneWidth < ShellNav.OpenPaneLength - 1;

                    // A rail under an Expanded mode is the reported shape; one retry
                    // covers the frame where the framework has not relaid out yet, and
                    // a third is not worth it - if it is still short, the width really
                    // is short.
                    if (shortOfExpanded && attempt < 1)
                    {
                        VerifyPaneWidthForMode(attempt + 1);
                    }
                });
        }

        /// <summary>
        /// The pane has two shapes - the full pane and the rail - and two things
        /// still have to be told which one is on screen: the footer's label, and
        /// the strip of pane surface that carries the pane's fill up through the
        /// title bar row. The search is not a third: it is the NavigationView's
        /// own AutoSuggestBox slot, and the framework swaps the box for its rail
        /// button on its own.
        ///
        /// The toggle moved out of the framework's hands on purpose. Its
        /// PaneToggleButton is drawn inside the pane root, which lives in the
        /// row under the title bar, so it could never sit beside the back arrow
        /// the way the official player's does - and because it lands on the
        /// rail's axis it read as the first navigation item rather than as a
        /// key. The shell now draws ShellPaneToggleButton in the title row and
        /// calls IsPaneOpen itself; this method only decides whether it has
        /// anything to toggle, which is "not while the pane is expanded" - the
        /// requested "no collapse button while the pane is open".
        /// </summary>
        /// <summary>
        /// How wide the navigation pane is right now, in DIP, read from the element.
        ///
        /// <para>Falls back to the state variables when the pane has not been realised yet
        /// (the first call runs before the template has produced a PaneRoot), which is the
        /// one moment where no rendered width exists to read.</para>
        /// </summary>
        private double MeasurePaneWidth()
        {
            if (!ShellNav.IsPaneVisible)
            {
                return 0;
            }

            // NOTHING when the pane is the overlay shape and is closed.
            //
            // In Minimal display mode the pane floats OVER the content instead of taking a
            // column, so a closed pane leaves no column behind - but IsPaneVisible stays
            // true for an overlay that can still be opened. That is why the title-row
            // strip, the seam and the corner patch all survived a hidden pane in the
            // screenshot: they were being told to draw for a pane that was not on screen.
            //
            // Minimal + closed is the one combination that means "no pane, no edge"; the
            // expanded and compact shapes both keep a column, so they are unaffected.
            // In Minimal the framework does NOT keep IsPaneOpen true while its overlay pane is
            // showing. Measured: PaneOpening was raised with isOpen=True, and one frame later the
            // property was back to false, because the overlay is tracked by the popup and not by
            // this flag. Reading it here therefore answered "closed" for a pane that was plainly
            // on screen - and that one wrong answer was the whole of the collapse bug:
            //
            //   * MeasurePaneWidth() returned 0 while the overlay was up, so the per-frame sync
            //     overwrote the settled width with 0 ("IDLE-SYNC settled 320.0 -> 0.0").
            //   * The next collapse then began from 0 and ran 0 -> 0, which BeginPaneTransition
            //     short-circuits, so the pane snapped shut with no animation at all - no START, no
            //     ticks. Reported for several rounds as "collapsing is much slower / the bar lags".
            //
            // _paneOpenedByToggle is the shell's own record of "the user opened this", so in
            // Minimal it - not IsPaneOpen - says whether the overlay is up.
            if (ShellNav.DisplayMode == NavigationViewDisplayMode.Minimal
                && !ShellNav.IsPaneOpen
                && !(FloatingByToggle))
            {
                return 0;
            }

            // Expanded is the one mode whose pane is open by definition: above the
            // threshold the pane is permanent and the framework keeps it at its full
            // width. Every probe below reads a number the framework owns and animates,
            // and any of them can still answer with the RAIL for a few frames after the
            // mode changes - which is exactly the reported shape: window wide enough for
            // the full pane, a rail on screen, and no key anywhere, because Expanded is
            // also the mode that draws no key. Answering from the mode cannot disagree
            // with the mode.
            if (ShellNav.DisplayMode == NavigationViewDisplayMode.Expanded)
            {
                return ShellNav.OpenPaneLength;
            }

            // The pane's width AS THE FRAMEWORK IS ANIMATING IT.
            //
            // Every XAML-side width was measured and every one of them is a step function.
            // In Compact at a 900 DIP window:
            //   * PaneRoot.Clip reads (0,0,320x739) in BOTH states - it is the pane's fixed
            //     slot, not its visible width.
            //   * PaneContentGrid.ActualWidth and the SplitView's own column both read 48 or
            //     320 and jump between them.
            //   * PaneRoot's CompositeTransform stays at translate 0 / scale 1 throughout.
            // Measured consequence, from a live capture at 30 fps: the title-row strip was
            // 327px wide on the first frame while the pane below it was still 55px.
            //
            // What actually moves is the SplitView's pane offset, animated by the
            // NavigationView template itself (generic.xaml, the ListSizeCompact transition):
            // a SplineDoubleKeyFrame over 120ms with KeySpline 0.1,0.9 0.2,1.0 on
            // TemplateSettings.NegativeOpenPaneLengthMinusCompactLength. So the visible pane
            // is CompactPaneLength plus that offset, and the overlap the clip hides is what
            // is left. This reads the framework's own animated number rather than trying to
            // reproduce its timing.
            if (FindByName(ShellNav, "RootSplitView") is SplitView host)
            {
                var offset = host.TemplateSettings.NegativeOpenPaneLengthMinusCompactLength;

                if (offset < 0)
                {
                    // Still -x wide: the pane is partly clipped away, so what is on screen is
                    // the compact strip plus however much has been revealed.
                    var revealed = host.CompactPaneLength + offset;

                    if (revealed > 0)
                    {
                        return Math.Min(revealed, host.OpenPaneLength);
                    }
                }

                if (ShellNav.IsPaneOpen || FloatingByToggle)
                {
                    return host.OpenPaneLength;
                }
            }

            if (FindByName(ShellNav, "PaneContentGrid") is FrameworkElement pane
                && pane.ActualWidth > 0)
            {
                return pane.ActualWidth;
            }

            // The fallback asks the same question as everything above. It read IsPaneOpen alone,
            // so in Minimal it answered 0 for an open overlay, and that number was what the
            // collapse tried to start from.
            var paneUp = ShellNav.IsPaneOpen || FloatingByToggle;

            return paneUp
                ? ShellNav.OpenPaneLength
                : ShellNav.DisplayMode == NavigationViewDisplayMode.Minimal
                    ? 0
                    : ShellNav.CompactPaneLength;
        }

        private static object? FindByName(Microsoft.UI.Xaml.DependencyObject root, string name)
        {
            var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);

            for (var i = 0; i < count; i++)
            {
                var kid = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);

                if ((kid as FrameworkElement)?.Name == name)
                {
                    return kid;
                }

                var hit = FindByName(kid, name);

                if (hit is not null)
                {
                    return hit;
                }
            }

            return null;
        }

        private void UpdateShellPaneChrome()
        {
            var expanded = ShellNav.IsPaneOpen || ShellNav.DisplayMode == NavigationViewDisplayMode.Expanded;

            // The framework's own toggle is off for good; the shell draws its
            // own in the title row (ShellPaneToggleButton), and its visibility
            // is decided below, together with the pane surface it belongs to.
            //
            // Opacity, not Visibility: collapsing the label changes the footer's
            // desired size, and the NavigationView measures its pane from that.
            // In the rail that made the label disappear a frame late and come
            // back a frame late - the reported "Settings word lags the pane".
            // Opacity touches rendering only, so both shapes measure the same.
            ShellSettingsText.Opacity = expanded ? 1 : 0;

            // The pane reads as one surface from the window's top edge, so this
            // strip has to be exactly as wide as the pane is showing - the rail
            // in the collapsed state, the full pane when it is open (including
            // the overlay shape a narrow window uses), and nothing at all when
            // the pane is a closed fly-out.
            // Nothing at all while the pane is hidden - the playing page puts it
            // away (ApplyShellPageChrome) - or the strip would keep painting a
            // pane-coloured block in the title row with no pane under it.
            // What the pane is showing RIGHT NOW, which is the open pane, the
            // rail, or nothing.
            //
            // The previous switch read DisplayMode alone, and at a window wider
            // than ExpandedModeThresholdWidth the mode is ALWAYS Expanded - so an
            // Expanded pane that the toggle had just collapsed still reported
            // OpenPaneLength. The strip stayed 320 wide while the visible pane was
            // the 48 rail. That was invisible for as long as this strip only had
            // to match a brush that was also everywhere else; it became a line
            // hanging in the content area the moment the seam sat on its edge.
            // The pane's width AS RENDERED, sampled from the element itself.
            //
            // Every version before this one assigned from a state variable - IsPaneOpen,
            // DisplayMode, OpenPaneLength - and all of those change in STEPS while the
            // NavigationView animates its pane by CLIPPING it: measured, PaneRoot reported
            // ActualWidth 0 with Clip=-272,0,320,592 for the whole transition, then 320
            // once it settled. So the state said "open" from the first frame while the
            // pixels arrived at the end, and these overlays jumped to the destination
            // immediately - the reported half-beat lag on the title row, and the seam that
            // sometimes failed to retract at all after repeated toggles, because a step
            // function has no way to land on an intermediate value.
            // The width the overlays should use. While a transition is running this is the
            // value the animation has reached, not the destination: asking the element here
            // would set every overlay to the FINAL width on the frame the transition starts,
            // which is exactly the "the bar arrives first and the pane catches up" the
            // animation exists to stop. Measured before this: at t=3 the strip was already
            // 301px while the pane below it was 263, and it was at its destination by t=4.
            var paneWidth = _paneAnimating ? _paneWidth : MeasurePaneWidth();

            _paneWidth = paneWidth;

            ApplyPaneWidth(paneWidth);

            // ONE key, TWO places. Which place is decided by the pane's display mode,
            // not by whether the pane happens to be open.
            //
            // The distinction matters because opening the pane means two different
            // things in two different modes. In Compact the pane is a COLUMN that
            // widens from 48 to 320 - so the key stays on the column, above the search
            // field, where it is the control for the block it just widened and where
            // the official player draws it. In Minimal the pane is a FLY-OUT over the
            // content that leaves no column behind - so the key stays in the title row
            // even while the fly-out is open, which is again where the official player
            // keeps it. Reading IsPaneOpen instead of DisplayMode collapsed both
            // hamburgers the moment the pane opened, leaving the pane with no way back
            // except the same toggle twelve inches away in the other mode's position.
            //
            // Measured against the official player at 900 DIP: with the pane open as a
            // column its header key sits at y=105..122, the search glyph at 172..195 and
            // the first item at 254..281 - identical to the rail's numbers, because the
            // header row and the search slot are the same in both shapes.
            var mode = ShellNav.DisplayMode;

            // No column at all: the playing page puts the pane away, and a closed Minimal
            // fly-out leaves nothing behind either (MeasurePaneWidth answers 0 for both).
            var noPane = paneWidth <= 0;

            // A pane that is not on screen at all has no column to carry a key, so the
            // title row is the only place left.
            var inPane = !noPane && mode == NavigationViewDisplayMode.Compact;

            // Expanded normally draws no key at all, because its pane is always open
            // and a key whose only job is to open something already open is noise.
            // "Normally" is the whole of it: if the column did not reach the pane's
            // open width, the pane is on screen as a rail and there is nothing to
            // press - measured, that state has no key in either place. So Expanded
            // only counts as answered while the column is actually the full width.
            var shortExpanded = mode == NavigationViewDisplayMode.Expanded
                && paneWidth < ShellNav.OpenPaneLength - 1;

            // The playing page takes the pane away entirely (ApplyShellPageChrome
            // sets IsPaneVisible false). A key there opens a pane the page has just
            // said it does not want, so the title row offers nothing while playing.
            var inTitleRow = !_pageIsPlaying
                && (noPane || mode == NavigationViewDisplayMode.Minimal || shortExpanded);

            // Expanded is the third answer: the pane is always open at its full width, so
            // a key whose only job was to open it would be an affordance for something
            // that has always already happened.

            ShellPaneToggleButtonInPane.Visibility = inPane
                ? Visibility.Visible
                : Visibility.Collapsed;

            ShellPaneToggleButton.Visibility = inTitleRow
                ? Visibility.Visible
                : Visibility.Collapsed;

            ApplyPaneToggleText();
        }

        /// <summary>
        /// Re-opens the pane's header slot after the framework has emptied it.
        ///
        /// <para><b>Why this cannot be XAML.</b> The NavigationView template's
        /// <c>ListSizeCompact</c> visual state carries
        /// <c>Setter Target="PaneHeaderContentBorder.Visibility" Value="Collapsed"</c>
        /// (measured in the framework's generic.xaml, line 17435 of the version this app
        /// ships). That state is what makes the rail a rail, so in the rail the header slot
        /// is always empty - and the rail is the one shape this key is drawn in. A
        /// visual-state setter outranks a local value; the style resource that used to hold
        /// <c>Visibility=Visible</c> therefore never had a chance, and in fact the template
        /// does not read that resource key at all, so it was inert rather than losing a
        /// precedence contest.</para>
        ///
        /// <para>Assigning the property after the state has been applied does win, because
        /// a local value is written over the state's value. The state is re-applied on
        /// every display-mode change, which is why this is called from
        /// UpdateShellPaneChrome - the one method that already runs for each of those.</para>
        ///
        /// <para>The slot is hidden when the pane is, rather than forced visible: with no
        /// column on screen there is nothing to put in it.</para>
        /// </summary>
        private void KeepPaneHeaderVisible(bool paneIsOnScreen)
        {
            if (FindByName(ShellNav, "PaneHeaderContentBorder") is not FrameworkElement header)
            {
                // The template has not been applied yet. This runs again on the next pane
                // change, and the slot is not on screen until then either.
                return;
            }

            var wanted = paneIsOnScreen
                ? Visibility.Visible
                : Visibility.Collapsed;

            // Idempotent on purpose: the caller runs once per frame, and assigning a
            // different value each time would invalidate layout every frame.
            if (header.Visibility != wanted)
            {
                header.Visibility = wanted;
            }
        }

        /// <summary>
        /// Names the hamburger after what pressing it will do.
        ///
        /// The button is a single FontIcon: UIA reports a control with no
        /// accessible name and no tooltip, which is what a screen reader reads
        /// out for the one control that opens the whole navigation pane. The
        /// word is Expand or Collapse depending on IsPaneOpen, so it is derived
        /// here rather than fixed in markup.
        /// </summary>
        private void ApplyPaneToggleText()
        {
            var lang = AppContext.AppLang;
            var label = ShellNav.IsPaneOpen ? lang.Collapse : lang.Expand;
            // Both copies: they are one key in two places, so they must not drift apart in
            // either their label or their tooltip. The pane copy's meaning is fixed by its
            // position - while the pane is a rail it only ever opens - but the label is
            // applied to both so a future state cannot leave one of them unnamed.
            AutomationProperties.SetName(ShellPaneToggleButton, label);
            ToolTipService.SetToolTip(ShellPaneToggleButton, label);

            AutomationProperties.SetName(ShellPaneToggleButtonInPane, label);
            ToolTipService.SetToolTip(ShellPaneToggleButtonInPane, label);
        }

        /// <summary>
        /// The pane's search box, forwarded to the library.
        ///
        /// Only user typing is forwarded. A TextChanged also fires when the box
        /// is set programmatically - including by this app when the language
        /// changes - and treating one of those as a search would filter the
        /// grid on text the user never typed.
        /// </summary>
        /// <summary>
        /// Paints the pane's search field.
        ///
        /// <para><b>Why this is code and not markup.</b> Everything declarative was tried and
        /// measured: AutoSuggestBox.Background, the TextControl* keys the framework's own
        /// AutoSuggestBoxTextBoxStyle reads (declared both locally and at application scope),
        /// and a self-drawn Border wrapped around the box. The first two changed nothing, and
        /// the third rendered zero pixels - the AutoSuggestBox slot takes the CONTROL out of
        /// what it is given and lays it out itself, so nothing beside it survives.</para>
        ///
        /// <para>Setting the property here wins because it is assigned after the template has
        /// been applied: a local value outranks a Style setter, which is exactly the contest
        /// the theme keys were losing.</para>
        /// </summary>
        private void ApplySearchFieldSurface()
        {
            // The field's colours come from App.xaml, which defines the TextControl* theme
            // keys the template's Focused state animates from. Those pins cannot move down
            // into Styles.xaml: a key inside a merged dictionary's ThemeDictionaries loses to
            // XamlControlsResources' own copy, which is why every earlier attempt made the
            // field go transparent on click. They are right for a dark window and wrong for
            // a light one, so what code does is re-shade them AT THE CONTROL, where lookup
            // stops before it ever reaches App.Resources - see ApplySearchFieldInner.
            //
            // What is left for this method is the SHAPE: the corner radius, and the resting
            // rule. The resting thickness cannot come from TextControlBorderThemeThickness,
            // because the TextBox style applies that setter once and a theme key resolved at
            // that moment cannot be a per-state rule; measured, the resting field had no
            // bottom edge at all.
            var theme = _styleManager?.EffectiveTheme ?? ElementTheme.Default;
            var resting = ThemeResource.Brush(theme, "MpvSearchRuleRestBrush");

            // The FILL is per theme too, and for the same reason the rule is.
            //
            // App.xaml pins the TextControl* keys to a dark #2A2D33 at application scope,
            // because a same-named key inside Styles.xaml's theme dictionaries loses to
            // XamlControlsResources' own copy - the field went transparent on focus for
            // exactly that reason. That pin is right for a dark window and wrong for a
            // light one: measured on the Light capture, the box stayed (42,45,51) with
            // black placeholder text on it, since the glyphs follow the ELEMENT theme.
            //
            // Assigned here rather than moved into a themed dictionary because this is the
            // same contest the rule already wins - a local value set after the template is
            // applied outranks the Style setter. This is the OUTER half only: the box the
            // template actually paints with is the inner TextBox, which ApplySearchFieldInner
            // handles along with the five per-state keys.
            var fill = ThemeResource.Brush(theme, "MpvSearchBoxFillBrush");

            ShellLibrarySearch.CornerRadius = new CornerRadius(4);
            ShellLibrarySearch.BorderBrush = resting;
            ShellLibrarySearch.BorderThickness = new Thickness(0, 0, 0, 1);

            ShellLibrarySearch.Background = fill;

            if (!_searchFieldInnerHooked)
            {
                _searchFieldInnerHooked = true;

                // Once: the template appears at first layout, which is after this runs
                // in the constructor. Not tied to a theme change - a theme change goes
                // through UpdateTheme, which calls this method again with the template
                // already there.
                ShellLibrarySearch.Loaded += (_, _) => ApplySearchFieldInner();
            }

            ApplySearchFieldInner();
        }

        /// <summary>
        /// Whether the deferred first-layout repaint has been hooked. A field on the
        /// window, because the subscription must not stack: ApplySearchFieldSurface runs
        /// once per language re-apply as well.
        /// </summary>
        private bool _searchFieldInnerHooked;

        /// <summary>
        /// The inner TextBox half of <see cref="ApplySearchFieldSurface"/>.
        ///
        /// <para>Split out because the template does not exist yet when the shell is
        /// built: <c>FindDescendant&lt;TextBox&gt;</c> answered null during the
        /// constructor, so the fill set on the AutoSuggestBox had nothing under it and
        /// the field stayed on App.xaml's application-scope #2A2D33 - measured on the
        /// Light capture as (42,45,51) across the whole search box. This runs from the
        /// control's Loaded event, which ApplySearchFieldSurface subscribes once.</para>
        ///
        /// <para>On the TextBox as well as on the AutoSuggestBox above it: the box is what
        /// actually paints the field - the AutoSuggestBox hands its slot to the control
        /// it is given - so filling only the outer one leaves the inner one's
        /// app-scope fill covering it.</para>
        /// </summary>
        private void ApplySearchFieldInner()
        {
            if (FindDescendant<TextBox>(ShellLibrarySearch) is not TextBox inner)
            {
                return;
            }

            var theme = _styleManager?.EffectiveTheme ?? ElementTheme.Default;
            var resting = ThemeResource.Brush(theme, "MpvSearchRuleRestBrush");
            var fill = ThemeResource.Brush(theme, "MpvSearchBoxFillBrush");

            // A box, not a rule under one.

            // The field used to be bounded by its fill alone, with a single darker
            // line along the bottom. Measured against the official player that reads
            // as a hole: it draws a full 1px box in (226,229,234) - the same pale grey
            // as its pane divider - and the box is what makes the field look like a
            // field at rest. Reported as "the outline is still not there", which was
            // true of this surface and of nothing else on the page.

            // The darker resting rule stays, on the AutoSuggestBox above this one:
            // that border draws just outside the inner box, so the two stack into
            // the pale box plus darker baseline the official has.
            inner.CornerRadius = new CornerRadius(4);
            inner.BorderBrush = ThemeResource.Brush(theme, "MpvFieldEdgeBrush");
            inner.BorderThickness = new Thickness(1);
            inner.Background = fill;

            // The resting fill above is a local value and outranks the Style setter, but
            // the FOCUSED fill is not: that state reads TextControlBackgroundFocused, and
            // App.xaml pins it at application scope to the dark #2A2D33. Measured on the
            // Light capture, clicking the field put (42,45,51) straight back for as long as
            // it held focus. An element-scope entry wins over the application one, because
            // a template child's lookup walks up the visual tree and stops at the
            // AutoSuggestBox long before it reaches App.Resources.
            foreach (var key in SearchFieldFillKeys)
            {
                ShellLibrarySearch.Resources[key] = fill;
            }
        }

        /// <summary>
        /// The five state keys the framework's TextBox template resolves its own fill
        /// from, in every state one can reach this field in.
        ///
        /// <para>One entry per state rather than only the focused one: the pointer-over and
        /// disabled states read their own keys, and setting some of them would make the
        /// field change shade when the cursor crossed it.</para>
        /// </summary>
        private static readonly string[] SearchFieldFillKeys =
        {
            "TextControlBackground",
            "TextControlBackgroundRest",
            "TextControlBackgroundFocused",
            "TextControlBackgroundPointerOver",
            "TextControlBackgroundDisabled",
        };

        /// <summary>First descendant of the given type, or null.</summary>
        private static T? FindDescendant<T>(Microsoft.UI.Xaml.DependencyObject root)
            where T : Microsoft.UI.Xaml.DependencyObject
        {
            var count = VisualTreeHelper.GetChildrenCount(root);

            for (var i = 0; i < count; i++)
            {
                var kid = VisualTreeHelper.GetChild(root, i);

                if (kid is T hit)
                {
                    return hit;
                }

                var deeper = FindDescendant<T>(kid);

                if (deeper is not null)
                {
                    return deeper;
                }
            }

            return null;
        }

        private void ShellLibrarySearch_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                ActivePlayer?.ApplyLibrarySearch(sender.Text);
            }
        }

        /// <summary>
        /// The same path as the page's own open-file command, so the two entry
        /// points cannot drift apart in what they do with the file.
        /// </summary>
        private void ShellOpenFileMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ActivePlayer?.OpenFileFromShell();
        }

        private void ShellOpenFolderMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ActivePlayer?.OpenFolderFromShell();
        }

        private void ShellOpenUrlMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ActivePlayer?.OpenUrlFromShell();
        }

        /// <summary>
        /// Supply the icon and the localized queue action for each open command.
        /// </summary>
        private void BuildShellOpenMenu()
        {
            var lang = AppContext.AppLang;

            DescriptiveMenuItem.Configure(
                OpenFileMenuItem,
                FluentIcons.File,
                lang.ShellOpenFileTitle,
                lang.ShellOpenFileDescription);

            DescriptiveMenuItem.Configure(
                OpenFolderMenuItem,
                FluentIcons.Folder,
                lang.ShellOpenFolderTitle,
                lang.ShellOpenFolderDescription);

            DescriptiveMenuItem.Configure(
                OpenUrlMenuItem,
                FluentIcons.Globe,
                lang.ShellOpenUrlTitle,
                lang.ShellOpenUrlDescription);
            // Kept explicit after the shared builder: the UI tooltip audit reads
            // the shell's code-behind rather than another file's helper body.
            AutomationProperties.SetName(OpenFileMenuItem, lang.ShellOpenFileTitle);
            AutomationProperties.SetName(OpenFolderMenuItem, lang.ShellOpenFolderTitle);
            AutomationProperties.SetName(OpenUrlMenuItem, lang.ShellOpenUrlTitle);
        }

        private void ShellNav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            // The back button's enabled state depends on which section is up.
            UpdateShellBackButton();

            if (args.SelectedItem is not NavigationViewItem { Tag: string key })
            {
                return;
            }

            // Selecting a section from the sidebar while a video is playing goes to that
            // section, with playback still running behind it.
            //
            // This used to swallow the click: the playing page "absorbs navigation" and
            // the highlight was put back. Reported as two symptoms from one cause -
            // "switch to another section and nothing happens", and a black window when
            // the click landed with the library already withdrawn. A navigation control
            // that does nothing is not a defence of the section behind it.
            //
            // Leaving the picture means withdrawing to the library first, so the section
            // the user asked for is the one that paints.
            // Only when the picture is the thing on screen. ShellPage.Playing means
            // "playback running AND the library withdrawn"; LibraryWhilePlaying means the
            // library is already up, and toggling there would put the picture back - which
            // is the black window, arrived at from the other side.
            if (ActivePlayer is { ShellPageState: ShellPage.Playing })
            {
                ActivePlayer?.ShowLibraryFromShell();
            }

            foreach (var section in ShellSections)
            {
                if (string.Equals(section.Key, key, StringComparison.Ordinal))
                {
                    // The content area is inside the player page, so a section
                    // change is a message to that page rather than a navigation
                    // of ShellFrame. Navigating the frame would unmount the
                    // video panel, which is bound to libmpv once. The page maps
                    // the key to its own heading - the pane's label and the
                    // page's title are separate strings.
                    _lastNavKey = key;
                    ActivePlayer?.ShowLibrarySection(key);
                    return;
                }
            }
        }

        /// <summary>
        /// Puts the navigation highlight back on the section that is actually
        /// showing.
        ///
        /// Re-selecting raises SelectionChanged again, so the re-entry is
        /// guarded; without the guard the handler would see an absorbed click,
        /// snap the selection back, and be called again by its own snap.
        /// </summary>
        private void RestoreNavSelection()
        {
            if (_restoringNavSelection)
            {
                return;
            }

            foreach (var item in ShellNav.MenuItems)
            {
                if (item is NavigationViewItem { Tag: string tag } &&
                    string.Equals(tag, _lastNavKey, StringComparison.Ordinal))
                {
                    _restoringNavSelection = true;
                    try
                    {
                        ShellNav.SelectedItem = item;
                    }
                    finally
                    {
                        _restoringNavSelection = false;
                    }

                    return;
                }
            }
        }

        /// <summary>
        /// The title row's own hamburger. The framework's PaneToggleButton lives
        /// inside the pane root, which is the row BELOW the title bar, so it
        /// could never sit beside the back arrow; this one is in the title row
        /// and simply flips the pane. Setting IsPaneOpen is the same state the
        /// framework's button writes, so PaneOpened/PaneClosed still run and
        /// UpdateShellPaneChrome still re-measures the rail.
        /// </summary>
        private void ShellPaneToggleButton_Click(object sender, RoutedEventArgs e)
        {
            // What is ON SCREEN, not what IsPaneOpen says. In Minimal the framework resets
            // IsPaneOpen to false one frame after opening its overlay, so the property reads
            // "closed" while a pane is visible, and flipping it would re-open instead of close.
            var openNow = ShellNav.DisplayMode == NavigationViewDisplayMode.Minimal
                ? _paneOpenedByToggle || ShellNav.IsPaneOpen
                : ShellNav.IsPaneOpen;

            var opening = !openNow;

            // Set BEFORE IsPaneOpen flips, because that assignment raises PaneOpening
            // synchronously and ApplyPaneWidth runs from there.
            //
            // Only ever SET here, never cleared. Clearing it on the click is what kept the bug
            // alive: closing means opening==false, so the flag went false one line before the
            // framework raised PaneClosing, MeasurePaneWidth() answered 0 for a pane still fully
            // on screen, and the collapse began from 0. It is cleared when a collapse LANDS, in
            // StartPaneWidthAnimation, by which point nothing is floating.
            if (opening)
            {
                _paneOpenedByToggle = true;
            }

            ShellNav.IsPaneOpen = opening;

            UpdateShellPaneChrome();
        }

        private void ShellSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            OpenSettingWindow();
        }

        private void MainWindow_LanguageChanged()
        {
            DispatcherQueue.RunAsync(() =>
            {
                BuildShellNavigation();
            });
        }

        // ------------------------------------------------- page subscription

        /// <summary>
        /// The page the shell is currently subscribed to. Held so the
        /// subscription can be taken back off: the frame outlives the page it
        /// hosts, and a handler left on a page that is gone keeps it alive.
        /// </summary>
        private MpvPlayerPage? _watchedPlayer;

        /// <summary>
        /// The section the navigation pane's highlight belongs on. Kept here
        /// rather than read back off the selected item, because the playing
        /// page absorbs clicks: while it is up the pane may briefly show a
        /// selection that was never applied, and this is the value the snap-
        /// back has to aim at.
        /// </summary>
        private string _lastNavKey = "home";

        /// <summary>Guards the snap-back against the SelectionChanged it raises.</summary>
        private bool _restoringNavSelection;

        /// <summary>
        /// True while the page is the playing one. The library's chrome - the
        /// pane, the open-file button - stays down in that state.
        /// </summary>
        private bool _pageIsPlaying;

        /// <summary>
        /// True while Home's own empty state is up.
        ///
        /// Assigned but never read. It used to gate the shell's open-file button, because
        /// Home's empty state carries an open button of its own and the shell's must not
        /// appear beside it. Since 1b49ab9 that button is collapsed unconditionally, so
        /// nothing consults this flag: `ActivePlayer_EmptyStateVisibleChanged` writes it
        /// and the only other reference in the tree is this declaration.
        ///
        /// Not deleted here because deleting it means also deleting that handler and its
        /// `EmptyStateVisibleChanged` subscription, which is a behaviour-adjacent edit this
        /// note is not entitled to make. Recorded instead.
        /// </summary>
        private bool _homeEmpty;

        /// <summary>The player page's current section, as a LibrarySection* key.</summary>
        private string _activeSection = MpvPlayerPage.LibrarySectionHome;

        /// <summary>True while fullwindow mode has the chrome put away.</summary>
        private bool _fullWindow;

        private void ShellFrame_Navigated(object sender, NavigationEventArgs e)
        {
            AttachActivePage();
        }

        private void AttachActivePage()
        {
            if (_watchedPlayer is not null)
            {
                _watchedPlayer.ShellStateChanged -= ActivePlayer_ShellStateChanged;
                _watchedPlayer.EmptyStateVisibleChanged -= ActivePlayer_EmptyStateVisibleChanged;
                _watchedPlayer = null;
            }

            if (ActivePlayer is { } page)
            {
                _watchedPlayer = page;
                page.ShellStateChanged += ActivePlayer_ShellStateChanged;
                page.EmptyStateVisibleChanged += ActivePlayer_EmptyStateVisibleChanged;
                page.LibrarySectionChanged += ActivePlayer_LibrarySectionChanged;

                // The page may already be showing the library by the time the
                // shell gets here, so both the button and the chrome are set
                // from the page's current state rather than waiting for the
                // next change - a page navigated to while already playing would
                // otherwise keep the pane up until something else moved.
                _activeSection = page.CurrentLibrarySection;

                UpdateShellBackButton();
                ApplyShellPageChrome(page.ShellPageState);
            }
        }

        /// <summary>
        /// The shell's back button, styled after the official player's title
        /// bar arrow. What "back" means follows the page's state (ShellPage):
        /// on the playing page it withdraws to the library with the video still
        /// running, once the library is up it returns to the video, and
        /// otherwise it opens Home, dimming when Home is already showing.
        ///
        /// The playing state is enabled on purpose. The player page's own
        /// withdraw button used to be its only way out, which left the title
        /// bar's key dimmed on the one surface where "back to home" is the
        /// obvious thing to want; the key is now the player's back affordance
        /// too, and the overlay button is gone.
        /// </summary>
        /// <summary>
        /// Marks the title row's empty span as the window's drag region.
        ///
        /// <para><b>What is deliberately NOT included: the caption buttons' strip.</b> The
        /// system still draws minimise / maximise / close at the top right, and a drag
        /// rectangle that reached under them would eat the clicks meant for them - which is
        /// worse than an un-draggable window because it breaks close.</para>
        ///
        /// <para>The right edge is therefore the window's width less the system's own
        /// reserve, computed from the AppWindow rather than from the XAML row: the row's
        /// width in DIPs is not the same number as the caption strip in physical pixels
        /// once scaling is in play, and mixing the two produced a rectangle that stopped
        /// short of the buttons on a 175% display.</para>
        ///
        /// <para>The height is the title row's own, so a drag does not start from the
        /// library's cards.</para>
        /// </summary>
        private void ApplyTitleBarDragRegion()
        {
            try
            {
                var scale = ShellTitleBar.XamlRoot?.RasterizationScale ?? 1.0;

                var width = AppWindow.Size.Width;

                var height = (int)Math.Round(
                    (ShellTitleBarRowHeightForDrag() ) * scale);

                if (width <= 0 || height <= 0)
                {
                    return;
                }

                // The caption strip is the system's; leave it alone. Its width is not
                // published, so it is taken from the non-client area the window reports -
                // and floored at a button's worth so a failed read cannot produce a drag
                // region over the buttons.
                var usable = Math.Max(0, width - CaptionButtonsReserve(scale));

                if (usable <= 0)
                {
                    return;
                }

                AppWindow.TitleBar.SetDragRectangles(
                    [new Windows.Graphics.RectInt32(0, 0, usable, height)]);
            }
            catch
            {
                // A drag region is chrome, not function: a failure here must not take the
                // window down on startup. The window can still be moved by its taskbar
                // entry and by Alt+Space.
            }
        }

        /// <summary>The title row's height in DIP, for the drag rectangle.</summary>
        private double ShellTitleBarRowHeightForDrag() =>
            TitleBarRow.ActualHeight > 0 ? TitleBarRow.ActualHeight : 48;

        /// <summary>
        /// The physical width the system's caption buttons occupy.
        ///
        /// <para>Falls back to a generous fixed reserve rather than to zero: too wide only
        /// shortens the draggable span, while too narrow puts a drag rectangle over the
        /// close button.</para>
        /// </summary>
        private int CaptionButtonsReserve(double scale)
        {
            const double fallbackDip = 138;

            try
            {
                var left = AppWindow.TitleBar.LeftInset;
                var right = AppWindow.TitleBar.RightInset;

                if (right > 0)
                {
                    return right;
                }
            }
            catch
            {
                // Fall through to the fixed reserve.
            }

            return (int)Math.Round(fallbackDip * scale);
        }

        private void UpdateShellBackButton()
        {
            var state = ActivePlayer?.ShellPageState ?? ShellPage.Library;

            // The key is ALWAYS enabled, and that is a deliberate change from
            // the state-dependent enable it used to have.
            //
            // It used to dim on Home ("a key that did nothing would read as
            // broken"). What that actually produced was a greyed key sitting in
            // a cluster of live ones, with the disabled chrome's own bottom
            // border showing under it - so the one key in the title row that
            // never moves or changes size still managed to look like a
            // different, broken control. Nothing about a Back arrow at the top
            // of a window wants that: the official player's arrow keeps its
            // full-weight glyph and simply has nowhere to go.
            //
            // So it stays enabled and same-sized, and ShellBackButton_Click
            // decides whether there is a destination. A click with nowhere to
            // go is a no-op rather than something the user can see.
            ShellBackButton.IsEnabled = true;

            // The playing state reads "Back to home" like the library does: the
            // library IS home while something plays. Only the return leg needs
            // its own word, because the button points both ways there.
            var label = state switch
            {
                ShellPage.LibraryWhilePlaying => AppContext.AppLang.ShellBackToPlaying,
                _ => AppContext.AppLang.ShellBackToLibrary,
            };

            ToolTipService.SetToolTip(ShellBackButton, label);
            AutomationProperties.SetName(ShellBackButton, label);
        }

        /// <summary>True when the back key has somewhere to go from here.</summary>
        private bool ShellCanGoBack()
        {
            var state = ActivePlayer?.ShellPageState ?? ShellPage.Library;
            if (state is ShellPage.Playing or ShellPage.LibraryWhilePlaying)
            {
                return true;
            }

            return !string.Equals(
                (ShellNav.SelectedItem as NavigationViewItem)?.Tag as string,
                "home",
                StringComparison.Ordinal);
        }

        /// <summary>
        /// The library's empty state owns the open affordance while it is up, so
        /// the shell's button steps aside. See the note in ApplyEmptyStateContent.
        /// </summary>
        private void ActivePlayer_LibrarySectionChanged(string section)
        {
            _activeSection = section;

            UpdateShellOpenFileButton();
        }

        private void ActivePlayer_EmptyStateVisibleChanged(bool empty)
        {
            _homeEmpty = empty;

            UpdateShellOpenFileButton();
        }

        /// <summary>
        /// Collapses the shell's open-file button. Not a decision, and not the only writer.
        ///
        /// This used to be described as "the one place the shell's open-file button is
        /// shown or hidden", deciding by
        ///
        ///     Home AND not playing AND not full-window AND Home is not empty
        ///
        /// That description stopped being true at 1b49ab9 (2026-10-26) and is kept here
        /// only to record what was replaced. What the method does NOW is one unconditional
        /// assignment, because Home's affordance moved into the library's own heading slot
        /// -- the same control the other sections use -- so this button has nowhere left
        /// to be. Its three callers (section change, empty-state change, chrome apply)
        /// still call it, and the calls are now no-ops that keep the state consistent if a
        /// later change gives the button a condition again.
        ///
        /// **It is not the only thing that writes this button's Visibility.**
        /// `ChangeFullWindow(bool)` writes it twice: it collapses it on entering
        /// full-window, and sets it to Visible-or-Collapsed on leaving, so a window that
        /// leaves full-window while browsing puts this button back. Those two lines
        /// predate 1b49ab9 (blame: 0b17cc0) and were not updated by it.
        ///
        /// So the claim "no longer appears anywhere" below is true on the paths that call
        /// this method, and not true after a full-window round trip. That is a leftover,
        /// not a missing feature: Home's open command moved to the library's own heading
        /// slot (`VideoAddFolderButton`, relabelled `LibraryOpenFile`), which the
        /// verification run of 2026-10-26 read from the automation tree as the name
        /// "打开文件" on Home. Whether to clear the leftover is a behaviour question,
        /// logged rather than changed here.
        /// </summary>
        private void UpdateShellOpenFileButton()
        {
            // Collapsed unconditionally.
            //
            // Reported: "首页 打开文件 按钮位置太靠上，应与音乐库 添加文件夹 按钮处于相同位置".
            // This button lives on its own band above the whole library (Grid.Row="0" of the
            // content area), which measured 75 px higher than the heading row every other
            // section uses:
            //
            //     home    heading top=479   this button top=404   <- 75 px above
            //     music   heading top=407   Add folder top=445   <- on the heading row
            //
            // Home's affordance is now the library's own heading slot -- the same control
            // the other two sections use -- so it lands on the same row by construction
            // instead of by a second set of coordinates that has to be kept in step.
            // Leaving this one visible would restore the two-open-buttons duplicate this
            // app already removed once.
            //
            // Caveat, measured from the code and NOT from the window: this is the state on
            // the paths that call this method. `ChangeFullWindow` also writes the same
            // property (see the summary above) and can make it Visible again. The
            // verification run of 2026-10-26 saw no `ShellOpenFileButton` in the automation
            // tree on a normal launch, which is consistent with this line -- it did not
            // exercise a full-window round trip, so it does not settle the other path.
            ShellOpenFileButton.Visibility = Visibility.Collapsed;
        }

        /// <summary>
        /// The page changed which of the three things it is showing.
        ///
        /// <para>The peek is re-asked here and not only from the two back-button paths,
        /// because the bar's two halves are switched by that one answer. Opening a second
        /// item from the library while something was already playing leaves the shell in
        /// LibraryWhilePlaying right up until the new file starts - so the peek was up,
        /// correctly - and then the page goes to Playing without the bar being asked again.
        /// The buttons stayed hidden behind a peek that only the pointer could put away:
        /// reported as the whole control group never coming back.</para>
        /// </summary>
        private void ActivePlayer_ShellStateChanged(ShellPage state)
        {
            UpdateShellBackButton();
            ApplyShellPageChrome(state);
            UpdateNowPlayingPeek();
        }

        /// <summary>
        /// Puts the shell's browsing chrome away while the video is the page.
        ///
        /// The playing page is the whole window: video, the title row's two
        /// keys, the status bar. Everything else on this window belongs to
        /// browsing - the navigation pane, the tab strip, the open-file button -
        /// and leaving any of it up is what produced the report that a video
        /// plays with the library's furniture still around it, and the one where
        /// the open-file button drew on top of a tab.
        ///
        /// IsPaneVisible rather than Visibility: collapsing the NavigationView
        /// would collapse the frame inside it, and the frame holds the video.
        /// The back key, the title and the status bar stay - they are how you
        /// get out and what you control it with.
        /// </summary>
        private void ApplyShellPageChrome(ShellPage state)
        {
            var playing = state == ShellPage.Playing;

            // _fullWindow is checked here as well as in ChangeFullWindow: the
            // two writers own different halves of the same two elements, and a
            // track ending while full-window was up used to bring the pane back
            // on top of a window that asked for no chrome at all.
            ShellNav.IsPaneVisible = !playing && !_fullWindow;

            _pageIsPlaying = playing;

            // The title row answers to the page as well: see ApplyShellTitle.
            ApplyShellTitle();

            UpdateShellOpenFileButton();
            UpdateShellPaneChrome();

            // The bar keeps its own row and its opaque surface in this state,
            // which is what the official player's windowed playback looks like:
            // measured off its own window, the top and bottom bars are opaque
            // #1A1A1A and never fade. The transparent shape is the full-window /
            // fullscreen one, where the bar floats over the picture with its
            // gradient and auto-hides - PlayerControl.SetOverlayMode, driven by
            // HandleFullWindowRequest. So both modes exist; which one you get is
            // decided by the window's shape, not by a second setting.
            PlayerBar.RefreshAdaptiveState();
        }

        /// <summary>
        /// Hands the status bar what it needs to say what is playing.
        ///
        /// <para><b>Browsing is the switch.</b> While the user is on the playing page the
        /// bar keeps its transport buttons - they are the controls for what they are
        /// looking at. Once they leave it, the bar shows a thumbnail and a title instead, and
        /// the buttons move into the "..." overflow through the existing adaptive rule.</para>
        ///
        /// <para>Called from every place that already knew "playback state changed", which is
        /// the same set of places the old floating card refreshed from.</para>
        /// </summary>
        private void UpdateNowPlayingPeek()
        {
            var page = ActivePlayer;

            if (page is null)
            {
                PlayerBar.UpdatePlayingPeek(
                    null,
                    browsing: false,
                    isMusic: false,
                    fallbackTitle: null,
                    artwork: null);

                return;
            }

            var state = page.ShellPageState;

            var browsing = state == ShellPage.LibraryWhilePlaying;

            var playing = page.CurrentPlayingEntry;

            var isMusic = page.CurrentMediaIsAudio;

            var artwork = playing is null ? null : page.ResolveArtwork(playing);

            // A directly opened song has no library entry to resolve a thumbnail
            // from, but the music page already decoded its embedded cover. Prefer
            // that live picture so Home is not left showing a fallback glyph beside
            // a track whose sleeve is visibly loaded behind it.
            if (isMusic)
            {
                artwork = page.CurrentArtwork ?? artwork;
            }

            // The page resolves the picture, not the bar: the cover cache lives there.
            PlayerBar.UpdatePlayingPeek(
                playing,
                browsing,
                isMusic,
                page.CurrentMediaTitle,
                artwork);
            page.UpdatePeekVideoTarget(browsing && !isMusic);
        }


        /// <summary>The card was pressed: back to what is playing.</summary>
        private void NowPlayingPeek_Click(object sender, RoutedEventArgs e)
        {
            var page = ActivePlayer;

            if (page is null)
            {
                return;
            }

            page.ShowPlayingFromShell();

            UpdateShellBackButton();


            UpdateNowPlayingPeek();
        }

        /// <summary>
        /// The back key: one stack, innermost first.
        ///
        /// <para><b>This method must ask the PAGE first.</b> The page is the only thing
        /// that knows an album is open over an artist over a wall over a section. An
        /// earlier version of this handler grew its own two-case ladder (video folder,
        /// then Home) and never called the page at all - so pressing back on an artist
        /// jumped to Home, the section restored the artist page that had never been
        /// closed, and the key looked dead.</para>
        ///
        /// <para>The order, and why: playing is the outermost place the user can be, so
        /// leaving it is the first thing back should do; then the page's own stack; then
        /// the section; then Home, where there is nowhere left and the key does nothing.
        /// Every step reports whether it moved.</para>
        /// </summary>
        private void ShellBackButton_Click(object sender, RoutedEventArgs e)
        {
            if (ActivePlayer is not { } page)
            {
                return;
            }

            // 1. Playing is a place of its own. Back leaves it for the library that was
            //    playing - not for Home, and not for wherever the dock was last left.
            if (page.ShellPageState == ShellPage.Playing)
            {
                page.ShowLibraryFromShell();

                UpdateShellBackButton();

                UpdateNowPlayingPeek();

                return;
            }

            // 2-4. An album, an artist, a video folder: the page's own stack, innermost
            //      first. This is the call the old handler was missing.
            if (page.TryGoBackFromShell())
            {
                UpdateShellBackButton();

                UpdateNowPlayingPeek();

                return;
            }

            // 5. A section is one level above everything the page holds.
            if (ShellCanGoBack())
            {
                foreach (var item in ShellNav.MenuItems)
                {
                    if (item is NavigationViewItem { Tag: "home" })
                    {
                        ShellNav.SelectedItem = item;
                        return;
                    }
                }
            }

            // 6. Home: nowhere to go. The key stays enabled and does nothing, which is
            //    the documented rule (see UpdateShellBackButton).
        }

        /// <summary>
        /// The shell's player control bar. <see cref="MpvPlayerPage"/> reaches
        /// it through this rather than owning its own, so the bar survives
        /// whatever the content area is showing.
        /// </summary>
        public PlayerControl PlayerBar => ShellPlayerBar;

        public async void Open()
        {
            AppContext.AppLogger.Debug("MainWindow.Open enter");
            IReadOnlyList<FileItem>? fileItems = null;
            try
            {
                var activatedArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
                fileItems = await ActivationService.Instance.ParseFileItemsAsync(activatedArgs);
                AppContext.AppLogger.Debug($"MainWindow.Open parsed {fileItems?.Count ?? 0} item(s)");
                // Inside the try: async void — a Navigate throw here would be
                // an unhandled exception and take the app down at launch.
                ShellFrame.Navigate(typeof(MpvPlayerPage), fileItems);
            }
            catch (System.Exception ex)
            {
                // A page that throws in its own constructor shows up here and
                // NOWHERE ELSE: Frame.Navigate catches it, the window stays up
                // with an empty frame, and the app looks like it launched with a
                // blank content area. That is exactly how a bad StaticResource in
                // MpvPlayerPage.xaml (a Double handed to ColumnDefinition.Width)
                // presented itself - no crash, no dialog, no log line.
                AppContext.AppLogger.Error(ex, "MainWindow.Open failed to navigate to MpvPlayerPage");
            }
        }

        public async void Refresh(AppActivationArguments activatedArgs)
        {
            AppContext.AppLogger.Debug($"MainWindow.Refresh enter, kind={activatedArgs.Kind}");
            try
            {
                var fileItems = await ActivationService.Instance.ParseFileItemsAsync(activatedArgs, includeProcessArgv: false);
                if (fileItems?.Count > 0)
                {
                    DispatcherQueue.RunAsync(() =>
                    {
                        if (ShellFrame?.Content is IParameterRefreshSupportView view)
                        {
                            view.OnRefresh(fileItems);
                        }
                    });
                }
            }
            catch (System.Exception ex)
            {
                AppContext.AppLogger.Error(ex);
            }
        }

        /// <summary>Rebuilds the player page's menu bar (after menu definition or language changes).</summary>
        public void RebuildPlayerMenuBar()
        {
            if (ShellFrame?.Content is MpvPlayerPage page)
            {
                page.RebuildMenuBar();
            }
        }

        /// <summary>
        /// Full window: the shell chrome gets out of the way so the video has
        /// the whole client area, and the player bar floats over the video
        /// instead of sitting in its own row beneath it.
        ///
        /// This is the shell's half of a state the page also reacts to - the
        /// page collapses its own menu row - so that between them the window
        /// shows nothing but video and the bar.
        ///
        /// The pane is hidden with IsPaneVisible, never with Visibility.
        /// Collapsing the NavigationView would collapse the frame inside it,
        /// which is the video.
        /// </summary>
        /// <summary>
        /// True when the shell's chrome is fully replaced by the video, so a window that
        /// hides its own rows cannot be left with a page that has nothing to show.
        ///
        /// Read by <c>MpvPlayerPage.HandleFullWindowRequest</c> BEFORE it flips its own visual
        /// state. That ordering is the point: flipping after the shell has refused left the
        /// page in `FullWindow` while the shell stayed windowed -- measured, the title row and
        /// bar row remained, the library filled the rest, and the control bar was gone from
        /// the tree (53 elements -> 31, no ProgressSlider).
        /// </summary>
        internal bool CanEnterFullWindow => _pageIsPlaying;

        public void ChangeFullWindow(bool full)
        {
            _fullWindow = full;

            // **Full window is a PLAYER state, so it cannot be entered from the library.**
            //
            // Measured defect this fixes. `FullWindowButton` lives on the shell bar, which is
            // mounted across pages, and it was enabled while the library was up. Clicking it
            // with nothing loaded took the window to full window, which:
            //
            //   * collapses TitleBarRow and ShellBarRow to 0 and moves the bar into row 1;
            //   * sets ShellNav.IsPaneVisible = false;
            //   * leaves the LIBRARY page as the content of ShellFrame, because
            //     HandleFullWindowRequest only switches the PAGE's visual state -- and with
            //     nothing playing there is no video page behind the library.
            //
            // Result, measured four ways: the reachable tree fell 52 ids -> 15, every
            // control-bar id vanished, the screenshot showed the library with no bar at all,
            // and NO route back existed -- ShellBackButton invoked without effect, and
            // `ShellNav_home`, `FullWindowButton`, `ShellSettingsButton` and
            // `ShellOpenFileButton` were all gone from the tree, so the window was stuck
            // until the process was killed.
            //
            // The bar is mounted for playback, so the state that hides the window's chrome
            // has to be the state that also replaces the page with the video.
            if (full && !CanEnterFullWindow)
            {
                return;
            }

            if (full)
            {
                TitleBarRow.Height = new GridLength(0);
                ShellBarRow.Height = new GridLength(0);
                Grid.SetRow(ShellPlayerBarSurface, 1);

                // **Cover the navigation pane, do not share a cell with it.**
                //
                // `Body` has three ROW definitions and no COLUMN definitions, so
                // `ShellNav` (Grid.Row=1) and `ShellPlayerBarSurface` both live in the single
                // implicit column. Two children of one Grid cell are stacked, and a
                // NavigationView with a visible pane covers the cell's full width -- so
                // moving the bar into row 1 without this put it UNDER the pane: measured,
                // the whole bar vanished from the tree (53 elements / 52 automation ids ->
                // 15 / 15, every control-bar id gone) and nothing was clickable, including
                // FullWindowButton itself, so the state could not be left through the UI.
                //
                // Hiding the pane and floating the bar above it is what this method already
                // intended: it collapses `ShellBarSolid` because "the bar floats over the
                // picture", which only makes sense if the bar is on top.
                //
                // Z-order is raised on the surface rather than lowered on ShellNav, because
                // ShellNav still owns the video page's host and must keep laying out.
                Canvas.SetZIndex(ShellPlayerBarSurface, 10);

                ShellNav.IsPaneVisible = false;
                ShellOpenFileButton.Visibility = Visibility.Collapsed;
                UpdateShellPaneChrome();

                // No surface of its own while it floats over the video: the
                // bar's gradient is what separates it from the picture. Both
                // surfaces are hidden rather than their brushes nulled, because
                // a null brush still leaves the element hit-testable, and these
                // span the whole video area in this row.
                SetShellBarSurfacesVisible(false);
            }
            else
            {
                // Restored from the same tokens the markup uses, not from Auto:
                // going back to Auto here would reintroduce the first-frame
                // height change every time full window is left.
                TitleBarRow.Height = MpvShellTitleRowLength;
                ShellBarRow.Height = MpvShellBarRowLength;
                Grid.SetRow(ShellPlayerBarSurface, 2);
                Canvas.SetZIndex(ShellPlayerBarSurface, 0);

                // Restoring the windowed shape does not mean restoring the
                // pane: leaving full-window while a video is the page lands back
                // on the playing page, which has no browsing chrome at all.
                ShellNav.IsPaneVisible = !_pageIsPlaying;
                UpdateShellPaneChrome();
                ShellOpenFileButton.Visibility = _pageIsPlaying ? Visibility.Collapsed : Visibility.Visible;

                SetShellBarSurfacesVisible(true);
            }
        }

        /// <summary>
        /// Whether the status bar paints a surface at all. Full window hides it,
        /// because there the bar floats over the picture and its own gradient is
        /// the only thing separating it from the video.
        ///
        /// One of the bar's TWO conditions. The other is whether a backdrop is in
        /// play, and that one is decided in MainWindow_Style.ApplyShellBackdropVeil.
        /// Both live in that method so there is one writer per Visibility: this
        /// only records the condition and asks it to run again, otherwise entering
        /// full window with a backdrop would show the veil the backdrop set chose
        /// and leaving it would hide both.
        /// </summary>
        private void SetShellBarSurfacesVisible(bool visible)
        {
            _shellBarSurfacesAllowed = visible;
            ApplyShellBarSurfaces();
        }

        /// <summary>
        /// The full-window half of the bar's surface condition; see
        /// <see cref="SetShellBarSurfacesVisible"/>. True outside full window.
        /// </summary>
        private bool _shellBarSurfacesAllowed = true;

        private string _lastMediaTitle = PackageHelper.AppName;

        public void UpdateTitle(string title)
        {
            if (!string.IsNullOrEmpty(title))
            {
                _lastMediaTitle = title;
            }

            ApplyShellTitle();
        }

        /// <summary>
        /// Writes the title row's single line from the page state plus the remembered name.
        ///
        /// <para>The title row names the WINDOW while the shell is browsing and names the
        /// MEDIA only while the video is the page. Media info arrives while the library is
        /// still up - it has to, that is how the peek learns what is playing - so writing it
        /// straight through renamed the home page's own title row after every video that had
        /// ever played. Only <see cref="ShellPage.Playing"/> shows the name now; a library
        /// raised over live playback goes back to the window's name, which is what that
        /// state is: the library, with something still running behind it.</para>
        ///
        /// <para>The name is kept either way, in <see cref="_lastMediaTitle"/>, so leaving
        /// the library for the picture costs nothing - no second request, no stale line.</para>
        /// </summary>
        private void ApplyShellTitle()
        {
            var custom = AppContext.AppSetting.WindowTitle;
            var effective = !string.IsNullOrWhiteSpace(custom)
                ? custom
                : _pageIsPlaying ? _lastMediaTitle : PackageHelper.AppName;
            ShellTitleText.Text = effective;
            AppWindow.Title = effective;
        }

        private SettingsWindow? _settingsWindow;
        public void OpenSettingWindow(bool showPlaybackDefaults = false, bool showDlss5Detail = false, bool showFilterShaders = false, bool showMusicSettings = false)
        {
            if (null == _settingsWindow)
            {
                _settingsWindow = new SettingsWindow();
                _settingsWindow.Closed += SettingsWindow_Closed;
            }

            var position = AppWindow.Position;
            var size = AppWindow.Size;
            var rect = new RectInt32(
                (int)(position.X + (size.Width * 0.1)),
                (int)(position.Y + (size.Height * 0.1)),
                (int)(size.Width * 0.8),
                (int)(size.Height * 0.8));
            _settingsWindow?.MoveAndResize(rect);
            if (showPlaybackDefaults)
            {
                _settingsWindow?.ShowPlaybackDefaults();
            }
            else if (showDlss5Detail)
            {
                _settingsWindow?.ShowDlss5Detail();
            }
            else if (showFilterShaders)
            {
                _settingsWindow?.ShowFilterShaders();
            }
            else if (showMusicSettings)
            {
                _settingsWindow?.ShowMusicSettings();
            }
            _settingsWindow?.ShowWindow();
        }

        private void SettingsWindow_Closed(object sender, WindowEventArgs args)
        {
            if (_settingsWindow is not null)
            {
                _settingsWindow.Closed -= SettingsWindow_Closed;
            }
            _settingsWindow = null;
        }

        public void OpenMpvConfigWindow()
        {
            _windowsManager.Open("mpvconf", () => new MpvConfEditorWindow(), this, 0.8, 480, 320);
        }

        public void OpenMediaInfoWindow(string? path)
        {
            _windowsManager.Open("mediainfo_" + HashUtil.ComputeMd5(path ?? string.Empty), () => new MediaInfoWindow(path), this, 0.8, 480, 320);
        }

        public void OpenMenuEditorWindow(string filePath, MenuType type)
        {
            _windowsManager.Open("menueditor_" + HashUtil.ComputeMd5(filePath ?? string.Empty), () => new MenuEditorWindow(filePath ?? string.Empty, type), this, 0.8, 720, 480);
        }

        /// <summary>
        /// Opens the scene editor on one scene.
        ///
        /// <para>Dedupe key is the scene, not the file path: the scene editor has
        /// no path (it edits one section of a shared file), and two windows on
        /// the same scene would both hold unsaved trees. Picking another scene
        /// inside the window moves it, so a path-shaped key would be wrong
        /// anyway.</para>
        /// </summary>
        public void OpenSceneMenuEditorWindow(SceneKind scene)
        {
            _windowsManager.Open("menusceneeditor_" + SceneKindNames.ToWire(scene),
                () => new MenuEditorWindow(MenuEditorParam.ForScene(scene)), this, 0.8, 720, 480);
        }

        private void Window_Closed(object sender, WindowEventArgs args)
        {
            AppContext.SettingChanged -= MainWindow_SettingChanged;
            AppContext.LanguageChanged -= MainWindow_LanguageChanged;
            _settingsWindow?.CloseForShutdown(_systemShutdownRequested);
            CleanupStyle();
            AppContext.AppSetting.Flush();
        }
    }
}
