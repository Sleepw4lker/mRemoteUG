namespace mRemoteUG.Security;

public class SaveFilter
{
    public SaveFilter(bool disableEverything = false)
    {
        if (disableEverything)
        {
            return;
        }

        SaveUsername = true;
        SavePassword = true;
        SaveDomain = true;
        SaveInheritance = true;
    }

    /// <summary>
    /// The filter an export starts from: everything but the passwords.
    /// </summary>
    /// <remarks>
    /// A CSV export writes passwords in plain text, so they are left out unless the user asks
    /// for them. The connections file encrypts them and keeps the constructor's default.
    /// </remarks>
    public static SaveFilter ForExport()
    {
        return new SaveFilter { SavePassword = false };
    }

    public bool SaveUsername { get; set; }

    public bool SavePassword { get; set; }

    public bool SaveDomain { get; set; }


    public bool SaveInheritance { get; set; }
}
