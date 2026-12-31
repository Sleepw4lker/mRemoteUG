using NUnit.Framework;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Records what reaches <see cref="Application.ThreadException"/> on the threads it is put on,
/// for <see cref="FailTheTestOnAUiThreadExceptionAttribute"/> to fail the test with.
/// </summary>
internal static class UiThreadExceptions
{
    private static readonly List<(string Where, Exception Exception)> s_caught = [];

    /// <summary>
    /// Puts the recording handler on the calling thread, replacing whatever handler is there.
    /// </summary>
    /// <remarks>
    /// Removed first, so it is never there twice should WinForms ever keep more than one.
    /// </remarks>
    public static void CatchOnThisThread()
    {
        Application.ThreadException -= Record;
        Application.ThreadException += Record;
    }

    /// <summary>
    /// Everything caught since the last call, and forgets it: for a test that throws on purpose.
    /// </summary>
    public static Exception[] Take()
    {
        lock (s_caught)
        {
            Exception[] caught = s_caught.Select(c => c.Exception).ToArray();
            s_caught.Clear();
            return caught;
        }
    }

    /// <summary>
    /// Null if nothing was caught since the last call; otherwise each exception with the test or
    /// fixture that was running when it was caught. Forgets them.
    /// </summary>
    public static string? TakeReport()
    {
        lock (s_caught)
        {
            if (s_caught.Count == 0)
            {
                return null;
            }

            string report = string.Join("\n", s_caught.Select(c => $"While {c.Where} ran:\n{c.Exception}"));
            s_caught.Clear();
            return report;
        }
    }

    private static void Record(object? sender, ThreadExceptionEventArgs e)
    {
        string where = TestContext.CurrentContext.Test.FullName;
        lock (s_caught)
        {
            s_caught.Add((where, e.Exception));
        }
    }
}
