using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Platform.AppModel;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Settings;

public sealed partial class SettingsPage
{
    private const string MusicCredentialAction = "ActionMusicOnlineLastFmKey";
    private const string MusicCacheAction = "ActionMusicOnlineCache";

    private List<Option> BuildMusicOnlineOptions()
    {
        var lang = AppContext.AppLang;
        var audio = lang.SettingsCategoryAudio;
        return
        [
            new Option
            {
                Key = nameof(AppContext.AppSetting.MusicAutoLookup),
                Category = audio,
                Label = lang.MusicOnlineAuto,
                Description = lang.MusicOnlineAutoDescription,
                Type = OptionType.Boolean,
                Getter = () => AppContext.AppSetting.MusicAutoLookup,
                Setter = value =>
                {
                    AppContext.AppSetting.MusicAutoLookup = (bool)value!;
                    AppContext.NotifySettingChanged(nameof(AppContext.AppSetting.MusicAutoLookup), value);
                }
            },
            new Option
            {
                Key = nameof(AppContext.AppSetting.MusicMetadataSources),
                Category = audio,
                Label = lang.MusicOnlineSourceOrder,
                Description = lang.MusicOnlineSourceDescription,
                Type = OptionType.StringList,
                AllowCustom = false,
                Choices =
                [
                    new OptionChoice("musicbrainz,lastfm", lang.MusicOnlineMusicBrainzFirst),
                    new OptionChoice("lastfm,musicbrainz", lang.MusicOnlineLastFmFirst),
                    new OptionChoice("musicbrainz", lang.MusicOnlineMusicBrainzOnly),
                    new OptionChoice("lastfm", lang.MusicOnlineLastFmOnly),
                ],
                Getter = () => AppContext.AppSetting.MusicMetadataSources,
                Setter = value =>
                {
                    AppContext.AppSetting.MusicMetadataSources = (string)value!;
                    AppContext.NotifySettingChanged(nameof(AppContext.AppSetting.MusicMetadataSources), value);
                }
            },
            new Option
            {
                Key = MusicCredentialAction,
                Category = audio,
                Label = lang.MusicOnlineLastFmKey,
                Description = lang.MusicOnlineKeyDescription,
                Type = OptionType.Action,
                ActionKind = OptionActionKind.Button,
                ActionLabel = lang.MusicOnlineManage,
                ActionHandler = _ => ShowMusicCredentialDialog(),
                ActionStatus = () => GetActionStatus(MusicCredentialAction),
            },
            new Option
            {
                Key = MusicCacheAction,
                Category = audio,
                Label = lang.MusicOnlineCache,
                Description = lang.MusicOnlineCacheDescription,
                Type = OptionType.Action,
                ActionKind = OptionActionKind.Button,
                ActionLabel = lang.MusicOnlineManage,
                ActionHandler = _ => ShowMusicCacheDialog(),
                ActionStatus = () => GetActionStatus(MusicCacheAction),
            },
        ];
    }

    private void ShowMusicCredentialDialog()
    {
        var lang = AppContext.AppLang;
        ShowMusicCredentialDialog(MusicCredentialAction, lang.MusicOnlineLastFmKey, "MusicLastFmKeyInput",
            MusicServiceCredentials.ReadLastFmKey, MusicServiceCredentials.SetLastFmKey, lang.MusicOnlineKeyFailed,
            onChanged: () => AppContext.NotifySettingChanged(nameof(AppContext.AppSetting.MusicMetadataSources),
                AppContext.AppSetting.MusicMetadataSources));
    }

    private async void ShowMusicCredentialDialog(string actionKey, string title, string automationId,
        Func<string?> read, Action<string?> write, string failure, HyperlinkButton? help = null, Action? onChanged = null)
    {
        var lang = AppContext.AppLang;
        try
        {
            bool present = read() is { Length: > 0 };
            var input = new PasswordBox
            {
                Header = title,
                MaxLength = 128,
                PasswordRevealMode = PasswordRevealMode.Hidden,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            AutomationProperties.SetAutomationId(input, automationId);
            var details = new TextBlock
            {
                Text = present ? lang.MusicOnlineKeyConfigured : lang.MusicOnlineKeyMissing,
                TextWrapping = TextWrapping.Wrap,
            };
            var feedback = new InfoBar { IsClosable = false, Severity = InfoBarSeverity.Error };
            var body = new StackPanel { Spacing = 12 };
            body.Children.Add(details);
            if (help is not null) body.Children.Add(help);
            body.Children.Add(input);
            body.Children.Add(feedback);
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = title,
                Content = body,
                PrimaryButtonText = lang.Save,
                IsPrimaryButtonEnabled = false,
                SecondaryButtonText = present ? lang.Remove : string.Empty,
                CloseButtonText = lang.Cancel,
                DefaultButton = ContentDialogButton.Close,
            };

            input.PasswordChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(input.Password);
            dialog.PrimaryButtonClick += (_, args) =>
            {
                args.Cancel = !UpdateMusicCredential(actionKey, write, input.Password.Trim(), failure, feedback, onChanged);
            };
            dialog.SecondaryButtonClick += (_, args) =>
            {
                args.Cancel = !UpdateMusicCredential(actionKey, write, null, failure, feedback, onChanged);
            };

            try { await dialog.ShowAsync(); }
            finally { input.Password = string.Empty; }
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn("Music credential dialog unavailable ({ErrorCode})", ex.HResult);
            SetActionStatus(actionKey, failure);
        }
    }

    private bool UpdateMusicCredential(string actionKey, Action<string?> write, string? value, string failure,
        InfoBar feedback, Action? onChanged)
    {
        var lang = AppContext.AppLang;
        try
        {
            write(value);
            SetActionStatus(actionKey, value is null ? lang.MusicOnlineKeyMissing : lang.MusicOnlineKeyConfigured);
            onChanged?.Invoke();
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or ArgumentException)
        {
            AppContext.AppLogger.Warn("Music service key could not be updated ({ErrorCode})", ex.HResult);
            feedback.Message = failure;
            feedback.IsOpen = true;
            return false;
        }
    }

    private async void ShowMusicCacheDialog()
    {
        var lang = AppContext.AppLang;
        try
        {
            long bytes = await Task.Run(() => AppContext.MusicLookup.CacheSizeBytes);
            var size = string.Format(CultureInfo.CurrentCulture, lang.MusicOnlineCacheSize,
                (bytes / 1024d).ToString("N1", CultureInfo.CurrentCulture));
            var label = new TextBlock { Text = size, TextWrapping = TextWrapping.Wrap };
            var description = new TextBlock
            {
                Text = lang.MusicOnlineClearDescription,
                TextWrapping = TextWrapping.Wrap,
            };
            var feedback = new InfoBar { IsClosable = false, Severity = InfoBarSeverity.Error };
            var body = new StackPanel { Spacing = 12 };
            body.Children.Add(label);
            body.Children.Add(description);
            body.Children.Add(feedback);
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = lang.MusicOnlineCache,
                Content = body,
                PrimaryButtonText = lang.MusicOnlineClearCache,
                IsPrimaryButtonEnabled = bytes > 0,
                CloseButtonText = lang.Cancel,
                DefaultButton = ContentDialogButton.Close,
            };

            dialog.PrimaryButtonClick += async (_, args) =>
            {
                var deferral = args.GetDeferral();
                try
                {
                    dialog.IsPrimaryButtonEnabled = false;
                    await AppContext.MusicLookup.ClearCacheAsync();
                    SetActionStatus(MusicCacheAction, lang.MusicOnlineCacheCleared);
                }
                catch (Exception ex)
                {
                    args.Cancel = true;
                    AppContext.AppLogger.Warn(ex, "Music lookup cache could not be cleared");
                    feedback.Message = lang.MusicOnlineCacheFailed;
                    feedback.IsOpen = true;
                    dialog.IsPrimaryButtonEnabled = true;
                }
                finally { deferral.Complete(); }
            };
            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "Music lookup cache unavailable");
            SetActionStatus(MusicCacheAction, lang.MusicOnlineCacheFailed);
        }
    }
}
