using mpv_winui.Domains.Menu.Scene;
using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

/// <summary>
/// The three states a surface's callback can return.
///
/// <para>This exists because of a defect nothing else could see. All four scene
/// menus rendered every entry greyed out and unclickable on the installed build,
/// while the planner tests, the store tests, the checkers and the build were all
/// green: the entries were planned correctly and then marked
/// <c>Enabled = false</c> by the one line that describes "normal".</para>
///
/// <para>The cause is a C# rule that is easy to get wrong and silent when you do:
/// a record struct has an implicit parameterless constructor that zeroes every
/// field and does <em>not</em> apply the positional parameters' defaults.
/// <c>Shown =&gt; new()</c> therefore meant <c>Enabled = false</c> even though the
/// record declares <c>Enabled = true</c>. These tests assert the values, not the
/// syntax, so any future spelling that gets it wrong fails here.</para>
/// </summary>
[TestFixture]
public class SceneItemStateTests
{
    [Test]
    public void Shown_IsEnabled_AndNotHidden()
    {
        var state = SceneItemState.Shown;

        Assert.That(state.Enabled, Is.True,
            "a normal entry must be clickable; this is the value the four menus render");
        Assert.That(state.Hidden, Is.False);
        Assert.That(state.Checked, Is.False);
        Assert.That(state.Reason, Is.Null);
    }

    /// <summary>
    /// The defect itself, stated as the rule it broke. A bare <c>new()</c> on
    /// this type is not "the default state" in the sense the menus need; if a
    /// future edit reintroduces it anywhere that builds a normal state, this
    /// pins down what goes wrong.
    /// </summary>
    [Test]
    public void ParameterlessConstruction_DoesNotEqualShown()
    {
        var zeroed = new SceneItemState();

        Assert.That(zeroed.Enabled, Is.False,
            "record-struct new() zeroes fields and ignores the Enabled = true default");
        Assert.That(zeroed, Is.Not.EqualTo(SceneItemState.Shown));
    }

    [Test]
    public void Disabled_IsNotEnabled_AndCarriesItsReason()
    {
        var state = SceneItemState.Disabled("glsl-shaders is managed by a manual entry.");

        Assert.That(state.Enabled, Is.False);
        Assert.That(state.Hidden, Is.False, "disabled is shown-and-dead, not hidden");
        Assert.That(state.Reason, Is.EqualTo("glsl-shaders is managed by a manual entry."));
    }

    [Test]
    public void Disabled_WithoutReason_StillDisables()
    {
        var state = SceneItemState.Disabled();

        Assert.That(state.Enabled, Is.False);
        Assert.That(state.Reason, Is.Null);
    }

    [Test]
    public void Hide_IsHidden_AndEnabledIsIrrelevant()
    {
        var state = SceneItemState.Hide;

        Assert.That(state.Hidden, Is.True);
        Assert.That(state.Enabled, Is.True,
            "hidden means 'do not draw it'; the surface never reads Enabled for it");
    }

    /// <summary>
    /// The three states must stay distinguishable, because the surfaces branch
    /// on exactly these differences: hidden (drop), disabled (grey), shown.
    /// </summary>
    [Test]
    public void TheThreeStates_AreDistinct()
    {
        Assert.That(SceneItemState.Shown, Is.Not.EqualTo(SceneItemState.Hide));
        Assert.That(SceneItemState.Shown, Is.Not.EqualTo(SceneItemState.Disabled()));
        Assert.That(SceneItemState.Hide, Is.Not.EqualTo(SceneItemState.Disabled()));
    }
}
