using mpv_winui.Domains.MpvConf;

namespace mpv_conf_test;

[TestFixture]
public class ManagedScreenshotPolicyTests
{
    [TestCase("screenshot-template", "%F-%P", "MPV-%P-N%n", true)]
    [TestCase("screenshot-template", "MPV-%P-N%n", "MPV-%P-N%n", false)]
    [TestCase("screenshot-format", "jpg", "png", true)]
    [TestCase("screenshot-jpeg-quality", "95", "90", true)]
    [TestCase("screenshot-png-compression", "4", "4", false)]
    public void NonDefaultScreenshotValuesNeedAManagedOverride(
        string option, string desired, string body, bool expected)
    {
        Assert.That(
            ManagedScreenshotPolicy.RequiresManagedOverride(option, desired, body),
            Is.EqualTo(expected));
    }

    [Test]
    public void OtherBodyOwnedOptionsKeepTheirExistingBehaviour()
    {
        Assert.That(
            ManagedScreenshotPolicy.RequiresManagedOverride("volume-max", "80", "100"),
            Is.False);
    }

    [Test]
    public void MissingBodyValueDoesNotClaimAnOverride()
    {
        Assert.That(
            ManagedScreenshotPolicy.RequiresManagedOverride("screenshot-template", "%F-%P", null),
            Is.False);
    }
}
