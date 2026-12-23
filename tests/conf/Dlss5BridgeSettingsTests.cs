using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Playback;
using NUnit.Framework;
using System;
using System.IO;

namespace mpv_conf_test;

/// <summary>
/// The DLSS 5 settings file: the values it is supposed to remember, the ones it
/// must not persist, and the failures it has to survive.
///
/// <para>**Why this test exists.** The app publishes AOT/trimmed, where
/// reflection-based <c>JsonSerializer</c> calls throw
/// <c>InvalidOperationException</c> (0x80131509). H12 round 17 measured exactly
/// that exception escaping the failure path's dispatcher callback and killing
/// the player after the helper died. The type now names a generated context; a
/// round trip here fails if the file changes shape, if the context stops being
/// used, or if a corrupt/inaccessible file starts throwing instead of falling
/// back to defaults.</para>
/// </summary>
[TestFixture]
public sealed class Dlss5BridgeSettingsTests
{
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _path = Path.Combine(Path.GetTempPath(), "mpvw-dlss5-settings-" + Guid.NewGuid().ToString("N") + ".json");
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            if (File.Exists(_path))
            {
                File.Delete(_path);
            }
        }
        catch (IOException)
        {
            // The test's own file; a reader still holding it does not fail the assertion.
        }
    }

    [Test]
    public void SaveThenLoadKeepsTheRuntimeFolderStrengthAndRate()
    {
        var written = new Dlss5BridgeSettings
        {
            RuntimeFolder = @"C:\Apps\mpvw\dlss5-host",
            Strength = 25,
            FramesPerSecond = 30,
        };

        written.Save(_path);
        var read = Dlss5BridgeSettings.Load(_path);

        Assert.Multiple(() =>
        {
            Assert.That(File.Exists(_path), Is.True, "Save did not write the file");
            Assert.That(read.RuntimeFolder, Is.EqualTo(written.RuntimeFolder));
            Assert.That(read.Strength, Is.EqualTo(25));
            Assert.That(read.FramesPerSecond, Is.EqualTo(30));
        });
    }

    [Test]
    public void TheSessionOnlySwitchIsNeverWrittenToDisk()
    {
        var settings = new Dlss5BridgeSettings { Enabled = true };

        settings.Save(_path);
        var json = File.ReadAllText(_path);

        Assert.Multiple(() =>
        {
            Assert.That(json, Does.Not.Contain("Enabled"),
                        "an 'on' switch persisted to disk would outlive its verification");
            Assert.That(Dlss5BridgeSettings.Load(_path).Enabled, Is.False);
        });
    }

    [Test]
    public void AMissingFileLoadsDefaultsInsteadOfThrowing()
    {
        var missing = Path.Combine(Path.GetTempPath(), "mpvw-dlss5-missing-" + Guid.NewGuid().ToString("N") + ".json");

        var settings = Dlss5BridgeSettings.Load(missing);

        Assert.Multiple(() =>
        {
            Assert.That(settings.RuntimeFolder, Is.Empty);
            Assert.That(settings.Strength, Is.EqualTo(100));
            Assert.That(settings.FramesPerSecond, Is.EqualTo(24));
            Assert.That(File.Exists(missing), Is.False, "Load must not create the file");
        });
    }

    [Test]
    public void CorruptJsonLoadsDefaultsInsteadOfThrowing()
    {
        File.WriteAllText(_path, "{ this is not json");

        var settings = Dlss5BridgeSettings.Load(_path);

        Assert.That(settings.Strength, Is.EqualTo(100));
        Assert.That(settings.FramesPerSecond, Is.EqualTo(24));
    }

    [Test]
    public void OutOfRangeValuesAreClampedOnRead()
    {
        File.WriteAllText(_path, "{\"RuntimeFolder\":\"\",\"Strength\":900,\"FramesPerSecond\":900}");

        var settings = Dlss5BridgeSettings.Load(_path);

        Assert.Multiple(() =>
        {
            Assert.That(settings.Strength, Is.EqualTo(100));
            Assert.That(settings.FramesPerSecond,
                        Is.InRange(Dlss5BridgeSupport.MinimumFrameRate, Dlss5BridgeSupport.MaximumFrameRate));
        });
    }

    [Test]
    public void AnUnwritablePathIsReportedNotThrown()
    {
        var directoryAsFile = Path.Combine(Path.GetTempPath(), "mpvw-dlss5-dir-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directoryAsFile);

        try
        {
            Assert.That(() => new Dlss5BridgeSettings().Save(directoryAsFile), Throws.Nothing,
                        "a preference write must never take the player down");
        }
        finally
        {
            Directory.Delete(directoryAsFile, recursive: true);
        }
    }
}
