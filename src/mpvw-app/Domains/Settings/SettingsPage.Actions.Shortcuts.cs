using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Win32;
using mpv_winui.Platform.Activation;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Platform.FileSystem;
using mpv_winui.Lexicon.Language;
using mpv_winui.Domains.Playback;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Storage;
using Microsoft.Windows.Storage.Pickers;

namespace mpv_winui.Domains.Settings;

public sealed partial class SettingsPage
{
    /// <summary>Builds a click-to-rebind shortcut list from the deployed input.conf.</summary>
    private static List<Option> BuildShortcutOptions(string shortcutsCategory)
    {
        var options = new List<Option>();
        var path = AppData.Current.ResolveLocalData(Path.Combine("mpv", "input.conf"));
        if (!File.Exists(path))
        {
            return options;
        }

        var index = 0;
        foreach (var row in ShortcutBindingCatalog.Parse(ReadConfigLines(path)))
        {
            var shortcutBinding = new ShortcutBinding
            {
                Key = row.Key,
                Command = row.Command,
                Occurrence = row.Occurrence,
            };
            options.Add(new Option
            {
                Key = $"Shortcut:{index++}",
                Label = row.Label,
                Category = shortcutsCategory,
                Section = row.MenuSectionKey is null
                    ? null
                    : ShortcutBindingCatalog.SectionCaption(AppContext.AppLang, row.MenuSectionKey),
                ShortcutGroupKey = row.GroupKey,
                Type = OptionType.String,
                ReadOnly = true,
                KeyCaptureEditable = true,
                KeyCaptureDefault = row.Key,
                Getter = () => ShortcutKeyLocalizer.Localize(shortcutBinding.Key),
                Setter = _ => { },
                KeyCaptureReplaced = (_, newKey) => RebindShortcut(shortcutBinding, newKey),
                KeyCaptureReset = option => RebindShortcut(shortcutBinding, option.KeyCaptureDefault ?? shortcutBinding.Key),
            });
        }
        return options;
    }

    private sealed class ShortcutBinding
    {
        public string Key = string.Empty;
        public string Command = string.Empty;
        public int Occurrence;
    }

    private static void RebindShortcut(ShortcutBinding binding, string newKey)
    {
        if (string.IsNullOrWhiteSpace(newKey) || newKey == binding.Key)
        {
            return;
        }

        try
        {
            var path = Path.Combine(AppData.Current.MpvConfigDirectory,
                    "input.conf");
            if (!File.Exists(path))
            {
                return;
            }

            var lines = ReadConfigLines(path).ToList();
            if (ShortcutBindingCatalog.TryRebind(
                    lines, binding.Key, binding.Command, binding.Occurrence, newKey,
                    out var updated, out var newOccurrence)
                != ShortcutRebindResult.Updated)
            {
                return;
            }

            binding.Key = newKey;
            binding.Occurrence = newOccurrence;
            WriteConfigLines(path, updated);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "RebindShortcut failed");
        }
    }

    /// <summary>
    /// Reads a config file as UTF-8 when possible and falls back to GB18030
    /// (the legacy mpv-lazy encoding) so Chinese comments never get corrupted.
    /// </summary>
    private static IEnumerable<string> ReadConfigLines(string path)
    {
        var bytes = File.ReadAllBytes(path);
        string text;
        try
        {
            text = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (System.Text.DecoderFallbackException)
        {
            text = System.Text.Encoding.GetEncoding("GB18030").GetString(bytes);
        }
        // Normalize CRLF/LF/CR but keep blank lines: a rebind rewrite must
        // preserve the file layout. Callers skip empty entries themselves.
        return text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
    }

    /// <summary>
    /// Writes a config file as UTF-8 without a BOM so mpv and the app agree.
    ///
    /// <para>Atomic, like the other config writers: input.conf is rewritten on
    /// every rebind and carries the user's own edits, so an interruption in the
    /// middle of a plain overwrite would truncate it and lose their bindings.</para>
    /// </summary>
    private static void WriteConfigLines(string path, IEnumerable<string> lines)
    {
        AtomicFile.WriteAllLines(path, lines, new System.Text.UTF8Encoding(false));
    }
    /// <summary>
    /// Restores the bundled <c>input.conf</c> over the user's copy.
    ///
    /// <para>Called only from the "reset all settings" flow, which reports its
    /// own result through the footer status line. There is no action row for
    /// this, so it deliberately writes no per-row status: the old code assigned
    /// a shared <c>_actionStatus</c> field here, which no row read and no user
    /// ever saw.</para>
    /// </summary>
    private void ResetShortcuts()
    {
        var bundled = Path.Combine(System.AppContext.BaseDirectory, "Config", "input.conf");
        var target = Path.Combine(AppData.Current.MpvConfigDirectory,
                    "input.conf");
        if (!File.Exists(bundled))
        {
            AppContext.AppLogger.Warn("reset shortcuts skipped: bundled input.conf not found");
            return;
        }

        File.Copy(bundled, target, overwrite: true);
    }
}
