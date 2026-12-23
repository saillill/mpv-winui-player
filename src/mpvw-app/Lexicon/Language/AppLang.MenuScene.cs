namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// The per-scene right-click menu vocabulary.
    ///
    /// <para>Every string here is named by a <c>labelKey</c> in
    /// <c>Menus\menus.scenes.json</c> or shown by the scene editor. They live in
    /// their own partial for the reason the other feature partials do: AppLang is
    /// one flat namespace of a few thousand properties, and a new feature is
    /// findable only while its strings are in one place.</para>
    ///
    /// <para>The four scene names double as the editor's picker captions, so a
    /// scene is called the same thing in the menu, the picker and the status
    /// line.</para>
    /// </summary>
    public partial class AppLang
    {
        public string ScenePlayerView { get; set; } = "Playback picture";
        public string SceneLibraryCard { get; set; } = "Library item";
        public string SceneMusicPage { get; set; } = "Music page";
        public string SceneQueue { get; set; } = "Queue";

        public string ScenePickerHeader { get; set; } = "Scene";
        public string SceneEditingTitle { get; set; } = "Right-click menu · {0}";
        public string SceneStatusDefault { get; set; } = "Using the built-in defaults";
        public string SceneStatusCustomized { get; set; } = "Customized";
        public string SceneStatusUnsaved { get; set; } = "Unsaved changes";
        public string SceneEntryCount { get; set; } = "entries";

        public string SceneAddFeature { get; set; } = "Add feature";
        public string SceneAddCommand { get; set; } = "Add command";
        public string SceneRestoreDefault { get; set; } = "Restore this scene";
        public string SceneSave { get; set; } = "Save";
        public string SceneReload { get; set; } = "Reload";
        public string SceneHide { get; set; } = "Hidden (kept, not shown)";

        public string SceneLabelKey { get; set; } = "Caption (language key)";
        public string SceneLabelKeyHint { get; set; } = "An AppLang property name, e.g. LibraryCardPlay";
        public string SceneAction { get; set; } = "Action";
        public string SceneActionHint { get; set; } = "An action id the app dispatches";
        public string SceneCommand { get; set; } = "mpv command";
        public string SceneCommandHint { get; set; } = "Anything mpv accepts, e.g. cycle pause";
        public string SceneCommandCaption { get; set; } = "Menu caption";
        public string SceneCustomCommand { get; set; } = "Custom command";
        public string SceneId { get; set; } = "Id";
        public string SceneIcon { get; set; } = "Icon glyph";
        public string SceneNewSubmenu { get; set; } = "New submenu";

        public string SceneInstalledComponents { get; set; } = "Installed components and shaders";
        public string SceneAddFeatureHint { get; set; } = "A component switch changes the real processing chain, the same way the component center does. If glsl-shaders is set by hand in mpv.conf the switch reports that instead of overwriting it.";

        public string SceneUnsavedTitle { get; set; } = "Unsaved changes";
        public string SceneDiscard { get; set; } = "Discard";
        public string SceneDiscardSwitch { get; set; } = "Discard the unsaved changes and open the other scene?";
        public string SceneDiscardReload { get; set; } = "Discard the unsaved changes and reload from disk?";

        public string SceneRestoreConfirm { get; set; } = "Replace this scene's menu with the built-in defaults? This scene only; the other three are not touched.";
        public string SceneRestoreFailed { get; set; } = "The scene could not be restored. The file was not changed.";
        public string SceneSavedFormat { get; set; } = "Saved: {0}";
        public string SceneSaveFailedFormat { get; set; } = "Could not save: {0}";
        public string SceneRestoredFormat { get; set; } = "Restored: {0}";

        public string SceneBlockMpvMenu { get; set; } = "mpv menu (from scripts)";
        public string SceneBlockDiscMenu { get; set; } = "Blu-ray titles";
        public string SceneEditThisMenu { get; set; } = "Edit this menu ({0})";
        public string SceneMoveUp { get; set; } = "Move up";
        public string SceneMoveDown { get; set; } = "Move down";
        public string SceneAddSeparator { get; set; } = "Add separator";
        public string SceneRemoveItem { get; set; } = "Remove";
    }
}
