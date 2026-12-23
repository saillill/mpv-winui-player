using mpv_winui.Domains.Menu.Scene;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace mpv_winui.Domains.Menu.MenuEditor;

/// <summary>
/// One editable row of a scene menu.
///
/// <para>Separate from <see cref="MenuTreeItem"/> (the mpv <c>menu.conf</c>
/// editor's node) on purpose. That one models mpv's own menu syntax — three
/// kinds, expression-valued hidden/disabled/checked — and the scene file has
/// different fields (a component id, a live block, a boolean hidden). Sharing
/// one node type would have meant every field being optional in both editors and
/// each one guessing which half applies.</para>
///
/// <para>What they do share is the shape the user sees: a tree, drag to
/// reorder, a right-click menu, and a caption plus a command. That lives in the
/// page, not in the model.</para>
/// </summary>
public sealed class SceneItemNode : INotifyPropertyChanged
{
    private string _label = string.Empty;
    private string _labelKey = string.Empty;
    private string _action = string.Empty;
    private string _command = string.Empty;
    private string _componentId = string.Empty;
    private string _dynamic = string.Empty;
    private string _icon = string.Empty;
    private string _id = string.Empty;
    private bool _hidden;
    private bool _isSeparator;
    private bool _isSubmenu;
    private string _displayText = string.Empty;

    public SceneItemNode()
    {
        Children = [];
    }

    /// <summary>Stable identity, written to the file. Required by the checks and
    /// useful when a user has to point at one entry.</summary>
    public string Id
    {
        get => _id;
        set => SetField(ref _id, value);
    }

    /// <summary>AppLang property name. Empty when the entry carries a literal
    /// caption instead.</summary>
    public string LabelKey
    {
        get => _labelKey;
        set
        {
            if (SetField(ref _labelKey, value))
            {
                Notify(nameof(DisplayText));
            }
        }
    }

    /// <summary>Literal caption, used when <see cref="LabelKey"/> is empty.</summary>
    public string Label
    {
        get => _label;
        set
        {
            if (SetField(ref _label, value))
            {
                Notify(nameof(DisplayText));
            }
        }
    }

    /// <summary>Resolved caption for the tree, kept in sync by the page after it
    /// localizes the node (the model has no access to AppLang).</summary>
    public string DisplayText
    {
        get => _displayText;
        set => SetField(ref _displayText, value);
    }

    public string Action
    {
        get => _action;
        set => SetField(ref _action, value);
    }

    /// <summary>The advanced escape hatch: a raw mpv command.</summary>
    public string Command
    {
        get => _command;
        set => SetField(ref _command, value);
    }

    public string ComponentId
    {
        get => _componentId;
        set
        {
            if (SetField(ref _componentId, value))
            {
                Notify(nameof(IsComponentSwitch));
                Notify(nameof(IsCommand));
            }
        }
    }

    /// <summary>
    /// True when this row switches a component instead of running something.
    ///
    /// <para>Set by <see cref="FromModel"/> as well as by edits, because
    /// <see cref="IsCommand"/> reads it: a switch has no action and no command,
    /// so a node that classified by those alone would offer it the action box
    /// and the command box — two fields that do nothing on it.</para>
    /// </summary>
    public bool IsComponentSwitch { get; private set; }

    /// <summary>A live block marker (<see cref="SceneDynamicBlocks"/>), or empty.</summary>
    public string Dynamic
    {
        get => _dynamic;
        set => SetField(ref _dynamic, value);
    }

    public string Icon
    {
        get => _icon;
        set => SetField(ref _icon, value);
    }

    /// <summary>Keep in the file, do not render. The reversible half of
    /// "hide/remove".</summary>
    public bool Hidden
    {
        get => _hidden;
        set
        {
            if (SetField(ref _hidden, value))
            {
                Notify(nameof(DisplayText));
            }
        }
    }

    public bool IsSeparator
    {
        get => _isSeparator;
        set
        {
            if (SetField(ref _isSeparator, value))
            {
                Notify(nameof(DisplayText));
                Notify(nameof(IsCommand));
            }
        }
    }

    /// <summary>True for a container row. Derived from having children in the
    /// file, but the page can also set it when the user adds a submenu.</summary>
    public bool IsSubmenu
    {
        get => _isSubmenu;
        set
        {
            if (SetField(ref _isSubmenu, value))
            {
                Notify(nameof(IsCommand));
            }
        }
    }

    /// <summary>A leaf that runs something: not a separator, not a container,
    /// not a live block, not a component switch.</summary>
    public bool IsCommand =>
        !IsSeparator && !IsSubmenu && Dynamic.Length == 0 && !IsComponentSwitch;

    public SceneItemNode? Parent { get; set; }

    public ObservableCollection<SceneItemNode> Children { get; }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Notify(name);
        return true;
    }

    private void Notify(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    // ------------------------------------------------------------- mapping

    /// <summary>Builds the editable tree from one scene's entries.</summary>
    public static SceneItemNode FromModel(SceneMenuItem item, SceneItemNode? parent, string caption)
    {
        var node = new SceneItemNode
        {
            Parent = parent,
            Id = item.Id ?? string.Empty,
            LabelKey = item.LabelKey ?? string.Empty,
            Label = item.Label ?? string.Empty,
            Action = item.Action ?? string.Empty,
            Command = item.MpvCommand ?? string.Empty,
            ComponentId = item.ComponentId ?? string.Empty,
            Dynamic = item.Dynamic ?? string.Empty,
            Icon = item.Icon ?? string.Empty,
            Hidden = item.Hidden,
            IsSeparator = item.Separator,
            DisplayText = caption,
        };

        // Set through the constructor rather than the property: the property
        // setter raises change notifications, and this node is not bound yet.
        node.IsComponentSwitch = !string.IsNullOrWhiteSpace(item.ComponentId);

        if (item.Children is { Count: > 0 } children)
        {
            node.IsSubmenu = true;
            foreach (var child in children)
            {
                node.Children.Add(FromModel(child, node, string.Empty));
            }
        }

        return node;
    }

    /// <summary>Writes the tree back to what the scene file stores. Blank fields
    /// are omitted rather than written as empty strings, so the JSON stays
    /// readable and an omitted field keeps the type's default.</summary>
    public SceneMenuItem ToModel()
    {
        var item = new SceneMenuItem
        {
            Id = Blank(Id) ? null : Id,
            LabelKey = Blank(LabelKey) ? null : LabelKey,
            Label = Blank(Label) ? null : Label,
            Action = Blank(Action) ? null : Action,
            MpvCommand = Blank(Command) ? null : Command,
            ComponentId = Blank(ComponentId) ? null : ComponentId,
            Dynamic = Blank(Dynamic) ? null : Dynamic,
            Icon = Blank(Icon) ? null : Icon,
            Hidden = Hidden,
            Separator = IsSeparator,
        };

        if (Children.Count > 0)
        {
            var children = new List<SceneMenuItem>(Children.Count);
            foreach (var child in Children)
            {
                children.Add(child.ToModel());
            }
            item.Children = children;
        }

        return item;
    }

    private static bool Blank(string? value) => string.IsNullOrWhiteSpace(value);
}
