namespace mRemoteUG.Config.Connections;

public enum SaveFormat
{
    /// <summary>XML in format 3.0.</summary>
    mRXML,
    mRCSV,

    /// <summary>
    /// XML in format 2.9, which older versions read; an export only, removed with the 2.9 writer (#328).
    /// </summary>
    mRXML29
}
