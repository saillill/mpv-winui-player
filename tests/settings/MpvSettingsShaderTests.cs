using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace mpv_settings_test;

// Exercise the mapping that ships in the built app, without starting WinUI or
// touching its settings store. Build the app first, then run tests/settings.
// Kept separate from tests/conf so that its portable CI run needs no WinUI build.
[TestFixture]
[Platform("Win")]
public class MpvSettingsShaderTests
{
    private Type _settings = null!;
    private string _appDirectory = null!;
    private Func<AssemblyLoadContext, AssemblyName, Assembly?> _resolve = null!;

    [OneTimeSetUp]
    public void LoadBuiltApplicationMapping()
    {
        var root = new DirectoryInfo(SourceDirectory());
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "build.ps1")))
        {
            root = root.Parent;
        }
        Assert.That(root, Is.Not.Null, "Cannot locate the repository root.");
        var configuration = typeof(MpvSettingsShaderTests).Assembly
            .GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        var platform = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "ARM64" : "x64";
        var directory = Path.Combine(root!.FullName, "src", "mpvw-app", "bin", platform,
            configuration, "net10.0-windows10.0.26100.0", platform == "ARM64" ? "win-arm64" : "win-x64");
        _appDirectory = directory;
        NativeLibrary.SetDllImportResolver(typeof(MpvSettingsShaderTests).Assembly,
            (name, _, _) => name == "mpv-2.dll"
                ? NativeLibrary.Load(Path.Combine(_appDirectory, name)) : IntPtr.Zero);
        var app = Path.Combine(directory, "mpvw.dll");
        Assert.That(File.Exists(app), Is.True, "Build the application before running its mapping tests: " + app);
        _resolve = (_, name) =>
        {
            var candidate = Path.Combine(directory, name.Name + ".dll");
            return File.Exists(candidate) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate) : null;
        };
        AssemblyLoadContext.Default.Resolving += _resolve;
        _settings = AssemblyLoadContext.Default.LoadFromAssemblyPath(app)
            .GetType("mpv_winui.Domains.MpvConf.MpvSettings", throwOnError: true)!;
    }

    [OneTimeTearDown]
    public void ReleaseResolver() => AssemblyLoadContext.Default.Resolving -= _resolve;

    [TestCase("")]
    [TestCase("  ; ; ")]
    [TestCase("!C:/off.glsl; !C:/also-off.glsl")]
    public void EmptyOrDisabledListEmitsAnExplicitClear(string value)
    {
        Assert.That(Invoke("ToCommand", "GlslShaders", value),
            Is.EqualTo("change-list glsl-shaders clr \"\""));
    }

    [TestCase(" C:/first.glsl;!C:/off.glsl;C:/last.glsl ",
        "no-osd set glsl-shaders \"C:/first.glsl;C:/last.glsl\"")]
    [TestCase(@"C:\shader folder\first.glsl;D:\第二.glsl",
        "no-osd set glsl-shaders \"C:\\\\shader folder\\\\first.glsl;D:\\\\第二.glsl\"")]
    public void EnabledListPreservesOrderAndQuotesPaths(string value, string expected)
    {
        Assert.That(Invoke("ToCommand", "GlslShaders", value), Is.EqualTo(expected));
    }

    [TestCase("", null)]
    [TestCase("  ", null)]
    [TestCase("C:/extra.glsl;D:/other.glsl", "glsl-shaders-append=\"C:/extra.glsl;D:/other.glsl\"")]
    public void StartupExtrasArePersistedWithoutAnInvalidRuntimeSet(string value, string? expectedLine)
    {
        Assert.Multiple(() =>
        {
            Assert.That(Invoke("ToCommand", "GlslShadersAppend", value), Is.Null);
            Assert.That(Invoke("ToConfLine", "GlslShadersAppend", value), Is.EqualTo(expectedLine));
        });
    }

    [TestCase("")]
    [TestCase(" ; ")]
    [TestCase("!C:/off.glsl")]
    public void ClearingTheListLeavesZeroNativePathEntries(string value)
    {
        var player = mpv_create();
        Assert.That(player, Is.Not.EqualTo(IntPtr.Zero));
        try
        {
            foreach (var option in new[] { ("config", "no"), ("load-scripts", "no"), ("vo", "null"), ("ao", "null"), ("terminal", "no") })
            {
                Assert.That(mpv_set_option_string(player, option.Item1, option.Item2), Is.Zero);
            }
            Assert.That(mpv_initialize(player), Is.Zero);
            Assert.That(mpv_command_string(player, "set glsl-shaders C:/original.glsl"), Is.Zero);
            Assert.That(mpv_command_string(player, Invoke("ToCommand", "GlslShaders", value)!), Is.Zero);
            Assert.That(mpv_get_property(player, "glsl-shaders", 6, out var node), Is.Zero);
            try
            {
                Assert.That(node.Format, Is.EqualTo(7)); // MPV_FORMAT_NODE_ARRAY
                Assert.That(node.Value == IntPtr.Zero ? 0 : Marshal.ReadInt32(node.Value), Is.Zero,
                    "The list must be [], not a list containing one empty filename.");
            }
            finally
            {
                mpv_free_node_contents(ref node);
            }
        }
        finally
        {
            mpv_terminate_destroy(player);
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct MpvNode
    {
        [FieldOffset(0)] public IntPtr Value;
        [FieldOffset(8)] public int Format;
    }

    [DllImport("mpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mpv_create();
    [DllImport("mpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_set_option_string(IntPtr player, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport("mpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_initialize(IntPtr player);
    [DllImport("mpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_command_string(IntPtr player, [MarshalAs(UnmanagedType.LPUTF8Str)] string command);
    [DllImport("mpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_get_property(IntPtr player, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int format, out MpvNode node);
    [DllImport("mpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mpv_free_node_contents(ref MpvNode node);
    [DllImport("mpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mpv_terminate_destroy(IntPtr player);

    private static string SourceDirectory([CallerFilePath] string source = "") => Path.GetDirectoryName(source)!;

    private string? Invoke(string method, string key, string value) =>
        (string?)_settings.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, [key, value]);
}
