using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using mpv_winrt;
using mpv_winui.Domains.Menu.Scene;
using mpv_winui.Infrastructure.Common.Utils;
using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        /// <summary>
        /// The disc sections, rebuilt from live player state each time a menu is
        /// shown so nothing can outlive the disc it describes.
        ///
        /// <para>Blu-ray only, and only while a disc is actually playing: for
        /// anything else this adds nothing, which keeps a Matroska edition
        /// meaning what it always meant.</para>
        ///
        /// <para>There is deliberately no "disc menu" entry. The installed core
        /// does enter HDMV mode for <c>bd://menu</c>, but a title list plus
        /// chapter list is not a disc menu and must not be presented as one; the
        /// entry is enabled only when a disc with an actual on-screen menu has
        /// been shown to be navigable, which no fixture available here does.</para>
        /// </summary>
        private void AddDiscPlaybackItems(IList<MenuFlyoutItemBase> target)
        {
            AddBluRayMenuItems(target);
        }

        /// <summary>
        /// Appends mpv's script-published menu (<c>menu-data</c>) to a target.
        ///
        /// <para>This is the body that used to build the whole player-view
        /// flyout. It now fills one block of it, placed by the <c>mpv-menu</c>
        /// marker in the scene configuration — which is how the request's "keep
        /// the dynamic mpv menu" and "the scene's order is the user's" are both
        /// true instead of one winning.</para>
        ///
        /// <para>The two entry filters are kept exactly as they were: the
        /// script's own hidden/disabled state, and the four duplicated app
        /// commands the script publishes that the app's own entries already
        /// cover.</para>
        /// </summary>
        private void AddMenuDataItems(IList<MenuFlyoutItemBase> target, IReadOnlyList<MpvMenuItem> items)
        {
            bool isSeparatorPre = false;
            foreach (var entry in items)
            {
                if (!CheckMpvMenu(entry))
                {
                    continue;
                }

                if (entry.IsHidden)
                {
                    continue;
                }

                if (entry.Type == "separator")
                {
                    if (!isSeparatorPre)
                    {
                        target.Add(new MenuFlyoutSeparator());
                    }
                    isSeparatorPre = true;
                    continue;
                }
                isSeparatorPre = false;

                if (entry.Type == "submenu" && entry.Items.Count > 0)
                {
                    var subItem = new MenuFlyoutSubItem { Text = entry.Title?.Replace("&", "") ?? string.Empty, IsEnabled = !entry.IsDisabled };
                    AddMenuDataItems(subItem.Items, entry.Items);
                    if (subItem.Items.Count > 0)
                    {
                        target.Add(subItem);
                    }
                }
                else if (!string.IsNullOrEmpty(entry.Command))
                {
                    var cmd = entry.Command;
                    MenuFlyoutItem item;
                    if (entry.IsChecked)
                    {
                        item = new ToggleMenuFlyoutItem { Text = entry.Title?.Replace("&", "") ?? string.Empty, IsEnabled = !entry.IsDisabled, IsChecked = true, };
                    }
                    else
                    {
                        item = new MenuFlyoutItem { Text = entry.Title?.Replace("&", "") ?? string.Empty, IsEnabled = !entry.IsDisabled, };
                    }

                    item.Click += (_, _) => MpvMenuItemClick(cmd);
                    target.Add(item);
                }
            }
        }

        private bool CheckMpvMenu(MpvMenuItem mpvMenuItem)
        {
            //TODO remove&  check cmd ??
            if (mpvMenuItem.Title == "Ope&n" || mpvMenuItem.Title == "&Stop" || mpvMenuItem.Title == "&Quit" || mpvMenuItem.Title == "Quit an&d save position")
            {
                return false;
            }

            return true;
        }

        private void MpvMenuItemClick(string cmd)
        {
            if (_logger.IsDebugEnabled)
            {
                _logger.Debug("mpv menu item click, cmd={}", cmd);
            }

            _mediaPlayer.RunCommandAsync(cmd).FireAndForget(OnException);
        }

        private void PlayerView_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            Windows.Foundation.Point? position =
                args.TryGetPosition(PlayerView, out var point) ? point : null;

            // One menu, built from the scene configuration: the app's own
            // entries and mpv's script-published ones are placed by markers in
            // Menus\menus.scenes.json rather than by this method's call order,
            // so a user can reorder or hide either group.
            ShowSceneMenu(
                SceneKind.PlayerView,
                _playerViewMenu ??= CreatePlayerViewMenu(),
                PlayerView,
                position,
                RegisterPlayerViewSceneActions,
                _ => SceneItemState.Shown);

            args.Handled = true;
        }

        /// <summary>
        /// The player view's flyout. Created once and refilled on each open —
        /// the page had no persistent flyout for this surface before, because
        /// the list was rebuilt from scratch every time; keeping one is what
        /// lets a component switch rebuild the menu it is standing in.
        /// </summary>
        private MenuFlyout? _playerViewMenu;

        private MenuFlyout CreatePlayerViewMenu()
        {
            var flyout = new MenuFlyout();
            flyout.Closed += SceneFlyout_Closed;
            return flyout;
        }
    }
}
