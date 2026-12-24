using mpv_winui.Domains.Playlist;
using NUnit.Framework;

[TestFixture]
public class PlaylistNamePolicyTests
{
    [Test]
    public void EmptyNamesAreMissing()
    {
        Assert.That(PlaylistNamePolicy.Classify(null, null, []), Is.EqualTo(PlaylistNameIssue.Missing));
        Assert.That(PlaylistNamePolicy.Classify("", null, []), Is.EqualTo(PlaylistNameIssue.Missing));
        Assert.That(PlaylistNamePolicy.Classify("   ", null, []), Is.EqualTo(PlaylistNameIssue.Missing));
    }

    [Test]
    public void FileNameRulesAreIllegal()
    {
        foreach (var bad in new[] { "a/b", "a:b", " padded", "padded ", "ends.", "CON", "COM1" })
        {
            Assert.That(
                PlaylistNamePolicy.Classify(bad, null, []),
                Is.EqualTo(PlaylistNameIssue.Illegal), bad);
        }
    }

    [Test]
    public void ExistingNamesAreTakenIgnoringCase()
    {
        Assert.That(
            PlaylistNamePolicy.Classify("autumn", null, ["Autumn", "Work"]),
            Is.EqualTo(PlaylistNameIssue.Taken));
        Assert.That(
            PlaylistNamePolicy.Classify("Autumn", null, ["Autumn", "Work"]),
            Is.EqualTo(PlaylistNameIssue.Taken));
    }

    [Test]
    public void RenameAllowsTheSameListAndCaseOnlyChanges()
    {
        Assert.That(
            PlaylistNamePolicy.Classify("work", "Work", ["Work", "Other"]),
            Is.EqualTo(PlaylistNameIssue.None));
        Assert.That(
            PlaylistNamePolicy.Classify("Work", "Work", ["Work", "Other"]),
            Is.EqualTo(PlaylistNameIssue.None));
        Assert.That(
            PlaylistNamePolicy.Classify("other", "Work", ["Work", "Other"]),
            Is.EqualTo(PlaylistNameIssue.Taken));
    }

    [Test]
    public void NextAvailableNameSkipsTakenNamesIgnoringCase()
    {
        Assert.That(
            PlaylistNamePolicy.NextAvailableName("New playlist", []),
            Is.EqualTo("New playlist"));
        Assert.That(
            PlaylistNamePolicy.NextAvailableName("New playlist", ["new PLAYLIST", "New playlist (2)"]),
            Is.EqualTo("New playlist (3)"));
    }
}
