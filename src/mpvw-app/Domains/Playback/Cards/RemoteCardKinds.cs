using System;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Infrastructure.Common.Utils;

namespace mpv_winui.Domains.Playback.Cards;

/// <summary>
/// Which library a remote card belongs to, as a pure decision.
///
/// <para><b>The defect this records.</b> A Jellyfin card's path is
/// <c>jellyfin:&lt;sourceId&gt;/&lt;itemId&gt;</c> (see <see cref="JellyfinIdentity"/>), which
/// is an identity and not a file name, so it has no extension. The library halves every
/// remote card with an extension test (<see cref="MediaKinds.IsVideo"/> /
/// <see cref="MediaKinds.IsAudio"/>), which answers "neither" for every item a Jellyfin
/// server can offer. Measured in the acceptance run: the server listed the film, the browser
/// built the card - the play-chain log said <c>name='Probe Movie' ... kind=Video</c> - and the
/// Video library drew nothing at all, because the only test that decides was the extension
/// one. The card was never wrong; it was filed nowhere.</para>
///
/// <para><b>Why the decision is here and not in the page.</b> The page needs WinUI, so the
/// test project cannot reference it, and this is exactly the kind of rule worth pinning
/// without a window: it is a pure function of (path, kind, which halves are wanted). Stating
/// it once is also what stops the two copies of the extension test - the scan's and the
/// library's - from drifting apart again.</para>
///
/// <para><b>What a media-server card is allowed to claim.</b> Only what the server said, and the
/// answer is always exactly one half - never neither. A card whose kind is Unknown (a photo,
/// a book) has <c>isVideo == false</c> like a track does, so it lands in the music half. That
/// is deliberately the half that does not claim to be video: such an item cannot be played by
/// this app either way (the server refuses the stream), and a card that says so is better than
/// the silence it had before, which is indistinguishable from "your film is not here". A
/// folder is the real exception and is offered to both, because it has not said what is inside
/// it until it is opened. A local path, a share path and a WebDAV URL keep the extension rule
/// they have always had.</para>
///
/// <para><b>The rule is one rule for both servers.</b> Emby's cards have the same defect for
/// the same reason - <c>emby:&lt;sourceId&gt;/&lt;itemId&gt;</c> is an identity with no
/// extension - so the two schemes take the same branch here. What is NOT shared is the
/// identity itself: an item id is only meaningful to the server that issued it.</para>
/// </summary>
internal static class RemoteCardKinds
{
    /// <summary>
    /// True when this card belongs in the library asking for <paramref name="wantAudio"/> /
    /// <paramref name="wantVideo"/>.
    /// </summary>
    /// <param name="path">
    /// The card's path: a file path, a URL, or a media-server item identity.
    /// </param>
    /// <param name="isVideo">
    /// The kind the card carries. Only read for a media-server identity, because only such an
    /// identity has no extension to read instead - and because a local entry's own flag is
    /// about the card's icon, while the extension is what the scan actually found.
    /// </param>
    /// <param name="isFolderEntry">A folder or an action card, which is offered to both.</param>
    /// <param name="wantAudio">Whether the asking library is the music one.</param>
    /// <param name="wantVideo">Whether the asking library is the video one.</param>
    internal static bool Belongs(
        string? path,
        bool isVideo,
        bool isFolderEntry,
        bool wantAudio,
        bool wantVideo)
    {
        // A collection is never filtered: it has not said what is inside it yet.
        if (isFolderEntry)
            return true;

        // Every media-server scheme answers from the kind the server gave, and from nothing
        // else - see the class notes. The three are checked together because the rule is one
        // rule; the SCHEMES are separate because an id from one server is meaningless to the
        // others, and the client that can resolve a card is chosen by its scheme.
        if (JellyfinIdentity.IsJellyfinPath(path) || EmbyIdentity.IsEmbyPath(path) || PlexIdentity.IsPlexPath(path))
            return isVideo ? wantVideo : wantAudio;

        return (wantAudio && MediaKinds.IsAudio(path))
            || (wantVideo && MediaKinds.IsVideo(path));
    }
}
