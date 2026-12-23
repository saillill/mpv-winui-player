using mpv_winui.Domains.Menu.MenuEditor;
using mpv_winui.Domains.Menu.Scene;

namespace mpv_conf_test;

/// <summary>
/// The editor's tree node, asserted in both directions.
///
/// <para>A field that survives model→node but not node→model is invisible until
/// the user saves, reopens the window and finds it gone — and by then the disk
/// copy has been overwritten. So the round trip is asserted field by field,
/// including the blanks: an empty checkbox must write nothing rather than an
/// empty string, because an empty string is a caption that renders as a gap.</para>
/// </summary>
[TestFixture]
public class SceneItemNodeTests
{
    [Test]
    public void ToModel_OmitsBlankFields()
    {
        var node = new SceneItemNode { Id = "x", Label = "Caption", Command = "cycle pause" };

        var model = node.ToModel();

        Assert.That(model.Id, Is.EqualTo("x"));
        Assert.That(model.Label, Is.EqualTo("Caption"));
        Assert.That(model.MpvCommand, Is.EqualTo("cycle pause"));
        Assert.That(model.LabelKey, Is.Null, "a blank labelKey must be omitted, not written as \"\"");
        Assert.That(model.Action, Is.Null);
        Assert.That(model.ComponentId, Is.Null);
        Assert.That(model.Dynamic, Is.Null);
        Assert.That(model.Icon, Is.Null);
        Assert.That(model.Children, Is.Null);
    }

    [Test]
    public void RoundTrip_PreservesEveryField()
    {
        var model = new SceneMenuItem
        {
            Id = "full",
            LabelKey = "MenuQuit",
            Label = "Quit",
            Action = "quit",
            MpvCommand = "quit",
            ComponentId = "anime4k",
            Dynamic = SceneDynamicBlocks.MpvMenu,
            Icon = "\uE8BB",
            Hidden = true,
            Children =
            [
                new SceneMenuItem { Id = "child", Label = "Child", MpvCommand = "cycle pause" },
            ],
        };

        var back = SceneItemNode.FromModel(model, null, "caption").ToModel();

        Assert.That(back.Id, Is.EqualTo(model.Id));
        Assert.That(back.LabelKey, Is.EqualTo(model.LabelKey));
        Assert.That(back.Label, Is.EqualTo(model.Label));
        Assert.That(back.Action, Is.EqualTo(model.Action));
        Assert.That(back.MpvCommand, Is.EqualTo(model.MpvCommand));
        Assert.That(back.ComponentId, Is.EqualTo(model.ComponentId));
        Assert.That(back.Dynamic, Is.EqualTo(model.Dynamic));
        Assert.That(back.Icon, Is.EqualTo(model.Icon));
        Assert.That(back.Hidden, Is.True);
        Assert.That(back.Children, Has.Count.EqualTo(1));
        Assert.That(back.Children![0].MpvCommand, Is.EqualTo("cycle pause"));
    }

    [Test]
    public void FromModel_ClassifiesEachKind()
    {
        var separator = SceneItemNode.FromModel(
            new SceneMenuItem { Id = "s", Separator = true }, null, "--");
        Assert.That(separator.IsSeparator, Is.True);
        Assert.That(separator.IsCommand, Is.False);
        Assert.That(separator.IsSubmenu, Is.False);

        var command = SceneItemNode.FromModel(
            new SceneMenuItem { Id = "c", Label = "C", MpvCommand = "quit" }, null, "C");
        Assert.That(command.IsCommand, Is.True);
        Assert.That(command.IsComponentSwitch, Is.False);

        var submenu = SceneItemNode.FromModel(
            new SceneMenuItem
            {
                Id = "g",
                Label = "G",
                Children = [new SceneMenuItem { Id = "i", Label = "I", MpvCommand = "quit" }],
            }, null, "G");
        Assert.That(submenu.IsSubmenu, Is.True);
        Assert.That(submenu.IsCommand, Is.False);

        // A switch is identified by its component id, not by its shape: it has
        // no action and no command, so a node that only looked at those would
        // classify it as a submenu or as empty.
        var toggle = SceneItemNode.FromModel(
            new SceneMenuItem { Id = "t", ComponentId = "anime4k" }, null, "Anime4K");
        Assert.That(toggle.IsComponentSwitch, Is.True);
        Assert.That(toggle.IsCommand, Is.False);
    }

    [Test]
    public void ToModel_NestedChildrenKeepTheirOrder()
    {
        var parent = new SceneItemNode { Id = "p", Label = "P", IsSubmenu = true };
        foreach (var id in new[] { "c1", "c2", "c3" })
        {
            parent.Children.Add(new SceneItemNode { Id = id, Label = id, Parent = parent });
        }

        var model = parent.ToModel();

        Assert.That(model.Children!.Select(c => c.Id), Is.EqualTo(new[] { "c1", "c2", "c3" }),
            "the tree's order is the file's order; the planner will not re-sort it");
    }
}
