using mpv_winui.Domains.Menu.Scene;

namespace mpv_winui.Domains.Menu.MenuEditor;

/// <summary>One row of the editor's scene picker.</summary>
/// <remarks>
/// A plain class with settable properties rather than a record: the XAML type
/// info generator reflects over anything a <c>ComboBox</c> can be bound to and
/// emits a setter for each property it finds, which fails to compile against an
/// init-only member. The row is immutable in practice — it is built once per
/// window and never edited — but the shape has to suit the generator.
/// </remarks>
public sealed class ScenePickerItem
{
    public ScenePickerItem(SceneKind scene, string caption)
    {
        Scene = scene;
        Caption = caption;
    }

    public SceneKind Scene { get; set; }

    public string Caption { get; set; }

    // The ComboBox shows ToString() unless a template says otherwise.
    public override string ToString() => Caption;
}
