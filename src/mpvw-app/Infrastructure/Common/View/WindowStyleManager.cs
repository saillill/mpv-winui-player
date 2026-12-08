using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Infrastructure.Common;
using mpv_winui.Platform.Win32;
using mpv_winui.Infrastructure.Common.Utils;
using System;
using Windows.UI.ViewManagement;

namespace mpv_winui.Infrastructure.Common.View;

/// <summary>
/// Applies the Windows-conventional personalization model: the app chooses a
/// theme mode (follow system / light / dark) and a backdrop material
/// (Mica / Desktop Acrylic / none) via Window.SystemBackdrop. Everything the
/// OS owns stays with the OS — the material tint comes from the wallpaper
/// (Mica), the system "Transparency effects" toggle makes the material fall
/// back to a solid color on its own, and the accent color is the system one.
/// The framework keeps the backdrop theme in sync with the window's
/// RequestedTheme, so no manual SystemBackdropConfiguration is needed.
/// </summary>
public sealed class WindowStyleManager : IDisposable
{
    private readonly Window _window;
    private readonly FrameworkElement _contentRoot;
    private readonly UISettings _uiSettings = new();
    private ElementTheme _theme;
    private ThemeSettings? _themeSettings;

    public WindowStyleManager(Window window)
    {
        _window = window;
        _contentRoot = (FrameworkElement)window.Content;
    }

    public void Setup()
    {
        AccentColorManager.Register(_contentRoot);
        _themeSettings = ThemeSettings.CreateForWindowId(_window.AppWindow.Id);
        _themeSettings.Changed += OnSystemThemeChanged;
        _theme = GetThemeType();

        // The theme is APPLIED before anything is asked what colour it should be.
        //
        // Reversed, this is a real defect and it was reported as one: under the Auto
        // setting _theme is ElementTheme.Default, so UpdateTitleBarColors has to ask the
        // content root what theme it actually resolved to - and on the very first call
        // that has not happened yet, because SetContentTheme is what sets RequestedTheme.
        // The old order therefore decided the caption glyphs from the pre-application
        // theme, and on the launches where that disagreed with the settled one the
        // minimise/maximise/close glyphs came out black on a dark title bar. Measured on
        // the live window: pure (0,0,0) glyphs on a (35,35,35) bar.
        SetContentTheme(_theme);
        UpdateTitleBarColors(_theme);
        UpdateUiFont();

        // And then again whenever the resolved theme changes underneath us. Under Auto
        // nothing calls UpdateTheme - GetThemeType keeps answering Default, so its
        // "unchanged" guard fires - so this is the only path that notices the content
        // root flipping from the framework default to the system's actual preference.
        _contentRoot.ActualThemeChanged += OnActualThemeChanged;

        ApplyBackdrop();
        _uiSettings.ColorValuesChanged += OnColorValuesChanged;
    }

    /// <summary>Re-applies the backdrop material from the current setting (live toggle support).</summary>
    public void UpdateBackdrop()
    {
        ApplyBackdrop();
    }

    /// <summary>Applies the user-selected UI font to the window content.</summary>
    public void UpdateUiFont()
    {
        var font = AppContext.AppSetting.UiFont;
        if (string.IsNullOrWhiteSpace(font))
        {
            Application.Current.Resources.Remove("ContentControlThemeFontFamily");
        }
        else
        {
            Application.Current.Resources["ContentControlThemeFontFamily"] = new FontFamily(font);
        }
    }

    private void ApplyBackdrop()
    {
        // XAML SystemBackdrop classes handle theme tracking, focus state and
        // fallback (no hardware / transparency off / battery saver / high
        // contrast) themselves — exactly the Windows Settings behavior.
        _window.SystemBackdrop = AppContext.AppSetting.BackdropType switch
        {
            ThemeKeys.BackdropType_Mica => MicaController.IsSupported()
                ? new MicaBackdrop()
                : null,
            ThemeKeys.BackdropType_Acrylic => DesktopAcrylicController.IsSupported()
                ? new DesktopAcrylicBackdrop()
                : null,
            _ => null,
        };
    }

    public ElementTheme GetThemeType()
    {
        return ResolveTheme();
    }

    /// <summary>
    /// Resolves the effective element theme from the current setting.
    ///
    /// Auto must return <see cref="ElementTheme.Default"/>, not whichever of
    /// Light/Dark the system currently reports.
    ///
    /// An element's RequestedTheme selects which ThemeDictionaries entry WinUI
    /// resolves {ThemeResource} against: an explicit Light or Dark pins it to that
    /// one dictionary and the HighContrast entry is never consulted. Default defers
    /// to the framework, and is the only value that also follows a contrast theme.
    ///
    /// Measured before this change: with the app on Auto and a contrast theme
    /// applied, the shell kept painting #202020 -- the DARK dictionary's surface --
    /// under both hcblack (Window = 32 32 32) and hcwhite (Window = 255 250 239).
    /// It was reading the system app-theme preference, which does not change for a
    /// contrast theme, and then hard-pinning RequestedTheme to that value. So the
    /// HighContrast dictionary in Styles.xaml was present in the compiled .xbf and
    /// unreachable. Auto is the default setting, so this was the normal path.
    /// </summary>
    public static ElementTheme ResolveTheme()
    {
        if (ThemeResource.HighContrast) return ElementTheme.Default;
        return AppContext.AppSetting.ThemeType switch
        {
            ThemeKeys.ThemeType_Dark => ElementTheme.Dark,
            ThemeKeys.ThemeType_Light => ElementTheme.Light,
            // Auto: follow the system, contrast themes included.
            _ => ElementTheme.Default,
        };
    }

    public string GetBackdropType()
    {
        return AppContext.AppSetting.BackdropType;
    }

    /// <summary>
    /// True while a system backdrop material is actually in play. Callers that
    /// paint surfaces need this: an opaque brush over a backdrop hides it
    /// completely, which is why the settings window showed its Mica and the main
    /// window did not even though both windows set the same backdrop.
    /// </summary>
    public bool HasBackdrop => _window.SystemBackdrop is not null;

    /// <summary>
    /// The theme the window is actually painting, with Auto resolved.
    ///
    /// <para><see cref="GetThemeType"/> answers <see cref="ElementTheme.Default"/> under the
    /// Auto setting on purpose - that is what lets {ThemeResource} follow a contrast theme - so
    /// it cannot be handed to a code-side brush lookup, which needs a concrete dictionary.
    /// Auto is resolved through the content root's <see cref="FrameworkElement.ActualTheme"/>,
    /// the same way <see cref="UpdateTitleBarColors"/> decides its glyph colour.</para>
    /// </summary>
    public ElementTheme EffectiveTheme
        => _theme == ElementTheme.Default ? _contentRoot.ActualTheme : _theme;

    public void UpdateTheme(ElementTheme theme)
    {
        if (_theme == theme)
        {
            return;
        }

        _theme = theme;
        SetContentTheme(theme);
        UpdateTitleBarColors(theme);
    }

    public void Cleanup()
    {
        AccentColorManager.Unregister(_contentRoot);
        if (_themeSettings is not null) _themeSettings.Changed -= OnSystemThemeChanged;
        _themeSettings = null;
        _uiSettings.ColorValuesChanged -= OnColorValuesChanged;
        _contentRoot.ActualThemeChanged -= OnActualThemeChanged;
    }

    /// <summary>
    /// The content root settled on a different theme than the one already painted.
    ///
    /// <para>Under Auto this is the normal path, not the exception: RequestedTheme starts
    /// as Default and the element resolves it against the system preference a moment
    /// later, so the window paints one frame in the framework's default theme and then
    /// switches. Everything decided through <see cref="EffectiveTheme"/> has to be redone
    /// with the new answer - the caption glyphs and the window class background here, and
    /// the pane, search field and card captions in the shell (see
    /// MainWindow.ApplyShellThemeSurfaces).</para>
    /// </summary>
    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        UpdateTitleBarColors(_theme);
        ApplyResizeBackground();
    }

    private void OnSystemThemeChanged(ThemeSettings sender, object args)
        => _window.DispatcherQueue.TryEnqueue(() =>
        {
            UpdateTheme(GetThemeType());
            AccentColorManager.Apply();
        });

    private void OnColorValuesChanged(UISettings sender, object args)
    {
        _window.DispatcherQueue.RunAsync(() =>
        {
            var theme = GetThemeType();
            if (_theme != theme)
            {
                UpdateTheme(theme);
            }
        });
    }


    private void SetContentTheme(ElementTheme theme)
    {
        _contentRoot.RequestedTheme = theme;

        ApplyResizeBackground();
    }

    /// <summary>
    /// Gives the window class a background in the content colour.
    ///
    /// <para>This is the mitigation for the WinUI 3 resize flicker
    /// (microsoft/microsoft-ui-xaml#5148), not a cure. The app renders through
    /// DirectComposition, and during a live resize the compositor can present a frame that is
    /// bigger or smaller than the content it holds; the gap it exposes is the WINDOW's
    /// background, which defaults to black. In the dark theme the app is itself dark, so a
    /// black flash is indistinguishable from the app having died.</para>
    ///
    /// <para>Painting the class background in the content colour means the exposed frame is
    /// the colour of the page instead of a void. The extra frame still happens.</para>
    ///
    /// <para>The colour is read from the shell's own brush rather than hard-coded, so the two
    /// cannot drift; Win32 wants 0x00BBGGRR, hence the channel swap.</para>
    /// </summary>
    private void ApplyResizeBackground()
    {
        // Resolved through the EFFECTIVE theme, not the application's: this is the
        // window's own background, and under Light-on-Dark the application indexer
        // answered with the dark fill, so a light window flashed dark on every live
        // resize - the opposite of the mitigation's purpose.
        if (ThemeResource.Brush(EffectiveTheme, "MpvShellContentBrush") is not SolidColorBrush fill)
        {
            return;
        }

        var c = fill.Color;

        Win32WindowHelper.SetClassBackground(_window, (uint)((c.B << 16) | (c.G << 8) | c.R));
    }

    private void UpdateTitleBarColors(ElementTheme theme)
    {
        if (!AppWindowTitleBar.IsCustomizationSupported())
        {
            return;
        }

        var titleBar = _window.AppWindow.TitleBar;
        // (titleBar is declared just above)

        // The EFFECTIVE theme, not the setting.
        //
        // GetThemeType answers ElementTheme.Default under the Auto setting, on purpose -
        // Default is what lets {ThemeResource} follow a contrast theme. Comparing that
        // against ElementTheme.Dark is false in every Auto session, so the caption buttons
        // were painted BLACK on a dark shell: 「最小化、全屏窗口和关闭三个键，在暗色模式应该是
        // 白色的，浅色模式是黑色的，目前好像搞反了」. The setting says "follow the system";
        // the glyphs have to be whatever the system actually resolved to.
        var isDark = theme == ElementTheme.Dark
            || (theme == ElementTheme.Default && _contentRoot.ActualTheme == ElementTheme.Dark);

        titleBar.ButtonForegroundColor = isDark ? Colors.White : Colors.Black;

        // Hover and pressed, which the framework would otherwise draw in its own colours.
        // A flat scrim that darkens: three glyphs being pressed, not three rectangles of accent.
        titleBar.ButtonHoverBackgroundColor = isDark
            ? Windows.UI.Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)
            : Windows.UI.Color.FromArgb(0x12, 0x00, 0x00, 0x00);

        titleBar.ButtonHoverForegroundColor = isDark ? Colors.White : Colors.Black;

        titleBar.ButtonPressedBackgroundColor = isDark
            ? Windows.UI.Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)
            : Windows.UI.Color.FromArgb(0x1C, 0x00, 0x00, 0x00);

        titleBar.ButtonPressedForegroundColor = isDark ? Colors.White : Colors.Black;
        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
    }

    public void Dispose()
    {
        Cleanup();
    }
}