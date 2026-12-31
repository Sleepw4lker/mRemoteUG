using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

using mRemoteUG.App.Info;

namespace mRemoteUG.App;

/// <summary>
/// Writes a small dump of this process while its UI thread is stuck, so that a hang leaves
/// behind what the thread was waiting for and not only the name of the stage it was in.
/// </summary>
/// <remarks>
/// The dump is written by a second instance of this executable, started with
/// <see cref="Switch"/>. Writing it from inside would mean loading dbghelp.dll and taking the
/// heap lock in a process that may be stuck holding either. See ADR-0060.
/// </remarks>
internal static class HangDump
{
    /// <summary>Followed by a process ID: dump that process and exit, without any UI.</summary>
    internal const string Switch = "--write-hang-dump";

    /// <summary>How many dumps are kept, the one just written included.</summary>
    internal const int DumpsToKeep = 3;

    private const string FilePrefix = "mRemoteUG-hang-";

    private static readonly TimeSpan s_writerTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The per-machine log directory, even when the log itself has been moved: a custom log
    /// path may be a share, and a dump can hold what was on a stack.
    /// </summary>
    internal static string Directory => SettingsFileInfo.LogsPath;

    /// <summary>
    /// The path both processes arrive at by themselves, so the command line never carries one.
    /// </summary>
    internal static string PathFor(int processId, string directory) =>
        Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, $"{FilePrefix}{processId}.dmp"));

    /// <summary>
    /// Whether the command line asks for a dump. True with a null ID when the ID is unusable:
    /// such a start must end rather than open the application.
    /// </summary>
    internal static bool IsRequested(string[] args, out int? processId)
    {
        processId = null;
        if (args.Length == 0 || !string.Equals(args[0], Switch, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (args.Length == 2 &&
            int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int parsed))
        {
            processId = parsed;
        }

        return true;
    }

    /// <summary>The second instance's whole run. Returns its exit code.</summary>
    internal static int RunWriter(int? processId)
    {
        if (processId is null)
        {
            return 1;
        }

        try
        {
            Write(processId.Value, Directory);
            return 0;
        }
        catch (Exception ex)
        {
            // Nobody is there to read a message; the instance that asked logs this code.
            return ex.HResult == 0 ? 1 : ex.HResult;
        }
    }

    /// <summary>Dumps a process into <paramref name="directory"/> and returns the file's path.</summary>
    internal static string Write(int processId, string directory)
    {
        System.IO.Directory.CreateDirectory(directory);
        string path = PathFor(processId, directory);

        using var process = Process.GetProcessById(processId);
        try
        {
            using var file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);

            // Stacks, handles and thread times. Not the heap: that is where the decrypted
            // connections are, and a stack is what a hang needs.
            const NativeMethods.MiniDumpType contents = NativeMethods.MiniDumpType.WithHandleData
                                                        | NativeMethods.MiniDumpType.WithUnloadedModules
                                                        | NativeMethods.MiniDumpType.WithThreadInfo;

            if (!NativeMethods.MiniDumpWriteDump(process.SafeHandle, (uint)processId, file.SafeFileHandle,
                                                 contents, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero))
            {
                // dbghelp leaves an HRESULT here, not a Win32 error code.
                int error = Marshal.GetLastPInvokeError();
                throw new Win32Exception(error, $"MiniDumpWriteDump failed with 0x{error:X8}") { HResult = error };
            }
        }
        catch
        {
            // An empty or half-written file would be taken for evidence.
            File.Delete(path);
            throw;
        }

        return path;
    }

    /// <summary>
    /// Has a second instance dump this process, waits for it, and returns the file's path.
    /// Blocks, so never call it on the UI thread of a running application.
    /// </summary>
    internal static string WriteForThisProcess()
    {
        // The apphost, not mRemoteUG.dll, which is what the command line names.
        string executable = Environment.ProcessPath
                            ?? throw new InvalidOperationException("This process has no executable path.");

        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(Switch);
        start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));

        using Process writer = Process.Start(start)
                               ?? throw new InvalidOperationException("The dump writer did not start.");
        if (!writer.WaitForExit(s_writerTimeout))
        {
            // It suspends this process while it works, so it must not be left behind.
            writer.Kill();
            throw new TimeoutException(
                $"The dump writer was still running after {(int)s_writerTimeout.TotalSeconds} s.");
        }

        if (writer.ExitCode != 0)
        {
            throw new InvalidOperationException($"The dump writer failed with 0x{writer.ExitCode:X8}.");
        }

        return PathFor(Environment.ProcessId, Directory);
    }

    /// <summary>Deletes all but the newest <see cref="DumpsToKeep"/> dumps.</summary>
    internal static void DeleteOldDumps(string directory)
    {
        IEnumerable<FileInfo> old = new DirectoryInfo(directory)
                                    .EnumerateFiles(FilePrefix + "*.dmp")
                                    .OrderByDescending(file => file.LastWriteTimeUtc)
                                    .Skip(DumpsToKeep);
        foreach (FileInfo file in old)
        {
            try { file.Delete(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Open in a debugger, most likely. The next hang tries again.
            }
        }
    }
}
