namespace mpv_winui.Domains.Settings.Layout;

/// <summary>Every user gesture that asks to leave customize mode.</summary>
internal enum CustomizeExitTrigger
{
    Toggle,
    ExitButton,
    Escape,
    WindowClose,
}

internal enum CustomizeExitDecision
{
    None,
    ExitImmediately,
    Prompt,
}

internal enum CustomizePromptResult
{
    Cancel,
    Apply,
    Discard,
}

internal enum CustomizeExitCommit
{
    None,
    Cancel,
    Apply,
    Discard,
}

/// <summary>
/// The single re-entry gate for leaving the customize session.
///
/// <para>The settings page edits the layout live and persists each edit
/// immediately. Leaving must therefore still confirm a dirty draft, offer
/// apply/discard/cancel, and only tear the session down once persistence
/// succeeds. This small pure state machine owns the in-flight flags so a
/// toggle click, Escape, a second click or the window close button cannot
/// stack dialogs or run two exit commits at once.</para>
///
/// <para>Window close is special: the window stays open until the user
/// resolves the prompt. If a close request arrives while a prompt is already
/// open it only marks <see cref="CloseAfterExit"/>, so the same dialog result
/// decides whether the window closes.</para>
/// </summary>
internal sealed class CustomizeExitFlow
{
    private bool _promptOpen;
    private bool _exiting;
    private bool _closeAfterExit;

    internal bool IsPromptOpen => _promptOpen;

    internal bool IsExiting => _exiting;

    internal bool IsBusy => _promptOpen || _exiting;

    internal bool CloseAfterExit => _closeAfterExit;

    /// <summary>
    /// Classifies one exit request. The caller must be on the UI thread and
    /// must set up the prompt before its next await when <see cref="Prompt"/>
    /// is returned.
    /// </summary>
    internal CustomizeExitDecision Request(
        CustomizeExitTrigger trigger, bool active, bool dirty)
    {
        if (!active)
        {
            return CustomizeExitDecision.None;
        }

        if (trigger == CustomizeExitTrigger.WindowClose)
        {
            _closeAfterExit = true;
        }

        if (_exiting || _promptOpen)
        {
            return CustomizeExitDecision.None;
        }

        if (!dirty)
        {
            _exiting = true;
            return CustomizeExitDecision.ExitImmediately;
        }

        _promptOpen = true;
        return CustomizeExitDecision.Prompt;
    }

    /// <summary>
    /// Starts the explicit "Apply &amp; exit" gesture, which never asks the
    /// dirty prompt. Re-entrant clicks are ignored.
    /// </summary>
    internal bool BeginDirectApply(bool active)
    {
        if (!active || _exiting || _promptOpen)
        {
            return false;
        }

        _exiting = true;
        return true;
    }

    /// <summary>Records the one dialog result and tells the caller what to do next.</summary>
    internal CustomizeExitCommit CompletePrompt(CustomizePromptResult result)
    {
        if (!_promptOpen)
        {
            return CustomizeExitCommit.None;
        }

        _promptOpen = false;
        if (result == CustomizePromptResult.Cancel)
        {
            _closeAfterExit = false;
            return CustomizeExitCommit.Cancel;
        }

        _exiting = true;
        return result == CustomizePromptResult.Apply
            ? CustomizeExitCommit.Apply
            : CustomizeExitCommit.Discard;
    }

    /// <summary>Marks that a close request arrived while an exit is in flight.</summary>
    internal void NoteCloseRequest()
    {
        if (_promptOpen || _exiting)
        {
            _closeAfterExit = true;
        }
    }

    /// <summary>
    /// Finishes a successful apply or discard. Returns whether the window was
    /// asked to close while this exit was being resolved, then returns to idle.
    /// </summary>
    internal bool CommitSucceeded()
    {
        _exiting = false;
        var close = _closeAfterExit;
        _closeAfterExit = false;
        return close;
    }

    /// <summary>
    /// Keeps the session alive after persistence failed, clearing the pending
    /// window close so another attempt starts from a clean state.
    /// </summary>
    internal void CommitFailed()
    {
        _exiting = false;
        _closeAfterExit = false;
    }

    internal void Reset()
    {
        _promptOpen = false;
        _exiting = false;
        _closeAfterExit = false;
    }
}
