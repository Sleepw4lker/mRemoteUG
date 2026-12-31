using mRemoteUG.Security;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>The cryptography of a 2.9 file, for tests that serialize one.</summary>
internal static class TestFileCryptography
{
    /// <param name="password">The file password; "mR3m" is what a file without one uses.</param>
    /// <param name="iterations">The KdfIterations the file declares.</param>
    /// <param name="scope">Whether the whole document is encrypted as well.</param>
    public static IConnectionsFileCryptography ConfVersion29(
        string password,
        int iterations = 1000,
        EncryptionScope scope = EncryptionScope.PerValue)
    {
        return new ConfVersion29FileCryptography(EncryptionProfile.ForConfVersion29(iterations, scope), password);
    }
}
