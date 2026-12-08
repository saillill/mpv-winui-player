using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using mpv_winui.Domains.Library.Online;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Platform.AppModel;
using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Settings;

public sealed partial class SettingsPage
{
    private const string MusicRecognitionToolKey = nameof(AppContext.AppSetting.MusicFingerprintTool);
    private const string MusicRecognitionAppKeyAction = "ActionMusicRecognitionAppKey";
    private const string MusicRecognitionUserKeyAction = "ActionMusicRecognitionUserKey";

    private List<Option> BuildMusicRecognitionOptions()
    {
        var lang = AppContext.AppLang;
        var audio = lang.SettingsCategoryAudio;
        return
        [
            new Option
            {
                Key = nameof(AppContext.AppSetting.MusicFingerprintTool),
                Category = audio,
                Label = lang.MusicRecognitionSetupTool,
                Description = lang.MusicRecognitionSetupToolDescription,
                Type = OptionType.Action,
                ActionKind = OptionActionKind.Button,
                ActionLabel = lang.MusicOnlineManage,
                ActionHandler = _ => ShowMusicFingerprintToolDialog(),
                ActionStatus = () => MusicFingerprintToolStatus(AppContext.AppSetting.MusicFingerprintTool),
            },
            new Option
            {
                Key = MusicRecognitionAppKeyAction,
                Category = audio,
                Label = lang.MusicRecognitionSetupAppKey,
                Description = lang.MusicRecognitionSetupAppKeyDescription,
                Type = OptionType.Action,
                ActionKind = OptionActionKind.Button,
                ActionLabel = lang.MusicOnlineManage,
                ActionHandler = _ => ShowMusicCredentialDialog(
                    MusicRecognitionAppKeyAction, lang.MusicRecognitionSetupAppKey, "MusicAcoustIdAppKeyInput",
                    MusicServiceCredentials.ReadAcoustIdAppKey, MusicServiceCredentials.SetAcoustIdAppKey,
                    lang.MusicRecognitionSetupKeyFailed,
                    RecognitionHelpLink(lang.MusicRecognitionSetupAppKeyLink, "https://acoustid.org/new-application")),
                ActionStatus = () => GetActionStatus(MusicRecognitionAppKeyAction),
            },
            new Option
            {
                Key = MusicRecognitionUserKeyAction,
                Category = audio,
                Label = lang.MusicRecognitionSetupUserKey,
                Description = lang.MusicRecognitionSetupUserKeyDescription,
                Type = OptionType.Action,
                ActionKind = OptionActionKind.Button,
                ActionLabel = lang.MusicOnlineManage,
                ActionHandler = _ => ShowMusicCredentialDialog(
                    MusicRecognitionUserKeyAction, lang.MusicRecognitionSetupUserKey, "MusicAcoustIdUserKeyInput",
                    MusicServiceCredentials.ReadAcoustIdUserKey, MusicServiceCredentials.SetAcoustIdUserKey,
                    lang.MusicRecognitionSetupKeyFailed,
                    RecognitionHelpLink(lang.MusicRecognitionSetupUserKeyLink, "https://acoustid.org/api-key")),
                ActionStatus = () => GetActionStatus(MusicRecognitionUserKeyAction),
            },
        ];
    }

    private static HyperlinkButton RecognitionHelpLink(string text, string address) => new()
    {
        Content = text,
        NavigateUri = new Uri(address),
    };

    private static string MusicFingerprintToolStatus(string path, bool showFullPath = false)
    {
        var lang = AppContext.AppLang;
        if (string.IsNullOrEmpty(path)) return lang.MusicRecognitionSetupToolMissing;
        if (!MusicRecognitionService.IsToolAvailable(path)) return lang.MusicRecognitionSetupToolMoved;
        return showFullPath ? path : "fpcalc.exe";
    }

    private async void ShowMusicFingerprintToolDialog()
    {
        var owner = SettingsWindow.Instance;
        if (owner is null)
        {
            return;
        }

        var lang = AppContext.AppLang;
        var showInvalidFile = false;
        while (ReferenceEquals(SettingsWindow.Instance, owner) && XamlRoot is { } root)
        {
            var path = AppContext.AppSetting.MusicFingerprintTool;
            var body = new StackPanel { Spacing = 12 };
            body.Children.Add(new TextBlock
            {
                Text = MusicFingerprintToolStatus(path, showFullPath: true),
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            });
            body.Children.Add(RecognitionHelpLink(lang.MusicRecognitionSetupDownload, "https://acoustid.org/chromaprint"));
            body.Children.Add(new InfoBar
            {
                IsClosable = false,
                IsOpen = showInvalidFile,
                Severity = InfoBarSeverity.Error,
                Message = lang.MusicRecognitionSetupToolInvalid,
            });

            var dialog = new ContentDialog
            {
                XamlRoot = root,
                Title = lang.MusicRecognitionSetupTool,
                Content = body,
                PrimaryButtonText = lang.MusicRecognitionSetupChoose,
                SecondaryButtonText = path.Length > 0 ? lang.Remove : string.Empty,
                CloseButtonText = lang.Cancel,
                DefaultButton = ContentDialogButton.Close,
            };

            ContentDialogResult result;
            try
            {
                result = await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                AppContext.AppLogger.Warn("Fingerprint tool dialog could not be opened ({ErrorCode})", ex.HResult);
                SetActionStatus(MusicRecognitionToolKey, lang.MusicRecognitionSetupToolInvalid);
                return;
            }

            if (!ReferenceEquals(SettingsWindow.Instance, owner))
            {
                return;
            }
            if (result == ContentDialogResult.Secondary)
            {
                SetMusicFingerprintTool(string.Empty);
                return;
            }
            if (result != ContentDialogResult.Primary)
            {
                return;
            }

            // The native picker can outlive a ContentDialog button click. Wait for
            // the dialog to close before opening it so there is no deferral to complete.
            showInvalidFile = false;
            try
            {
                var picker = new FileOpenPicker(owner.AppWindow.Id);
                picker.FileTypeFilter.Add(".exe");
                var file = await picker.PickSingleFileAsync();
                if (!ReferenceEquals(SettingsWindow.Instance, owner))
                {
                    return;
                }
                if (file is null)
                {
                    continue;
                }

                if (MusicRecognitionService.IsToolAvailable(file.Path))
                {
                    SetMusicFingerprintTool(file.Path);
                    return;
                }
                showInvalidFile = true;
            }
            catch (Exception ex)
            {
                AppContext.AppLogger.Warn("Fingerprint tool picker could not be opened ({ErrorCode})", ex.HResult);
                showInvalidFile = true;
            }
        }
    }

    private void SetMusicFingerprintTool(string path)
    {
        AppContext.AppSetting.MusicFingerprintTool = path;
        SetActionStatus(MusicRecognitionToolKey, MusicFingerprintToolStatus(path));
    }
}
