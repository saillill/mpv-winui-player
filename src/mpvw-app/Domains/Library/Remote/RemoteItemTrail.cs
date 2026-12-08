using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// The per-source browse trail for a media server: which item is showing, and how it got
/// there.
///
/// <para><b>Why a stack of item ids and not of URLs.</b> A server level is identified by an
/// item id, and the "up" card has to name the level above it. Storing URLs would mean
/// re-deriving the ids from the strings, which is exactly the "treat a URL as a path" mistake
/// this feature exists to avoid. The stack holds the ids the server issued.</para>
///
/// <para><b>Why it is one type for two protocols.</b> Jellyfin and Emby model browsing the
/// same way - a library view, then folders, then items - so the depth cap, the cycle guard and
/// the "already showing" refusal are stated once. What is NOT shared is the SHAPE of a level id,
/// and that is a virtual method rather than an assumption: Jellyfin issues 32-hex ids, Emby
/// issues opaque strings (decimal ids on a real installation), and a shared rule hard-coded to
/// one of them silently refuses every level of the other. <see cref="IsLevelId"/> has the
/// protocol's answer, and each trail overrides it.</para>
///
/// <para><b>Not persisted.</b> "Which folder was I in" is a fact about a window, not about the
/// library. A restart begins at the source's library views, which is also what the rescan
/// button assumes.</para>
/// </summary>
internal class RemoteItemTrail
{
    /// <summary>
    /// How many levels below the views a browse may descend.
    ///
    /// <para>The cap is the guard against a server whose answer sends the browse into a cycle:
    /// without it the stack would grow until the person gave up, and pressing "up" eight times
    /// to reach the top is indistinguishable from a hang. Eight is deeper than any real library
    /// shape (view → series → season → episode is three).</para>
    /// </summary>
    internal const int DefaultMaxDepth = 8;

    private readonly List<string> _stack = [];

    /// <summary>
    /// True when <paramref name="itemId"/> is a level id THIS protocol's server issues.
    ///
    /// <para>The default is Jellyfin's rule, because the shared text above was written there
    /// first and a subclass that says nothing must not start accepting anything. A protocol
    /// whose ids are a different shape overrides it - see <see cref="EmbyTrail"/>.</para>
    /// </summary>
    protected virtual bool IsLevelId(string? itemId) => JellyfinIdentity.IsServerId(itemId);

    /// <summary>The deepest level this trail will enter.</summary>
    internal int MaxDepth { get; init; } = DefaultMaxDepth;

    /// <summary>How many levels below the top the current view is. Zero is the views.</summary>
    internal int Depth => _stack.Count;

    /// <summary>The item id currently being shown, or empty for the views.</summary>
    internal string Current => _stack.Count > 0 ? _stack[^1] : string.Empty;

    /// <summary>The item id one level up, or empty for "the views".</summary>
    internal string Parent
    {
        get
        {
            var index = _stack.Count - 2;

            return index >= 0 ? _stack[index] : string.Empty;
        }
    }

    /// <summary>True when there is somewhere to go back to.</summary>
    internal bool CanGoUp => _stack.Count > 0;

    /// <summary>
    /// Descends into one item, or refuses when the trail is already as deep as allowed.
    /// </summary>
    internal virtual bool TryEnter(string? itemId)
    {
        if (!IsLevelId(itemId))
            return false;

        if (_stack.Count >= MaxDepth)
            return false;

        // Re-entering the level already shown is not a descent: a server that answers a
        // folder's children with the folder itself would otherwise push the same id twice
        // and make "up" a no-op. Compared case-insensitively because both servers' ids are
        // hexadecimal-or-decimal, where case cannot distinguish two ids.
        if (_stack.Count > 0 && _stack[^1].Equals(itemId, StringComparison.OrdinalIgnoreCase))
            return false;

        _stack.Add(itemId!);

        return true;
    }

    /// <summary>Goes up one level. False when already at the views.</summary>
    internal virtual bool TryLeave()
    {
        if (_stack.Count == 0)
            return false;

        _stack.RemoveAt(_stack.Count - 1);

        return true;
    }

    /// <summary>Forgets the whole trail: the source was removed, repointed or rescanned.</summary>
    internal virtual void Reset() => _stack.Clear();

    /// <summary>The ids currently on the trail, for a log line or a test.</summary>
    internal IReadOnlyList<string> Ids => _stack.ToArray();
}
