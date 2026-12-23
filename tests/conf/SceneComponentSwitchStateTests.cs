using mpv_winui.Domains.Menu.Scene;
using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

/// <summary>
/// What a component switch in a scene menu renders, and what it does.
///
/// <para><b>Why this fixture exists.</b> The switch is the one scene entry whose
/// state is not the surface's own, and it shipped wrong twice in the same way —
/// a control that said one thing and did another:</para>
///
/// <list type="number">
/// <item>Every switch in all four menus rendered <c>SceneItemState.Shown</c>:
/// enabled, unticked, clickable, whether or not the component existed. The
/// mapping that was meant to answer this question existed but was never called
/// from the fill path, so the menus asked the surface instead — and a surface
/// has no idea what a shader's preference is.</item>
/// <item>Once wired, the tick followed <c>Active</c> (is it in the live chain)
/// while the click wrote <c>Enabled</c> (the saved preference). On a software
/// backend, or with a file that does not trigger the shader, those differ — so
/// the entry drew unticked, and clicking it turned the preference
/// <em>off</em>.</item>
/// </list>
///
/// <para>These tests state the rules directly, so either regression fails here
/// rather than in a right-click menu nobody re-checks. They are value assertions
/// on purpose: the class under test has no I/O, no WinUI and no AppContext.</para>
/// </summary>
[TestFixture]
public class SceneComponentSwitchStateTests
{
    private const string NotRunning = "Whether a shader runs depends on the media.";

    private static SceneComponentState Installed(
        bool enabled,
        bool active,
        string? unavailableReason = null) =>
        new("anime4k", "Anime4K", Installed: true, enabled, active, unavailableReason);

    /// <summary>
    /// The rule the second defect broke: the tick is what the click writes.
    /// </summary>
    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, false)]
    public void TheTick_FollowsTheSavedPreference_WhichIsWhatTheClickWrites(bool enabled, bool active)
    {
        var state = SceneComponentSwitchState.For(Installed(enabled, active), NotRunning);

        Assert.That(state.Checked, Is.EqualTo(enabled),
            "the tick must be the preference, not the live chain state");
        Assert.That(state.Enabled, Is.True);
        Assert.That(state.Hidden, Is.False);
    }

    /// <summary>
    /// <c>Active</c> keeps its real meaning, but as wording rather than as the
    /// tick: enabled-and-not-running is reported, not drawn, so the menu never
    /// claims that switching a shader on makes it run.
    /// </summary>
    [Test]
    public void EnabledButNotInTheChain_SaysSoWithoutUnticking()
    {
        var state = SceneComponentSwitchState.For(Installed(enabled: true, active: false), NotRunning);

        Assert.That(state.Checked, Is.True, "the preference is on; the user set it on");
        Assert.That(state.Enabled, Is.True, "and they can turn it off again");
        Assert.That(state.Reason, Is.EqualTo(NotRunning));
    }

    [Test]
    public void EnabledAndRunning_SaysNothingExtra()
    {
        var state = SceneComponentSwitchState.For(Installed(enabled: true, active: true), NotRunning);

        Assert.That(state.Checked, Is.True);
        Assert.That(state.Reason, Is.Null, "no caveat to give when the shader is in the chain");
    }

    [Test]
    public void DisabledByTheUser_IsUntickedAndUnremarkable()
    {
        var state = SceneComponentSwitchState.For(Installed(enabled: false, active: false), NotRunning);

        Assert.That(state.Checked, Is.False);
        Assert.That(state.Enabled, Is.True, "switched off is a normal state, not a dead control");
        Assert.That(state.Reason, Is.Null,
            "a user who turned it off does not need to be told it is not running");
    }

    /// <summary>
    /// A hint the caller did not supply must not become an empty tooltip, which
    /// renders as a bare tooltip box.
    /// </summary>
    [Test]
    public void WithoutAHint_EnabledButNotRunning_CarriesNoReason()
    {
        var state = SceneComponentSwitchState.For(Installed(enabled: true, active: false));

        Assert.That(state.Reason, Is.Null);
        Assert.That(state.Checked, Is.True, "the tick still follows the preference");
    }

    /// <summary>
    /// A component the layer does not list is absent, not greyed: there is
    /// nothing to switch, and "not installed" is the component center's message
    /// to give. A visible dead row in a right-click menu has no action the user
    /// can take there.
    /// </summary>
    [Test]
    public void NotListed_IsHidden_NotDisabled()
    {
        var state = SceneComponentSwitchState.For(null, NotRunning);

        Assert.That(state.Hidden, Is.True, "only switchable installed components are presented");
        Assert.That(state, Is.EqualTo(SceneItemState.Hide),
            "hidden means 'do not draw it'; the fill path reads Hidden, never Enabled");
    }

    /// <summary>
    /// Installed but unusable here is the opposite case and must stay visible:
    /// the layer's reason is the instruction for fixing it ("glsl-shaders is
    /// managed by a manual mpv.conf entry…"), and hiding it would hide the
    /// instruction.
    /// </summary>
    [Test]
    public void InstalledButUnavailable_StaysVisibleWithTheLayersOwnReason()
    {
        const string owned = "glsl-shaders is managed by a manual mpv.conf entry.";

        var state = SceneComponentSwitchState.For(Installed(enabled: false, active: false, owned), NotRunning);

        Assert.That(state.Hidden, Is.False);
        Assert.That(state.Enabled, Is.False, "the click cannot land on a transaction that would refuse");
        Assert.That(state.Reason, Is.EqualTo(owned));
        Assert.That(state.Checked, Is.False);
    }

    /// <summary>
    /// Installed, no reason offered, yet not toggleable: still dead. A live
    /// control whose only outcome is a refusal is worse than a dead one.
    /// </summary>
    [Test]
    public void InstalledButNotToggleable_IsDeadWithNoInventedReason()
    {
        var state = SceneComponentSwitchState.For(
            new SceneComponentState("anime4k", "Anime4K", Installed: false, Enabled: true, Active: false, null),
            NotRunning);

        Assert.That(state.Hidden, Is.False);
        Assert.That(state.Enabled, Is.False);
        Assert.That(state.Reason, Is.Null, "do not invent wording for a case the layer did not explain");
    }

    /// <summary>
    /// The three outcomes must stay distinguishable — the fill path branches on
    /// hidden vs disabled vs shown, and collapsing any two would silently change
    /// which entries a user can see.
    /// </summary>
    [Test]
    public void HiddenDisabledAndShown_AreDistinct()
    {
        var hidden = SceneComponentSwitchState.For(null, NotRunning);
        var disabled = SceneComponentSwitchState.For(
            Installed(enabled: false, active: false, unavailableReason: "owned by mpv.conf"), NotRunning);
        var shown = SceneComponentSwitchState.For(Installed(enabled: false, active: false), NotRunning);

        Assert.That(hidden, Is.Not.EqualTo(disabled));
        Assert.That(disabled, Is.Not.EqualTo(shown));
        Assert.That(hidden, Is.Not.EqualTo(shown));
    }

    // ------------------------------------------------------------------ Plan

    /// <summary>
    /// The two ways a lookup can come back empty are different answers, and the
    /// menu must not merge them.
    ///
    /// <para>"The layer answered and does not list this component" is a fact
    /// about the machine: the entry is dropped, and the component center is where
    /// the user installs it. "The layer could not be read" is a failure: the menu
    /// says so, in the layer's own words, because a silently missing switch looks
    /// exactly like one that was never configured.</para>
    /// </summary>
    [Test]
    public void NothingListed_AndReadFailed_RenderDifferently()
    {
        var nothingListed = SceneComponentSwitchState.Plan(null, readError: null, NotRunning);
        var readFailed = SceneComponentSwitchState.Plan(null, "The player is not ready", NotRunning);

        Assert.That(nothingListed.Kind, Is.EqualTo(SceneComponentSwitchState.Render.Hide));
        Assert.That(readFailed.Kind, Is.EqualTo(SceneComponentSwitchState.Render.Unavailable));
        Assert.That(readFailed.State.Reason, Is.EqualTo("The player is not ready"),
            "the layer's own message, not one invented here");
        Assert.That(readFailed.State.Enabled, Is.False);
    }

    /// <summary>
    /// A row that exists is drawn even when the previous read failed: the error
    /// is about the read, not about this component, and hiding a component the
    /// layer just reported would be worse than the stale error.
    /// </summary>
    [Test]
    public void AListedComponent_IsDrawnEvenIfAnEarlierReadFailed()
    {
        var (kind, state) = SceneComponentSwitchState.Plan(
            Installed(enabled: true, active: true), "an earlier failure", NotRunning);

        Assert.That(kind, Is.EqualTo(SceneComponentSwitchState.Render.Switch));
        Assert.That(state.Checked, Is.True);
    }

    /// <summary>
    /// The defect, stated where it can fail. Asking the surface instead of the
    /// component layer is what shipped; a switch node whose component is unknown
    /// to every surface comes back as <see cref="SceneItemState.Shown"/> — the
    /// enabled, unticked, clickable state — regardless of the component.
    ///
    /// <para>This is the assertion that fails if the fill path ever stops
    /// consulting the layer: the value it would fall back to is exactly
    /// <c>Shown</c>, and no branch of <c>Plan</c> produces it for a component the
    /// layer does not list.</para>
    /// </summary>
    [Test]
    public void Plan_NeverFallsBackToTheSurfacesDefaultAnswer()
    {
        var unknownToTheLayer = SceneComponentSwitchState.Plan(null, readError: null, NotRunning);
        var unreadable = SceneComponentSwitchState.Plan(null, "unreadable", NotRunning);

        Assert.That(unknownToTheLayer.State, Is.Not.EqualTo(SceneItemState.Shown));
        Assert.That(unreadable.State, Is.Not.EqualTo(SceneItemState.Shown));
    }

    /// <summary>
    /// The rule behind the first defect: the switch's rendered state must depend
    /// on the component layer. When it does not, the fill path is not consulting
    /// the layer at all, and every switch renders <see cref="SceneItemState.Shown"/>
    /// — which is precisely what shipped, because the surface callbacks answer
    /// <c>Shown</c> for anything they do not recognise and a surface cannot know
    /// a shader's preference.
    ///
    /// <para>Note what this test deliberately does <em>not</em> claim: an
    /// installed component the user switched off legitimately renders
    /// <c>Enabled = true, Checked = false</c>, which happens to equal
    /// <see cref="SceneItemState.Shown"/>. That is the right value for that
    /// state, so the defect cannot be stated as "no switch ever equals Shown".
    /// What it can be stated as is that one surface's default answer cannot stand
    /// for two different layer states.</para>
    /// </summary>
    [Test]
    public void TheRenderedState_DependsOnTheLayer_NotOnOneDefaultAnswer()
    {
        var on = SceneComponentSwitchState.For(Installed(true, true), NotRunning);
        var off = SceneComponentSwitchState.For(Installed(false, false), NotRunning);
        var owned = SceneComponentSwitchState.For(Installed(false, false, "owned by mpv.conf"), NotRunning);
        var absent = SceneComponentSwitchState.For(null, NotRunning);

        var distinct = new[] { on, off, owned, absent }.Distinct().Count();

        Assert.That(distinct, Is.EqualTo(4),
            "four different layer states must not collapse into one rendered state");
        Assert.That(absent.Hidden, Is.True, "absent is dropped");
        Assert.That(owned.Enabled, Is.False, "cannot run here is dead but visible");
        Assert.That(on.Checked, Is.True, "switched on is ticked");
        Assert.That(off.Checked, Is.False, "switched off is unticked");
    }
}
