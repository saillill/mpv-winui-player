using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using mpv_winui.Domains.Playlist;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        /// <summary>
        /// The one create/rename form. Q32 asks for an anchored light flyout with
        /// keyboard entry, inline validation, duplicate feedback and focus return;
        /// the bulk "add to a new list" entry points use this same form rather
        /// than falling back to a modal dialog.
        ///
        /// <para>For a new list, <paramref name="initialPaths"/> becomes its first
        /// entries. When <paramref name="original"/> is null a non-colliding default
        /// name is prefilled and selected; when it is present the form renames that
        /// existing list and leaves its entries in place.</para>
        /// </summary>
        private void ShowPlaylistForm(
            FrameworkElement anchor,
            string? original = null,
            IReadOnlyList<string>? initialPaths = null,
            Action<string>? onSaved = null)
        {
            var lang = AppContext.AppLang;
            var lists = _playlistStore.List();
            var existingNames = lists.Select(list => list.Name).ToArray();
            var isCreate = original is null;
            var prefilled = isCreate
                ? PlaylistNamePolicy.NextAvailableName(lang.ListNewName, existingNames)
                : original!;

            var input = new TextBox
            {
                Text = prefilled,
                PlaceholderText = lang.PlaylistNamePlaceholder,
                MaxLength = 240,
            };

            var error = new TextBlock
            {
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
                Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
            };

            var submit = new Button
            {
                Content = isCreate ? lang.ListCreateAction : lang.PlaylistRename,
                Style = (Style)Application.Current.Resources["AccentButtonStyle"],
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            var cancel = new Button
            {
                Content = lang.Cancel,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };

            AutomationProperties.SetName(input, lang.PlaylistNamePlaceholder);
            AutomationProperties.SetAutomationId(input, "PlaylistNameInput");
            AutomationProperties.SetAutomationId(submit, "PlaylistSubmit");
            AutomationProperties.SetAutomationId(cancel, "PlaylistCancel");
            AutomationProperties.SetAutomationId(error, "PlaylistNameProblem");

            var buttons = new Grid { ColumnSpacing = 8 };
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            buttons.Children.Add(submit);
            Grid.SetColumn(cancel, 1);
            buttons.Children.Add(cancel);

            var body = new StackPanel { Width = 280, Spacing = 12 };
            body.Children.Add(input);
            body.Children.Add(error);
            body.Children.Add(buttons);

            var flyout = new Flyout
            {
                Content = body,
                Placement = FlyoutPlacementMode.Bottom,
                ShouldConstrainToRootBounds = true,
            };

            bool ValidateName(IReadOnlyList<string> names)
            {
                var issue = PlaylistNamePolicy.Classify(input.Text, original, names);
                var reason = issue switch
                {
                    PlaylistNameIssue.Missing => lang.ListNameMissing,
                    PlaylistNameIssue.Illegal => lang.ListNameIllegal,
                    PlaylistNameIssue.Taken => lang.PlaylistNameTaken,
                    _ => null,
                };

                error.Text = reason ?? string.Empty;
                error.Visibility = reason is null ? Visibility.Collapsed : Visibility.Visible;
                submit.IsEnabled = reason is null;
                AutomationProperties.SetHelpText(input, reason ?? string.Empty);
                return submit.IsEnabled;
            }

            string? saved = null;

            void ShowWriteFailure()
            {
                error.Text = lang.ListWriteFailed;
                error.Visibility = Visibility.Visible;
                AutomationProperties.SetHelpText(input, error.Text);
                input.Focus(FocusState.Programmatic);
                input.SelectAll();
            }

            void Commit()
            {
                if (saved is not null)
                {
                    return;
                }

                // Re-read on submit: another window can create a list while this
                // flyout is open, and a duplicate must never silently merge.
                var currentNames = _playlistStore.List().Select(list => list.Name).ToArray();
                if (!ValidateName(currentNames))
                {
                    return;
                }

                var typed = input.Text;
                if (isCreate)
                {
                    _playlistStore.Create(typed, initialPaths ?? Array.Empty<string>());
                }
                else
                {
                    if (!string.Equals(typed, original, StringComparison.Ordinal))
                    {
                        _playlistStore.Rename(original!, typed);
                    }
                }

                // The store logs and returns instead of throwing on a failed write,
                // so a successful round trip through the folder is the proof that
                // the form may close and the caller may use the new name.
                if (!_playlistStore.List().Any(list => string.Equals(list.Name, typed, StringComparison.Ordinal)))
                {
                    ShowWriteFailure();
                    return;
                }

                saved = typed;
                flyout.Hide();
            }

            input.TextChanged += (_, _) => ValidateName(existingNames);
            input.KeyDown += (_, e) =>
            {
                if (e.Key == Windows.System.VirtualKey.Enter)
                {
                    e.Handled = true;
                    Commit();
                }
                else if (e.Key == Windows.System.VirtualKey.Escape)
                {
                    e.Handled = true;
                    flyout.Hide();
                }
            };
            cancel.Click += (_, _) => flyout.Hide();
            submit.Click += (_, _) => Commit();

            flyout.Opened += (_, _) =>
            {
                input.Focus(FocusState.Programmatic);
                input.SelectAll();
            };
            flyout.Closed += (_, _) =>
            {
                if (saved is not null)
                {
                    if (_librarySection == LibrarySectionPlaylists)
                    {
                        BuildPlaylistRows();
                    }

                    onSaved?.Invoke(saved);

                    if (_librarySection == LibrarySectionPlaylists && _namedPlaylistDetail is null)
                    {
                        FocusPlaylistControl(_playlistRowButtons.GetValueOrDefault(saved));
                    }
                    else if (anchor is Control control && control.IsLoaded)
                    {
                        control.Focus(FocusState.Programmatic);
                    }
                }
                else if (anchor is Control trigger && trigger.IsLoaded)
                {
                    trigger.Focus(FocusState.Programmatic);
                }
            };

            ValidateName(existingNames);
            if (!anchor.IsLoaded || anchor.XamlRoot is null)
            {
                anchor = ContentHost;
            }

            flyout.ShowAt(anchor);
        }
    }
}