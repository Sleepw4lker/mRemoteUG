using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

using mRemoteUG.App;
using mRemoteUG.Messages;

namespace mRemoteUG.Connection.Protocol;

/// <summary>
/// A file holding an SSH password for PuTTY's <c>-pwfile</c>, readable by the current user only,
/// and deleted on <see cref="Dispose"/>.
/// </summary>
/// <remarks>
/// PuTTY reads the first line of the file and strips the line ending (cmdline.c: <c>f_open</c>,
/// then <c>chomp(fgetline(fp))</c>), with no character-set conversion: the bytes on that line are
/// the password it sends. They are written as UTF-8, which is what RFC 4252 specifies for an SSH
/// password, and without a byte order mark, which PuTTY would take as part of the password.
/// <para>
/// The access list is passed to the call that creates the file, so there is no moment at which
/// the file exists with the folder's inherited permissions.
/// </para>
/// </remarks>
internal sealed class PuttyPasswordFile : IDisposable
{
    /// <summary>The extension of every password file, so a sweep removes these and nothing else.</summary>
    internal const string Extension = ".pwfile";

    private bool _deleted;

    private PuttyPasswordFile(string path)
    {
        Path = path;
    }

    /// <summary>The full path to hand PuTTY.</summary>
    internal string Path { get; }

    /// <summary>Writes <paramref name="password"/> to a new file in <paramref name="directory"/>.</summary>
    internal static PuttyPasswordFile Create(string directory, string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(password);

        Directory.CreateDirectory(directory);
        var file = new PuttyPasswordFile(
            System.IO.Path.Combine(directory, Guid.NewGuid().ToString("N") + Extension));

        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User
            ?? throw new InvalidOperationException("The current Windows identity has no user SID.");
        security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));

        byte[] content = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(password + "\n");
        try
        {
            using FileStream stream = new FileInfo(file.Path).Create(
                FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.None, security);
            stream.Write(content, 0, content.Length);
        }
        catch
        {
            // A file created but not fully written still holds part of the password.
            file.Dispose();
            throw;
        }
        finally
        {
            Array.Clear(content);
        }

        return file;
    }

    /// <summary>Deletes the file. Safe to call more than once; a failure is logged, not thrown.</summary>
    public void Dispose()
    {
        if (_deleted)
        {
            return;
        }

        _deleted = true;
        try
        {
            File.Delete(Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The path only: it names a random file, and the password stays out of every log.
            // The startup sweep (PuttyPasswordHandoff.SweepAtStartup) gets another go at it.
            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                $"Could not delete the PuTTY password file {Path}: {ex.Message}");
        }
    }
}
