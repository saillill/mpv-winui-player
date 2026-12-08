using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Components;

public sealed record ComponentPreset(
    string Id,
    string Name,
    string Description,
    IReadOnlyList<string> Files);

/// <summary>Application-owned adapters; catalog updates cannot redefine model parameters or presets.</summary>
public static class ComponentAdapters
{
    public const string Anime4KCompatibility = "For anime sources; not intended for native 4K content.";
    public const string FsrcnnxCompatibility = "Runs only when output width and height are both more than 1.3 times the input.";
    public const string LyricRuntimeId = "whisper-lyrics-runtime";
    public const string LyricBaseModelId = "whisper-lyrics-base";
    public const string LyricSmallModelId = "whisper-lyrics-small";
    public const string WebResolverId = "yt-dlp";
    internal const string WebResolverExecutable = "yt-dlp.exe";
    private const string LyricModelAdapter = "whisper-lyrics-model";
    internal const string FfmpegExecutable = "ffmpeg-8.1.2-essentials_build/bin/ffmpeg.exe";
    internal const string WhisperExecutable = "Release/whisper-cli.exe";

    private static readonly IReadOnlyDictionary<string, string> LyricRuntimeFiles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [FfmpegExecutable] = "1326dde4c84ff1f96fe6b8916c5bed29e163e9b5dccf995f6f3db069d143ec5e",
        [WhisperExecutable] = "0ff971e410240a0b97117432d771245698f376e06105c011959d2bfc4bb23311",
        ["Release/ggml-base.dll"] = "61c9c57f49f380896ed54ed3f71735e10a2d986f482c2b0a55e72b47f731b193",
        ["Release/ggml-cpu.dll"] = "eb2f1d023e51c40b27463b5ab165600eb48cb60323740f400b1b62e1c8706c56",
        ["Release/ggml.dll"] = "bcfeaf6e5b59c315fc36e290715aa7a84b22461e968543c13dfcf57df7b1b81d",
        ["Release/whisper.dll"] = "4037a6567fbb08fc7efda18e4d128a95df9c31ba171af20439d1a93b785d007e",
    };

    public static bool IsShader(ComponentDefinition definition) =>
        definition.Kind == "shader" && GetPresets(definition.Adapter).Count > 0;

    public static bool IsLyricTranscription(ComponentDefinition definition) => definition.Id switch
    {
        LyricRuntimeId => definition.Kind == "runtime" && definition.Adapter == LyricRuntimeId,
        LyricBaseModelId or LyricSmallModelId => definition.Kind == "model" && definition.Adapter == LyricModelAdapter,
        _ => false,
    };

    public static bool IsWebResolver(ComponentDefinition definition) =>
        definition.Id == WebResolverId && definition.Kind == "tool" && definition.Adapter == WebResolverId;

    public static bool RequiresAppApproval(ComponentDefinition definition) =>
        IsLyricTranscription(definition) || IsWebResolver(definition);

    public static bool SupportsInstallation(ComponentDefinition definition) =>
        IsShader(definition) || RequiresAppApproval(definition);

    internal static bool IsApprovedPackageId(string id) =>
        string.Equals(id, LyricRuntimeId, StringComparison.OrdinalIgnoreCase)
        || string.Equals(id, LyricBaseModelId, StringComparison.OrdinalIgnoreCase)
        || string.Equals(id, LyricSmallModelId, StringComparison.OrdinalIgnoreCase)
        || string.Equals(id, WebResolverId, StringComparison.OrdinalIgnoreCase);

    internal static bool HasReservedIdentity(ComponentDefinition definition) =>
        IsApprovedPackageId(definition.Id)
        || string.Equals(definition.Adapter, LyricRuntimeId, StringComparison.OrdinalIgnoreCase)
        || string.Equals(definition.Adapter, LyricModelAdapter, StringComparison.OrdinalIgnoreCase)
        || string.Equals(definition.Adapter, WebResolverId, StringComparison.OrdinalIgnoreCase);

    internal static bool IsLyricModelId(string id) => id is LyricBaseModelId or LyricSmallModelId;

    internal static IReadOnlyDictionary<string, string> ApprovedInstalledFiles(ComponentDefinition definition) =>
        definition.Id == LyricRuntimeId ? LyricRuntimeFiles
            : new Dictionary<string, string>(StringComparer.Ordinal) { [definition.Payloads.Single().FileName] = definition.Payloads.Single().Sha256 };

    // Official v4.0.1 GLSL_Instructions.md: Fast uses M/S, HQ uses VL/M.
    // These are references to unmodified upstream assets, not generated shaders.
    private static readonly IReadOnlyList<ComponentPreset> Anime4KPresets = Array.AsReadOnly(new[]
    {
        AnimePreset("mode-a-fast", "Mode A / Fast", "Restoration and upscaling.",
            "Clamp_Highlights", "Restore_CNN_M", "Upscale_CNN_x2_M",
            "AutoDownscalePre_x2", "AutoDownscalePre_x4", "Upscale_CNN_x2_S"),
        AnimePreset("mode-b-fast", "Mode B / Fast", "Soft restoration and upscaling.",
            "Clamp_Highlights", "Restore_CNN_Soft_M", "Upscale_CNN_x2_M",
            "AutoDownscalePre_x2", "AutoDownscalePre_x4", "Upscale_CNN_x2_S"),
        AnimePreset("mode-c-fast", "Mode C / Fast", "Denoising and upscaling.",
            "Clamp_Highlights", "Upscale_Denoise_CNN_x2_M",
            "AutoDownscalePre_x2", "AutoDownscalePre_x4", "Upscale_CNN_x2_S"),
        AnimePreset("mode-a-hq", "Mode A / HQ", "Restoration and upscaling with the larger network.",
            "Clamp_Highlights", "Restore_CNN_VL", "Upscale_CNN_x2_VL",
            "AutoDownscalePre_x2", "AutoDownscalePre_x4", "Upscale_CNN_x2_M"),
        AnimePreset("mode-b-hq", "Mode B / HQ", "Soft restoration and upscaling with the larger network.",
            "Clamp_Highlights", "Restore_CNN_Soft_VL", "Upscale_CNN_x2_VL",
            "AutoDownscalePre_x2", "AutoDownscalePre_x4", "Upscale_CNN_x2_M"),
        AnimePreset("mode-c-hq", "Mode C / HQ", "Denoising and upscaling with the larger network.",
            "Clamp_Highlights", "Upscale_Denoise_CNN_x2_VL",
            "AutoDownscalePre_x2", "AutoDownscalePre_x4", "Upscale_CNN_x2_M"),
    });

    private static readonly IReadOnlyList<ComponentPreset> FsrcnnxPresets = Array.AsReadOnly(new[]
    {
        new ComponentPreset("8", "8 filters", "Smaller network.",
            Array.AsReadOnly(new[] { "FSRCNNX_x2_8-0-4-1.glsl" })),
        new ComponentPreset("16", "16 filters", "Larger network.",
            Array.AsReadOnly(new[] { "FSRCNNX_x2_16-0-4-1.glsl" })),
    });

    public static IReadOnlyList<ComponentPreset> GetPresets(string adapter) => adapter switch
    {
        "anime4k" => Anime4KPresets,
        "fsrcnnx" => FsrcnnxPresets,
        _ => Array.Empty<ComponentPreset>(),
    };

    public static ComponentPreset Resolve(string adapter, string? preset)
    {
        var choices = GetPresets(adapter);
        if (choices.Count == 0)
            throw new InvalidOperationException($"Unsupported component adapter: {adapter}");

        if (string.IsNullOrEmpty(preset))
            return choices[0];

        return choices.FirstOrDefault(choice => string.Equals(choice.Id, preset, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"Unknown preset '{preset}' for component adapter '{adapter}'.");
    }

    private static ComponentPreset AnimePreset(string id, string name, string description, params string[] files) =>
        new(id, name, description, Array.AsReadOnly(Array.ConvertAll(files, file => $"Anime4K_{file}.glsl")));
}
