using mpv_winrt;
using mpv_winui.Infrastructure.Common.Media;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback
{
    public enum RepeatState
    {
        All,
        One,
        None
    }

    public enum OpenMode
    {
        Replace,
        Append,
        InsertNext,
    }

    public static class MpvPlayerExtensions
    {
        public static Task InitializeAsync(this MpvPlayer player, string configFolder, int volume, DisplayColorKind colorKind, int refreshRate)
        {
            return Task.Run(() => { player.Initialize(configFolder, 1, 1, volume, colorKind, refreshRate); });
        }

        public static Task InitializeForPreviewAsync(this MpvPlayer player)
        {
            return Task.Run(() => { player.InitializeForPreview(1, 1); });
        }

        public static RepeatState GetRepeatState(this MpvPlayer player)
        {
            if (player.LoopFile())
            {
                return RepeatState.One;
            }

            if (player.LoopPlaylist())
            {
                return RepeatState.All;
            }

            return RepeatState.None;
        }

        public static void SetRepeatState(this MpvPlayer player, RepeatState state)
        {
            player.LoopFile(state == RepeatState.One);
            player.SetLoopPlaylist(state == RepeatState.All);
        }

        public static void Open(this MpvPlayer player, FileItem file, OpenMode action = OpenMode.Replace)
        {
            player.Open((FileItem[])[file], action);
        }

        public static void Open(this MpvPlayer player, IReadOnlyList<FileItem> files, OpenMode action = OpenMode.Replace)
        {
            if (files?.Count > 0)
            {
                // Logged before anything else, so the log can tell "the request
                // never left the app" from "mpv was asked and refused". Only the
                // first path: a folder open with 5000 files must not write 5000
                // lines.
                PlayChain.Open(files.Count, files[0].Path, files[0].Type, action);
                var allSub = true;
                foreach (var file in files)
                {
                    if (file.Type != FileType.File)
                    {
                        allSub = false;
                        break;
                    }
                }

                if (allSub)
                {
                    var extensions = player.GetSubtitleExtensions();
                    if (extensions?.Count > 0)
                    {
                        foreach (var file in files)
                        {
                            if (!IsSubtitleFile(file.Path, extensions))
                            {
                                allSub = false;
                                break;
                            }
                        }

                        if (allSub)
                        {
                            foreach (var file in files)
                            {
                                player.Command(["osd-auto", "sub-add", file.Path]);
                            }
                            return;
                        }
                    }
                }

                switch (action)
                {
                    case OpenMode.Replace:
                    {
                        for (int i = 0; i < files.Count; i++)
                        {
                            player.Command(["osd-auto", "loadfile", files[i].Path, i == 0 ? "replace+play" : "append"]);
                        }
                        PlayChain.Sent(files[0].Path);
                        break;
                    }

                    case OpenMode.Append:
                    {
                        for (int i = 0; i < files.Count; i++)
                        {
                            player.Command(["osd-auto", "loadfile", files[i].Path, "append"]);
                        }
                        PlayChain.Sent(files[0].Path);
                        break;
                    }

                    case OpenMode.InsertNext:
                    {
                        for (int i = files.Count - 1; i >= 0; i--)
                        {
                            player.Command(["osd-auto", "loadfile", files[i].Path, i > 0 ? "insert-next" : "insert-next-play"]);
                        }
                        PlayChain.Sent(files[0].Path);
                        break;
                    }
                }
            }
        }

        public static Task OpenAsync(this MpvPlayer player, FileItem file, OpenMode action = OpenMode.Replace)
        {
            return Task.Run(() => player.Open(file, action));
        }

        public static Task OpenAsync(this MpvPlayer player, IReadOnlyList<FileItem> files, OpenMode action = OpenMode.Replace)
        {
            return Task.Run(() => player.Open(files, action));
        }

        public static Task OpenBdAsync(this MpvPlayer player, string path)
        {
            return player.OpenBluRayAsync(path);
        }

        /// <summary>
        /// Opens a Blu-ray disc: one disc, its main title, in one loadfile.
        ///
        /// <para><b>Why not SetDiscPath + <c>loadfile bd://</c>.</b> That pair
        /// writes <c>bluray-device</c> as a persistent property and only then
        /// asks mpv to load. The write outlives the load, so the device belongs
        /// to the player rather than to the disc: whatever the next file is -
        /// another disc, a plain MKV, a URL - it is loaded while the previous
        /// disc's device is still set. Measured against the installed core: the
        /// property survives <c>stop</c>, and a second disc opened in the same
        /// instance failed with "unrecognized file format" because libbluray was
        /// still pointed at the first one.</para>
        ///
        /// <para><b>What replaces it.</b> The device rides on the loadfile
        /// command as a per-file option, which mpv documents as being restored
        /// when that file ends. So the device has exactly the lifetime of the
        /// disc it belongs to, two discs in a row cannot see each other's device,
        /// and nothing has to be unwound on failure or on a switch to a plain
        /// file.</para>
        ///
        /// <para><b><c>bd://longest</c>, not <c>bd://</c>.</b> The installed core
        /// resolves both to the longest title, but <c>longest</c> states the
        /// intent instead of relying on the default.</para>
        ///
        /// <para><b>Quoting.</b> The option list is comma-separated, so a disc
        /// path containing a comma is truncated at it - measured, and it is the
        /// difference between playing and "couldn't open Blu-ray device". The
        /// value is therefore always double-quoted, which mpv honours for both a
        /// plain path and one with a comma in it.</para>
        /// </summary>
        /// <param name="player">The player to load into.</param>
        /// <param name="path">A disc root directory, a <c>BDMV</c> directory, or an image file.</param>
        /// <param name="edition">
        /// Which title to start with. Null or negative means "let mpv pick"
        /// (<c>edition=auto</c>), which is the main-title behaviour. A 0-based
        /// index selects that title.
        ///
        /// The title is selected HERE rather than by setting the <c>edition</c>
        /// property after the fact. Setting the property was measured to change
        /// the title inside libbluray without reloading it: the duration, chapter
        /// list and picture all stayed on the old title. It also leaves a sticky
        /// <c>bluray-title</c> behind, and the next disc opened in the same
        /// player then fails with "Couldn't start title 'N'" if it has fewer
        /// titles. A per-file option has neither problem.
        /// </param>
        public static Task OpenBluRayAsync(this MpvPlayer player, string path, int? edition = null)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return Task.CompletedTask;
            }

            // The argv is built by BluRayDisc so the quoting, the per-file option
            // and the title selection live in one place that is unit-tested
            // without a player; this method only hands it to mpv.
            var argv = BluRayDisc.LoadFileArguments(path, edition);

            return Task.Run(() =>
            {
                player.Command(new List<string>(argv));
            });
        }

        public static Task OpenDvdAsync(this MpvPlayer player, string path)
        {
            return Task.Run(() =>
            {
                player.SetDiscPath(DiscType.Dvd, path);
                player.Command(["osd-auto", "loadfile", "dvd://"]);
            });
        }

        public static Task OpenDvdaAsync(this MpvPlayer player, string path)
        {
            return Task.Run(() =>
            {
                player.SetDiscPath(DiscType.Dvda, path);
                player.Command(["osd-auto", "loadfile", "dvda://"]);
            });
        }

        public static Task OpenCddaAsync(this MpvPlayer player, string path)
        {
            return Task.Run(() =>
            {
                player.SetDiscPath(DiscType.Cdda, path);
                player.Command(["osd-auto", "loadfile", "cdda://"]);
            });
        }

        /// <summary>
        /// Runs one command given as separate arguments -- "screenshot",
        /// "video" -- not a command line.
        ///
        /// This used to be an overload of <see cref="RunCommandAsync(MpvPlayer,
        /// string)"/> and the two were indistinguishable for a List of strings:
        /// the startup batch passed whole lines here and every one of them was
        /// rejected, silently. The distinct name is the fix: a caller holding
        /// command LINES can no longer pass them to the argv path by accident.
        /// </summary>
        public static async ValueTask CommandArgsAsync(this MpvPlayer player, IList<string> args)
        {
            if (args?.Count > 0)
            {
                await Task.Run(() => player.Command(args));
            }
        }

        public static async ValueTask RunCommandAsync(this MpvPlayer player, string cmd)
        {
            if (!string.IsNullOrEmpty(cmd))
            {
                await Task.Run(() => player.CommandString(cmd));
            }
        }

        private static bool IsSubtitleFile(string path, IReadOnlyList<string> extensions)
        {
            if (string.IsNullOrEmpty(path) || extensions is null || extensions.Count == 0)
            {
                return false;
            }

            var ext = Path.GetExtension(path)?.TrimStart('.');
            if (string.IsNullOrEmpty(ext))
            {
                return false;
            }

            foreach (var item in extensions)
            {
                if (string.Equals(item, ext, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

    /// <summary>Fork convenience overload: native Command only takes a single IVector<string>;
    /// fork callers historically passed multiple scalar arguments. This wraps them into the
    /// single vector the native side expects, preserving all 48 QuickControlPanel call sites.</summary>
    public static void Command(this MpvPlayer player, params string[] args)
    {
        var vec = new System.Collections.Generic.List<string>(args.Length);
        for (int i = 0; i < args.Length; i++)
        {
            vec.Add(args[i] ?? string.Empty);
        }
        player.Command(vec);
    }
    }
}