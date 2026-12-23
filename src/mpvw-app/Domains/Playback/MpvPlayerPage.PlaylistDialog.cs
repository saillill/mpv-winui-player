using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Automation;
using System.Collections.Generic;
using mpv_winui.Domains.Playlist;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        private static string? PlaylistNameProblem(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return AppContext.AppLang.ListNameMissing;
            return NamedPlaylistFile.IsValidName(text, out _) && !text.EndsWith('.')
                ? null : AppContext.AppLang.ListNameIllegal;
        }

        // The bulk "add to" workflow has no persistent anchor once its menu closes.
        private async Task<string?> PromptForPlaylistNameAsync(
            string caption,
            string initial,
            Func<string, string?>? extraCheck = null)
        {
            var lang = AppContext.AppLang;

            var input = new TextBox
            {
                Text = initial,
                PlaceholderText = lang.PlaylistNamePlaceholder,
            };

            var problem = new TextBlock
            {
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
                Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
            };

            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(input);
            panel.Children.Add(problem);

            var dialog = new ContentDialog
            {
                Title = caption,
                Content = panel,
                PrimaryButtonText = caption,
                CloseButtonText = lang.Cancel,
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = XamlRoot,
            };

            // Judged on every keystroke so the primary button is never a trap: a
            // dialog that accepts a bad name and then refuses it after closing is
            // strictly worse than one that will not let you press the button.
            void Evaluate()
            {
                var text = input.Text;

                var reason = PlaylistNameProblem(text) ?? extraCheck?.Invoke(text);

                dialog.IsPrimaryButtonEnabled = reason is null;

                problem.Text = reason ?? string.Empty;
                problem.Visibility = reason is null ? Visibility.Collapsed : Visibility.Visible;
            }

            input.TextChanged += (_, _) => Evaluate();

            dialog.IsPrimaryButtonEnabled = false;
            AutomationProperties.SetName(input, lang.PlaylistNamePlaceholder);

            input.Loaded += (_, _) =>
            {
                input.Focus(FocusState.Programmatic);
                input.SelectAll();
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return null;
            }

            return input.Text;
        }

        /// <summary>
        /// The empty state's 「新建播放列表」: a name, then an empty list.
        ///
        /// Separate from the selection bar's path, which also puts the ticked
        /// files in: an empty list is what you make before you have anything to
        /// put in it, and requiring a selection first would make the button
        /// unreachable from the one screen that offers it.
        /// </summary>

        private void ShowPlaylistForm(FrameworkElement anchor, string? original = null)
        {
            var lang = AppContext.AppLang;
            var lists = _playlistStore.List();
            var name = original ?? lang.ListNewName;
            if (original is null)
            {
                for (var i = 2; lists.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)); i++)
                    name = $"{lang.ListNewName} ({i})";
            }

            var input = new TextBox { Text = name, PlaceholderText = lang.PlaylistNamePlaceholder, MaxLength = 240 };
            var error = new TextBlock
            {
                Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
            };
            var submit = new Button
            {
                Content = original is null ? lang.ListCreateAction : lang.PlaylistRename,
                Style = (Style)Application.Current.Resources["AccentButtonStyle"],
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            var cancel = new Button { Content = lang.Cancel, HorizontalAlignment = HorizontalAlignment.Stretch };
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
            var flyout = new Flyout { Content = body, Placement = FlyoutPlacementMode.Bottom };
            bool ValidateName(bool committing = false)
            {
                var reason = PlaylistNameProblem(input.Text);
                // Avoid re-reading every playlist file on every keystroke. Recheck on submit.
                var existing = committing ? _playlistStore.List() : lists;
                if (reason is null && existing.Any(list =>
                    !string.Equals(list.Name, original, StringComparison.Ordinal)
                    && string.Equals(list.Name, input.Text, StringComparison.OrdinalIgnoreCase)))
                    reason = lang.PlaylistNameTaken;
                error.Text = reason ?? string.Empty;
                error.Visibility = reason is null ? Visibility.Collapsed : Visibility.Visible;
                submit.IsEnabled = reason is null;
                return submit.IsEnabled;
            }

            string? saved = null;
            void Commit()
            {
                if (saved is not null || !ValidateName(committing: true)) return;
                var typed = input.Text;
                if (original is null) _playlistStore.Create(typed, []);
                else if (typed != original) _playlistStore.Rename(original, typed);
                if (!_playlistStore.List().Any(x => x.Name == typed))
                {
                    error.Text = lang.ListWriteFailed;
                    error.Visibility = Visibility.Visible;
                    return;
                }
                saved = typed;
                flyout.Hide();
            }

            input.TextChanged += (_, _) => ValidateName();
            input.KeyDown += (_, e) =>
            {
                if (e.Key == Windows.System.VirtualKey.Enter)
                {
                    e.Handled = true;
                    Commit();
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
                if (_librarySection != LibrarySectionPlaylists) return;
                if (saved is not null)
                {
                    BuildPlaylistRows();
                    _playlistRowButtons.GetValueOrDefault(saved)?.Focus(FocusState.Programmatic);
                }
                else if (anchor is Control trigger && trigger.IsLoaded) trigger.Focus(FocusState.Programmatic);
            };
            flyout.ShowAt(anchor);
        }
    }
}
