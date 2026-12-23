using mpv_winui.Domains.Settings;
using mpv_winui.Domains.Components;
using Kind = mpv_winui.Domains.Settings.ComponentCenterUiModel.ActionKind;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Domains.Settings.Shell;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;

namespace mpv_conf_test;

/// <summary>
/// UI19 regressions for the configuration &amp; tools secondary pages and the
/// component centre's pure display/layout rules. No fixture touches a real
/// config, a component runtime or a window.
/// </summary>
[TestFixture]
public sealed class SettingsUi19Tests
{
    [Test]
    public void ComponentActionsRequireAUsableSourceAndPreserveLocalManagement()
    {
        var source = new ComponentDefinition
        {
            Id = "anime4k", Kind = "shader", Adapter = "anime4k", Version = "2",
            Payloads = [new ComponentPayload()],
        };
        var job = new ComponentJob();
        var row = new ComponentRow(source, new(ComponentInstallStatus.NotInstalled, null, ""), new(), true);
        ComponentCenterUiModel.Actions Read(string? reason = null) =>
            ComponentCenterUiModel.ActionsFor(row, job, reason);
        Assert.That(Read().Primary, Is.EqualTo(Kind.Install));
        Assert.That(Read("unsupported platform").Primary, Is.EqualTo(Kind.Settings));
        Assert.That(Read().CanRemove, Is.False);
        job.NeedsRetry = true;
        Assert.That(Read().Primary, Is.EqualTo(Kind.Retry));
        job.NeedsRetry = false;
        row = row with { Inspection = new(ComponentInstallStatus.Damaged, null, "missing") };
        Assert.That(Read().Primary, Is.EqualTo(Kind.Repair));
        var local = new ComponentInstallation { Definition = new ComponentDefinition { Version = "1" } };
        row = row with { Inspection = new(ComponentInstallStatus.Installed, local, "") };
        Assert.That(Read().Primary, Is.EqualTo(Kind.Settings));
        Assert.That(Read().Maintenance, Is.EqualTo(Kind.Update));
        local.Definition.Version = "2";
        Assert.That(Read().Maintenance, Is.EqualTo(Kind.Repair));
        row = row with { InCatalog = false };
        Assert.That(Read().CanRemove, Is.True);
        Assert.That(Read().Maintenance, Is.Null);
        using var cancellation = new System.Threading.CancellationTokenSource();
        job.Cancellation = cancellation;
        Assert.That(Read().Primary, Is.EqualTo(Kind.Cancel));
        Assert.That(Read().CanRemove, Is.False);
    }

    [TestCase("", true)]
    [TestCase(" https://example.org/files/ ", true)]
    [TestCase("invalid-example", false)]
    [TestCase("http://example.org/", false)]
    [TestCase("https://name@example.org/", false)]
    [TestCase("https://example.org/#part", false)]
    public void MirrorEditsMatchRuntimeSourceRules(string value, bool expected) =>
        Assert.That(ComponentCenterUiModel.ValidSource(value), Is.EqualTo(expected));

    [TestCase("EnableDebugLog", "tools-diagnostics")]
    [TestCase("TestMpvCommandLog", "tools-diagnostics")]
    [TestCase("ActionExportConfig", "tools-config")]
    [TestCase("ActionImportConfig", "tools-config")]
    [TestCase("ActionOpenMpvConf", "tools-config")]
    [TestCase("InputIpcServer", "tools-config")]
    [TestCase("ComponentCenter", "SectionComponents")]
    public void ToolsRowsProjectToStableNonLocalizedAddresses(string key, string expected)
    {
        Assert.That(SettingsBrowsePages.GroupOverride("tools", key, "SectionSection"), Is.EqualTo(expected));
        Assert.That(expected, Does.Not.Contain("配置"));
    }

    [Test]
    public void ToolsPagesKeepTheThreeWholeCardsWithTheirOriginalKeySets()
    {
        var rows = new List<SettingsBrowseRow>
        {
            new("ComponentCenter", "SectionComponents", "组件", false, true),
            new("EnableDebugLog", SettingsBrowsePages.ToolsDiagnosticsPage, "诊断", false),
            new("TestMpvCommandLog", SettingsBrowsePages.ToolsDiagnosticsPage, "诊断", false),
            new("ActionExportConfig", SettingsBrowsePages.ToolsConfigPage, "配置", false),
            new("ActionImportConfig", SettingsBrowsePages.ToolsConfigPage, "配置", false),
            new("ActionOpenMpvConf", SettingsBrowsePages.ToolsConfigPage, "配置", false),
            new("InputIpcServer", SettingsBrowsePages.ToolsConfigPage, "配置", false),
        };
        var pages = SettingsBrowsePages.Build(rows);

        Assert.That(pages.Select(page => page.Address), Is.EqualTo(new[]
        {
            "SectionComponents", SettingsBrowsePages.ToolsDiagnosticsPage, SettingsBrowsePages.ToolsConfigPage,
        }));
        Assert.That(pages.Select(page => page.Caption), Is.EqualTo(new[] { "组件", "诊断", "配置" }));
        Assert.That(pages.Select(page => page.Keys.Count), Is.EqualTo(new[] { 1, 2, 4 }));
        Assert.That(pages.SelectMany(page => page.Keys), Is.EquivalentTo(rows.Select(row => row.Key)),
            "every tools row must appear on exactly one secondary page");

        var config = SettingsRouting.PageFor(pages, SettingsBrowsePages.ToolsConfigPage)!;
        var diagnostics = SettingsRouting.PageFor(pages, SettingsBrowsePages.ToolsDiagnosticsPage)!;
        var components = SettingsRouting.PageFor(pages, SettingsComponentCenter.PageKey)!;

        Assert.Multiple(() =>
        {
            Assert.That(SettingsRouting.PageFor(pages, "配置"), Is.SameAs(config),
                "a legacy localized caption must still resolve to the redesigned configuration page");
            Assert.That(SettingsRouting.PageFor(pages, "诊断"), Is.SameAs(diagnostics));
            Assert.That(SettingsRouting.PageFor(pages, "ActionExportConfig"), Is.SameAs(config));
            Assert.That(SettingsRouting.PageFor(pages, "EnableDebugLog"), Is.SameAs(diagnostics));
            Assert.That(SettingsRouting.PageFor(pages, "ComponentCenter"), Is.SameAs(components));
        });
    }

    [Test]
    public void FlowLayoutWrapsActionsInsteadOfClippingThem()
    {
        var items = new List<FlowSize>
        {
            new(120, 32),
            new(100, 32),
            new(80, 32),
        };

        var wrapped = FlowLayout.Arrange(items, 230, horizontalSpacing: 8, verticalSpacing: 6);

        Assert.Multiple(() =>
        {
            Assert.That(wrapped.Rects[0], Is.EqualTo(new FlowRect(0, 0, 120, 32)));
            Assert.That(wrapped.Rects[1], Is.EqualTo(new FlowRect(128, 0, 100, 32)));
            Assert.That(wrapped.Rects[2], Is.EqualTo(new FlowRect(0, 38, 80, 32)),
                "the third button must move to the second line instead of overflowing 230");
            Assert.That(wrapped.Height, Is.EqualTo(70));
            Assert.That(wrapped.Width, Is.LessThanOrEqualTo(230));
        });
    }

    [Test]
    public void FlowLayoutHandlesUnconstrainedAndEmptyRows()
    {
        var singleLine = FlowLayout.Arrange(new List<FlowSize> { new(70, 30), new(90, 30) },
            double.PositiveInfinity, 8, 8);
        Assert.That(singleLine.Rects.Select(rect => rect.X), Is.EqualTo(new[] { 0d, 78d }));
        Assert.That(singleLine.Width, Is.EqualTo(168), "trailing spacing is not part of the width");
        Assert.That(singleLine.Height, Is.EqualTo(30));

        var empty = FlowLayout.Arrange(new List<FlowSize>(), 300, 8, 8);
        Assert.That(empty.Rects, Is.Empty);
        Assert.That(empty.Width, Is.EqualTo(0));
        Assert.That(empty.Height, Is.EqualTo(0));
    }

    [Test]
    public void ProgressPercentIsBoundedAndIndeterminateStagesStayTextOnly()
    {
        Assert.That(ComponentCenterUiModel.ProgressPercent(50, 200), Is.EqualTo(25));
        Assert.That(ComponentCenterUiModel.ProgressPercent(500, 200), Is.EqualTo(100));
        Assert.That(ComponentCenterUiModel.ProgressPercent(10, 0), Is.EqualTo(0));

        Assert.That(ComponentCenterUiModel.ProgressStatus(
                "Downloading", 50, 200, "正在下载", "正在校验", "正在安装"),
            Is.EqualTo("正在下载 25%"));
        Assert.That(ComponentCenterUiModel.ProgressStatus(
                "Verifying", 0, 0, "正在下载", "正在校验", "正在安装"),
            Is.EqualTo("正在校验"),
            "a stage without a known total must not claim 0%");
        Assert.That(ComponentCenterUiModel.ProgressStatus(
                "Waiting", 0, 0, "正在下载", "正在校验", "正在安装"),
            Is.EqualTo("正在安装"));
    }

    [Test]
    public void TerminalSuccessMessagesAreSuppressedButErrorsAndCancelStayVisible()
    {
        Assert.That(ComponentCenterUiModel.VisibleJobMessage("已安装", needsRetry: false), Is.Null,
            "a finished install sentence must not remain under a card");
        Assert.That(ComponentCenterUiModel.VisibleJobMessage("已卸载，预设与参数已保留", needsRetry: false), Is.Null);
        Assert.That(ComponentCenterUiModel.VisibleJobMessage("下载校验失败：SHA-256 不一致", needsRetry: true),
            Is.EqualTo("下载校验失败：SHA-256 不一致"));
        Assert.That(ComponentCenterUiModel.VisibleJobMessage("已取消，可以重试", needsRetry: true),
            Is.EqualTo("已取消，可以重试"));
        Assert.That(ComponentCenterUiModel.VisibleJobMessage("  ", needsRetry: true), Is.Null);
    }
}
