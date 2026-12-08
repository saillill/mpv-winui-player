using System;
using System.Globalization;
using System.Collections.Generic;
using mpv_winui.Domains.Playback;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Domains.SettingsModel;
using Windows.UI;

namespace mpv_winui.Domains.Settings.Controls;

/// <summary>A left-aligned 16:9 sample of the selected appearance settings.</summary>
public sealed partial class SettingsAppearancePreview : Grid, IDisposable
{
    private readonly string _kind;
    private readonly Grid _viewport = new() { Width = 1120, Height = 630 };
    private CanvasControl? _canvas;
    private Border? _windowChrome;
    private Border? _sidebar;
    private PlayerControl? _transport;
    private readonly List<(Border Shape, string Brush)> _shapes = [];

    public SettingsAppearancePreview(string kind)
    {
        _kind = kind;
        Width = 400;
        Height = 225;
        HorizontalAlignment = HorizontalAlignment.Left;
        Margin = new Thickness(0, 0, 0, 16);
        if (kind is "desktop" or "controls") BuildHome();
        else _viewport.Children.Add(new Image
        {
            Source = new BitmapImage(new Uri("ms-appx:///Assets/SettingsPreview/rainier.jpg")),
            Stretch = Stretch.UniformToFill,
        });
        Children.Add(new Viewbox { Child = _viewport, Stretch = Stretch.Uniform });
        SizeChanged += OnPreviewSizeChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        ActualThemeChanged += OnThemeChanged;
        AutomationProperties.SetName(this, kind is "desktop" or "controls" ? AppContext.AppLang.AppSettingTheme
            : kind.StartsWith("subtitle-", StringComparison.Ordinal) ? AppContext.AppLang.SettingsCategorySubtitles : AppContext.AppLang.SettingsCategoryOsd);
    }

    public void SetAvailableWidth(double available)
    {
        if (available <= 0) return;
        Width = Math.Min(400, available);
        Height = Width * 9 / 16;
    }

    private Border Shape(double width, double height, string brush, double radius = 3)
    {
        var shape = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(radius),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        _shapes.Add((shape, brush));
        return shape;
    }

    private void Place(Panel panel, FrameworkElement child, double x, double y)
    {
        child.Margin = new Thickness(x, y, 0, 0);
        panel.Children.Add(child);
    }

    private void BuildHome()
    {
        _windowChrome = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        _viewport.Children.Add(_windowChrome);
        var home = new Grid { Margin = new Thickness(0, 0, 0, 116) };
        _viewport.Children.Add(home);
        _sidebar = new Border { Width = 254, HorizontalAlignment = HorizontalAlignment.Left };
        home.Children.Add(_sidebar);
        var skeleton = new Grid();
        home.Children.Add(skeleton);
        // Home navigation and text are abstract marks; the transport below is
        // the same control and layout engine as the running player.
        Place(skeleton, Shape(18, 18, "AccentFillColorDefaultBrush", 9), 22, 16);
        Place(skeleton, Shape(70, 7, "TextFillColorSecondaryBrush"), 52, 22);
        Place(skeleton, Shape(222, 30, "ControlFillColorSecondaryBrush", 15), 16, 58);
        Place(skeleton, Shape(75, 5, "TextFillColorTertiaryBrush"), 44, 70);
        for (var i = 0; i < 5; i++)
        {
            if (i == 0)
            {
                Place(skeleton, Shape(236, 36, "SubtleFillColorSecondaryBrush", 4), 8, 104);
                Place(skeleton, Shape(3, 18, "AccentFillColorDefaultBrush", 2), 8, 113);
            }
            Place(skeleton, Shape(14, 14, "TextFillColorSecondaryBrush", 4), 24, 115 + i * 44);
            Place(skeleton, Shape(i == 0 ? 48 : 72, 6, "TextFillColorSecondaryBrush"), 54, 119 + i * 44);
        }
        Place(skeleton, Shape(14, 14, "TextFillColorTertiaryBrush", 4), 24, 476);
        Place(skeleton, Shape(48, 6, "TextFillColorTertiaryBrush"), 54, 480);
        Place(skeleton, Shape(110, 18, "TextFillColorPrimaryBrush", 4), 290, 68);
        Place(skeleton, Shape(90, 9, "TextFillColorSecondaryBrush"), 290, 116);
        for (var i = 0; i < 3; i++)
        {
            var x = 290 + i * 254;
            Place(skeleton, Shape(234, 136, i == 1 ? "AccentFillColorTertiaryBrush" : "ControlStrongFillColorDefaultBrush", 8), x, 142);
            Place(skeleton, Shape(110 + i * 12, 7, "TextFillColorSecondaryBrush"), x, 290);
            Place(skeleton, Shape(76, 5, "TextFillColorTertiaryBrush"), x, 308);
        }
        Place(skeleton, Shape(90, 9, "TextFillColorSecondaryBrush"), 290, 352);
        for (var i = 0; i < 4; i++)
        {
            var x = 290 + i * 192;
            Place(skeleton, Shape(66, 66, i == 0 ? "AccentFillColorSecondaryBrush" : "ControlStrongFillColorDefaultBrush", 6), x, 380);
            Place(skeleton, Shape(86, 7, "TextFillColorSecondaryBrush"), x + 78, 396);
            Place(skeleton, Shape(60, 5, "TextFillColorTertiaryBrush"), x + 78, 418);
        }
        _transport = PlayerControl.CreateAppearancePreview();
        _transport.Width = 1120;
        _transport.Height = 116;
        _transport.VerticalAlignment = VerticalAlignment.Bottom;
        _viewport.Children.Add(_transport);
    }

    private void OnSettingChanged(string key, object? value)
    {
        if (key is "PlayerStyle" or "ControlBarLayout" or "UiFont" or "BackdropType"
            || key.StartsWith("ControlBar", StringComparison.Ordinal)) Refresh();
    }

    private void OnPreviewSizeChanged(object sender, SizeChangedEventArgs e) => RoundedVisualClip.Apply(this, 8);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        RoundedVisualClip.Apply(this, 8);
        AppContext.SettingChanged -= OnSettingChanged;
        AppContext.SettingChanged += OnSettingChanged;
        if (_kind is "desktop" or "controls") { Refresh(); return; }
        if (_canvas is not null) return;
        _canvas = new CanvasControl();
        _canvas.Draw += Draw;
        _viewport.Children.Add(_canvas);
    }
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        AppContext.SettingChanged -= OnSettingChanged;
        ReleaseCanvas();
    }
    private void OnThemeChanged(FrameworkElement sender, object args) => Refresh();
    public void Refresh()
    {
        if (_windowChrome is not null)
        {
            _windowChrome.Background = ThemeResource.Brush(this, "MpvShellContentBrush");
            _windowChrome.BorderBrush = ThemeResource.Brush(this, "MpvCardCoverStrokeBrush");
            if (_sidebar is not null) _sidebar.Background = ThemeResource.Brush(this, "MpvShellPaneBrush");
            foreach (var (shape, brush) in _shapes) shape.Background = ThemeResource.Brush(this, brush);
            _transport?.RefreshAppearancePreview();
        }
        _canvas?.Invalidate();
    }
    private void ReleaseCanvas()
    {
        if (_canvas is null) return;
        _canvas.Draw -= Draw;
        _viewport.Children.Remove(_canvas);
        _canvas.RemoveFromVisualTree();
        _canvas = null;
    }
    public void Dispose()
    {
        AppContext.SettingChanged -= OnSettingChanged;
        SizeChanged -= OnPreviewSizeChanged;
        Loaded -= OnLoaded;
        Unloaded -= OnUnloaded;
        ActualThemeChanged -= OnThemeChanged;
        ReleaseCanvas();
    }
    private void Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var d = args.DrawingSession;
        float w = (float)sender.ActualWidth, h = (float)sender.ActualHeight;
        if (w < 1 || h < 1) return;
        var s = AppContext.AppSetting;
        bool sub = _kind.StartsWith("subtitle-", StringComparison.Ordinal);
        float factor = h / 720f;
        string font = sub ? s.SubFont : s.OsdFont;
        if (string.IsNullOrWhiteSpace(font) || font == "sans-serif") font = string.IsNullOrWhiteSpace(s.UiFont) ? "Segoe UI" : s.UiFont;
        using var format = new CanvasTextFormat
        {
            FontFamily = font,
            FontSize = (float)Math.Max(4, (sub ? s.SubFontSize * s.SubScale : s.OsdFontSize * s.OsdScale) * factor),
            FontWeight = (sub ? s.SubBold : s.OsdBold) ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal,
            FontStyle = (sub ? s.SubItalic : s.OsdItalic) ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal,
            WordWrapping = CanvasWordWrapping.Wrap,
        };
        float marginX = (sub ? s.SubMarginX : s.OsdMarginX) * factor;
        float marginY = (sub ? s.SubMarginY + s.SubMarginYOffset : s.OsdMarginY + s.OsdMarginYOffset) * factor;
        using var layout = new CanvasTextLayout(sender, sub ? AppContext.AppLang.SettingsStylePreviewText : "00:42 / 02:00", format, Math.Max(1, w - marginX * 2), h);
        var bounds = layout.LayoutBounds;
        string alignX = sub ? s.SubAlignX : s.OsdAlignX, alignY = sub ? s.SubAlignY : s.OsdAlignY;
        float x = alignX switch { "right" => w - (float)bounds.Width - marginX, "center" => (w - (float)bounds.Width) / 2, _ => marginX };
        float y = alignY switch { "bottom" => h - (float)bounds.Height - marginY, "center" => (h - (float)bounds.Height) / 2, _ => marginY };
        if (sub) y -= h * (100 - s.SubPos) / 100f;
        y = Math.Clamp(y, 0, Math.Max(0, h - (float)bounds.Height));
        var background = ParseColor(sub ? s.SubBackColor : s.OsdBackColor, Colors.Transparent);
        if (background.A > 0) d.FillRectangle(x - 2, y - 2, (float)bounds.Width + 4, (float)bounds.Height + 4, background);
        using var text = CanvasGeometry.CreateText(layout);
        d.Transform = System.Numerics.Matrix3x2.CreateTranslation(x, y);
        var shadow = sub ? s.SubShadowOffset : s.OsdShadowOffset;
        if (shadow > 0)
        {
            d.Transform = System.Numerics.Matrix3x2.CreateTranslation(x + (float)shadow * factor, y + (float)shadow * factor);
            d.FillGeometry(text, Color.FromArgb(160, 0, 0, 0));
            d.Transform = System.Numerics.Matrix3x2.CreateTranslation(x, y);
        }
        float outline = (float)(sub ? s.SubOutlineSize : s.OsdOutlineSize) * factor;
        if (outline > 0) d.DrawGeometry(text, ParseColor(sub ? s.SubOutlineColor : s.OsdOutlineColor, Colors.Black), outline * 2);
        d.FillGeometry(text, ParseColor(sub ? s.SubColor : s.OsdColor, Colors.White));
        d.Transform = System.Numerics.Matrix3x2.Identity;
    }

    private static Color ParseColor(string value, Color fallback)
    {
        var hex = value?.TrimStart('#') ?? "";
        if (hex.Length is not (6 or 8) || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var n)) return fallback;
        return Color.FromArgb(hex.Length == 8 ? (byte)(n >> 24) : (byte)255, (byte)(n >> 16), (byte)(n >> 8), (byte)n);
    }
}
