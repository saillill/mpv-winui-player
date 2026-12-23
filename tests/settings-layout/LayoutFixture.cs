using mpv_winui.Domains.Settings.Controls;

namespace mp_layout_test;

/// <summary>
/// A small but structurally faithful slice of the option tree. The rows have
/// the same fields the real BuildSettings pass supplies: stable category c1
/// captions, stable section ids, and a few unfiled rows. Rebuilding means
/// constructing fresh rows (as BuildSettings does) and running the real
/// ApplySectionLayout + ApplyLayout passes over them.
/// </summary>
internal static class LayoutFixture
{
    internal const string Program = "Program";
    internal const string Video = "Video";
    internal const string Subtitles = "Subtitles";
    internal const string Audio = "Audio";

    internal static List<Option> BuildFreshOptions()
    {
        var rows = new List<Option>();

        void Add(string key, string label, string category, string? section, string? sectionId)
        {
            rows.Add(new Option
            {
                Key = key,
                Label = label,
                Category = category,
                Section = section,
                SectionId = sectionId,
                IsVisible = true,
            });
        }

        var program = "Program behavior";
        const string programId = "SectionProgramBehavior";
        Add("P1", "Start mode", Program, program, programId);
        Add("P2", "Log level", Program, program, programId);
        Add("P3", "Check for updates", Program, program, programId);

        var decode = "Video decode";
        const string decodeId = "SectionVideoDecode";
        var image = "Video image";
        const string imageId = "SectionVideoImage";
        Add("V1", "Hardware decoding", Video, decode, decodeId);
        Add("V2", "Interpolation", Video, decode, decodeId);
        Add("V3", "Brightness", Video, image, imageId);
        Add("V4", "Contrast", Video, image, imageId);
        Add("V5", "Gamma", Video, image, imageId);
        Add("VU", "Unfiled video row", Video, null, null);

        var style = "Subtitle style";
        const string styleId = "SectionSubtitleStyle";
        Add("S1", "Subtitle font size", Subtitles, style, styleId);
        Add("S2", "Subtitle colour", Subtitles, style, styleId);
        Add("S3", "Subtitle position", Subtitles, style, styleId);

        var output = "Audio output";
        const string outputId = "SectionAudioOutput";
        Add("A1", "Volume", Audio, output, outputId);
        Add("A2", "Audio device", Audio, output, outputId);

        return rows;
    }

    internal static string[] Keys(IEnumerable<Option> options) => options.Select(o => o.Key).ToArray();

    internal static string[] KeysOfCategory(IEnumerable<Option> options, string category) =>
        options.Where(o => o.Category == category).Select(o => o.Key).ToArray();

    internal static string[] SectionIds(IEnumerable<Option> options) =>
        options.Where(o => o.SectionId is not null).Select(o => o.SectionId!).Distinct(StringComparer.Ordinal).ToArray();
}
