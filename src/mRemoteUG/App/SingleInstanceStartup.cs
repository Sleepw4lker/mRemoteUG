using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using mRemoteUG.Messages;
using mRemoteUG.Messages.MessageWriters;

namespace mRemoteUG.App;

/// <summary>
/// What a start does with <em>Single instance</em> on: become the instance, or hand over to the
/// one already running.
/// </summary>
/// <remarks>
/// A start that finds the instance running exits, and its arguments go with it: nothing is
/// forwarded to the running instance. That used to happen without a word, so a launch with
/// <c>--verbose</c> or <c>/c &lt;file&gt;</c> looked as though it had simply been ignored. It
/// now says which arguments were not applied, in a message and in the log. Forwarding them
/// instead would be a feature of its own.
/// <para>
/// The dialog and the switch to the running window are passed in so that the decision can be
/// tested against the real mutex without showing anything.
/// </para>
/// </remarks>
internal static class SingleInstanceStartup
{
    internal const string MutexName = "mRemoteUG_SingleInstanceMutex";

    /// <param name="mutexName">The name of the lock the running instance holds.</param>
    /// <param name="args">This start's arguments, without the program path.</param>
    /// <param name="runInstance">Runs the application, holding the lock.</param>
    /// <param name="showArgumentsNotApplied">
    /// Shows the text from <see cref="ArgumentsNotAppliedText"/>. Called only when another
    /// instance is running and this start has arguments.
    /// </param>
    /// <param name="switchToRunningInstance">Brings the running instance to the front.</param>
    internal static void Run(string mutexName,
        IReadOnlyList<string> args,
        Action<SingleInstanceLock> runInstance,
        Action<string> showArgumentsNotApplied,
        Action switchToRunningInstance)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(runInstance);
        ArgumentNullException.ThrowIfNull(showArgumentsNotApplied);
        ArgumentNullException.ThrowIfNull(switchToRunningInstance);

        // Disposed again after the run: by then FormClosed has normally released it, and a
        // second release is harmless.
        using var instanceLock = SingleInstanceLock.TryAcquire(mutexName);
        if (instanceLock != null)
        {
            runInstance(instanceLock);
            return;
        }

        if (args.Count > 0)
        {
            FilteredLogWriter.Write(MessageClass.WarningMsg,
                "Single instance: another instance is already running, so this start exits without "
                + "applying its arguments: " + string.Join(" ", args.Select(Displayed)));

            // Before the switch, not after: this process was just started by the user, so its
            // dialog may take the foreground. Once the running window has been brought forward,
            // the dialog could open behind it. Closing the dialog is this process's last input,
            // which still lets it hand the foreground over afterwards.
            showArgumentsNotApplied(ArgumentsNotAppliedText(args));
        }

        switchToRunningInstance();
    }

    /// <summary>
    /// The message for a start whose arguments were not applied: one argument per line.
    /// </summary>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal static string ArgumentsNotAppliedText(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        return Language.strArgumentsNotAppliedIntro
            + "\n\n" + string.Join("\n", args.Select(Displayed))
            + "\n\n" + string.Format(CultureInfo.CurrentCulture, Language.strArgumentsNotAppliedHint,
                Application.ProductName);
    }

    /// <summary>
    /// An argument as the user would have typed it: quoted when it is empty or has a blank in
    /// it, so that each one's extent is visible.
    /// </summary>
    private static string Displayed(string argument)
    {
        return argument.Length == 0 || argument.Any(char.IsWhiteSpace)
            ? "\"" + argument + "\""
            : argument;
    }
}
