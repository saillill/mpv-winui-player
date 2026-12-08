using System;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// One source's WebDAV account, as the browser and the relay need it.
///
/// <para><b>Why this type exists instead of the Windows credential record.</b> The
/// storer lives in <c>Platform/AppModel</c> and calls into <c>advapi32</c>. The
/// browser, the relay and their tests must not need a credential store to compile or
/// to run - a test that asserts "the Authorization header is built from these two
/// strings" should not be able to write to the user's profile - and the test project
/// links the pure files without the platform layer. A two-field record with no
/// behaviour is the whole seam.</para>
///
/// <para><b>This value never reaches a log, a file or a URL.</b> It is created from the
/// store when a request is about to be made, is used to build one header on one
/// message, and is not retained by the browser. The relay keeps it for the length of
/// one playback session and drops it on dispose.</para>
/// </summary>
internal readonly record struct WebDavCredential(string User, string Password)
{
    /// <summary>Longest accepted half. Longer than any real value, short of abuse.</summary>
    internal const int MaxFieldLength = 512;

    /// <summary>True when both halves are present, which is what "authenticated" means.</summary>
    internal bool IsUsable => !string.IsNullOrEmpty(User) && !string.IsNullOrEmpty(Password);

    /// <summary>
    /// The value of the <c>Authorization</c> header for this account.
    ///
    /// <para>Basic, over whatever transport the collection uses. The app does not
    /// negotiate and does not ask: a DIGEST challenge, or a 401 on a plain-HTTP
    /// collection, is reported as a refusal rather than silently retried with a weaker
    /// scheme - which is also why nothing here ever downgrades a scheme or a TLS
    /// setting to make a connection succeed.</para>
    /// </summary>
    internal string AuthorizationHeader() =>
        "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(User + ":" + Password));

    /// <summary>True when both halves fit the stored limit.</summary>
    internal bool IsWithinLimits =>
        User.Length <= MaxFieldLength && Password.Length <= MaxFieldLength;
}
