namespace mpv_winui.Platform.FileSystem
{
    public class AppData
    {
        private static readonly Lazy<AppData> _lazy = new(() => new AppData());

        public static AppData Current => _lazy.Value;

        public static string Root { get; set; } = Path.Combine(Path.GetTempPath(), "mpv-winui-test-appdata");

        public string ResolveLocalData(string path)
        {
            return Path.Combine(Root, path);
        }

        /// <summary>
        /// The mpv config directory, as a plain path.
        ///
        /// <para>The real class derives this from the ApplicationData root it
        /// resolved; the stub derives it from the root it was told to use, so a
        /// store that takes this path through a constructor default still points
        /// at the temp directory rather than at the user's profile. The two
        /// must agree on the folder name — <c>mpv</c> — because a scene file
        /// written here is read back by a store built on the real class.</para>
        /// </summary>
        public string MpvConfigDirectory => Path.Combine(Root, "mpv");
    }
}