using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// What a started process receives as its <c>argv</c>.
/// </summary>
internal static class ProcessArgv
{
    private const int ProcessCommandLineInformation = 60;

    // cmd.exe stands in for the program: /k rem runs a comment and then waits on its standard
    // input, which nothing writes to, so it is still there to be asked for its command line.
    private static readonly string[] s_standInPrefix = { "/d", "/q", "/k", "rem" };

    /// <summary>
    /// Starts a process with <paramref name="arguments"/> in
    /// <see cref="ProcessStartInfo.ArgumentList"/>, reads back the command line the runtime
    /// built for it, and returns that split as <c>CommandLineToArgvW</c> splits it, without the
    /// program name.
    /// </summary>
    /// <remarks>
    /// The arguments must not hold <c>&amp;</c>, <c>|</c>, <c>&lt;</c> or <c>&gt;</c>: the stand-in
    /// is cmd.exe, which would act on them.
    /// </remarks>
    internal static string[] ReceivedBy(IEnumerable<string> arguments)
    {
        using var process = new Process
        {
            StartInfo =
            {
                FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
            },
        };
        foreach (string argument in s_standInPrefix.Concat(arguments))
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        process.Start();
        try
        {
            string commandLine = CommandLineOf(process.SafeHandle);
            return Split(commandLine).Skip(1 + s_standInPrefix.Length).ToArray();
        }
        finally
        {
            process.Kill(true);
            process.WaitForExit();
        }
    }

    /// <summary>
    /// Splits a command line the way <c>CommandLineToArgvW</c>, and with it the C runtime, does.
    /// </summary>
    internal static string[] Split(string commandLine)
    {
        nint argv = CommandLineToArgvW(commandLine, out int count);
        if (argv == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        try
        {
            string[] result = new string[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size)) ?? "";
            }

            return result;
        }
        finally
        {
            LocalFree(argv);
        }
    }

    /// <summary>The command line another process was created with, as it holds it.</summary>
    internal static string CommandLineOf(SafeProcessHandle process)
    {
        _ = NtQueryInformationProcess(process, ProcessCommandLineInformation, IntPtr.Zero, 0, out int length);
        if (length <= 0)
        {
            throw new InvalidOperationException("The process reported no command line length.");
        }

        nint buffer = Marshal.AllocHGlobal(length);
        try
        {
            int status = NtQueryInformationProcess(process, ProcessCommandLineInformation, buffer, length, out _);
            if (status != 0)
            {
                throw new InvalidOperationException($"NtQueryInformationProcess failed: 0x{status:X8}.");
            }

            // A UNICODE_STRING: Length in bytes, MaximumLength, then a pointer to the text, which
            // lies in the same buffer.
            ushort bytes = (ushort)Marshal.ReadInt16(buffer);
            nint text = Marshal.ReadIntPtr(buffer, IntPtr.Size);
            return Marshal.PtrToStringUni(text, bytes / 2);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(SafeProcessHandle process, int informationClass,
                                                        IntPtr information, int length, out int returnLength);
}
