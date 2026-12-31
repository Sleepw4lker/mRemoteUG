namespace mRemoteUG.App;

/// <summary>
/// How an XML export would open with less than the open 3.0 file needs (ADR-0057), which the user
/// is asked to confirm.
/// </summary>
public enum ExportWeakness
{
    /// <summary>The export needs at least what the open file needs.</summary>
    None,

    /// <summary>Anyone could open the export: it is only obfuscated.</summary>
    ReadableByAnyone,

    /// <summary>
    /// The export opens without a certificate that every way into the open file needs: with the
    /// file password alone.
    /// </summary>
    OpensWithLess
}
