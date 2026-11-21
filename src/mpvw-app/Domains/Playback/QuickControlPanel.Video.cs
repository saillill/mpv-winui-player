using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using mpv_winui.Domains.MpvConf;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The quick panel groups picture adjustments, video filters and framing.
/// </summary>
public sealed partial class QuickControlPanel
{
    private void BuildPanelVideo(StackPanel root)
    {
        var lang = AppContext.AppLang;

        Grid PictureAdjustment(string label, string property) =>
            PanelSliderRow(label, NumberOption(property, QuickControlDefaults.PictureTrim), -100, 100, 1);

        root.Children.Add(PanelGroup(
            PictureAdjustment(lang.PanelBrightness, "brightness"),
            PictureAdjustment(lang.PanelContrast, "contrast"),
            PictureAdjustment(lang.PanelSaturation, "saturation"),
            PictureAdjustment(lang.PanelHue, "hue"),
            PictureAdjustment(lang.SettingsPictureGamma, "gamma")));

        FieldReadResult<bool> ReadEffect(string property, VideoFilterMode effect) =>
            ReadProperty(MediaPlayer, property, raw =>
            {
                var mode = VideoFilterSnapshot.Parse(raw).Mode;
                return FieldReadResult<bool>.Known(mode == effect || mode == VideoFilterMode.SharpenAndBlur);
            });

        ControlDescriptor<bool> Effect(string key, VideoFilterMode effect) =>
            new(key, ControlScope.CurrentFile, ControlSource.Composite,
                () => ReadEffect("vf", effect),
                FieldReadResult<bool>.Known(false),
                () => ReadEffect("option-info/vf/default-value", effect),
                on =>
                {
                    var live = ReadFilterChain("vf");
                    if (live.IsKnown)
                    {
                        var snapshot = VideoFilterSnapshot.Parse(live.Value);
                        MediaPlayer?.TrySetFileOption("vf", snapshot.Compose(snapshot.Toggle(effect, on)));
                    }
                },
                IsAdvanced: true,
                () => MpvConfOverrides.IsUserOwned("vf"));
        var sharpen = Effect("sharpen", VideoFilterMode.Sharpen);
        var blur = Effect("blur", VideoFilterMode.Blur);
        ToggleButton? sharpenButton = null;
        ToggleButton? blurButton = null;
        void RefreshEffects()
        {
            RefreshToggle(sharpenButton!, sharpen.CurrentValue);
            RefreshToggle(blurButton!, blur.CurrentValue);
        }
        sharpenButton = PanelToggleButton(lang.PanelSharpen, "\uF47D", sharpen, RefreshEffects);
        blurButton = PanelToggleButton(lang.PanelBlur, "\uF8FB", blur, RefreshEffects);

        var post = PanelToggleButton(
            lang.PanelPost,
            "\uF489",
            BooleanOption("deband", isAdvanced: true));

        var deinterlace = PanelToggleButton(
            lang.SettingsDeinterlace,
            "\uF2BE",
            BooleanOption("deinterlace", isAdvanced: true));

        var rotation = ChoiceOption("video-rotate", "0");
        var zoom = NumberOption("video-zoom", 0);
        var zoomKnown = zoom.CurrentValue.IsKnown;
        var zoomOwned = zoom.IsMpvConfManaged();
        void Rotate()
        {
            var current = rotation.CurrentValue;
            if (current.IsKnown)
            {
                rotation.SetCommand(current.Value switch
                {
                    "90" => "180",
                    "180" => "270",
                    "270" => "0",
                    _ => "90",
                });
            }
        }
        root.Children.Add(PanelGroup(PanelButtonRow(sharpenButton, blurButton, post, deinterlace)));
        root.Children.Add(PanelGroup(PanelButtonRow(
            PanelIconButton(lang.PanelRotate, "\uF13E", Rotate, rotation.IsMpvConfManaged(), rotation.CurrentValue.IsKnown),
            PanelIconButton(lang.PanelZoomIn, "\uF8C5",
                () => AdjustFileNumber(zoom, 0.1), zoomOwned, zoomKnown),
            PanelIconButton(lang.PanelZoomOut, "\uF8C7",
                () => AdjustFileNumber(zoom, -0.1), zoomOwned, zoomKnown),
            PanelIconButton(lang.PanelZoomReset, "\uEE8D", zoom.ResetCommand, zoomOwned, zoomKnown))));
    }
}
