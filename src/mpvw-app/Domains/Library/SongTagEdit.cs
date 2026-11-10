namespace mpv_winui.Domains.Library;

/// <summary>
/// The tags the "Edit song info" dialog edits, as a plain value.
///
/// <para><b>Null everywhere means "not read"</b>, not "empty". The dialog is filled
/// from a file, the user changes some fields, and only what actually CHANGED is
/// written back - so a field the user never touched must be distinguishable from a
/// field they deliberately cleared. An empty string is the instruction "clear it";
/// null is "leave whatever is on disk".</para>
///
/// <para>String.Empty is therefore a real value here, and the writer must not
/// normalise it away.</para>
/// </summary>
internal sealed record SongTagEdit
{
    /// <summary>The file this edit is about. Also the key the backup is named after.</summary>
    public required string Path { get; init; }

    /// <summary>The song's own title.</summary>
    public string? Title { get; init; }

    /// <summary>Performing artists. TagLib keeps these as one string per frame, joined here.</summary>
    public string? Artist { get; init; }

    /// <summary>The album the track belongs to.</summary>
    public string? Album { get; init; }

    /// <summary>Album artist, which is what an album groups by when it is a compilation.</summary>
    public string? AlbumArtist { get; init; }

    /// <summary>Free-text genre.</summary>
    public string? Genre { get; init; }

    /// <summary>Release year. Null keeps the stored one; zero is not a year and clears it.</summary>
    public int? Year { get; init; }

    /// <summary>Track number within its disc.</summary>
    public int? Track { get; init; }

    /// <summary>True when nothing would change, so the writer can skip the file entirely.</summary>
    public bool IsEmpty =>
        Title is null
        && Artist is null
        && Album is null
        && AlbumArtist is null
        && Genre is null
        && Year is null
        && Track is null;
}
