using mRemoteUG.App.Logging;

using NUnit.Framework;

using Serilog.Events;
using Serilog.Formatting;
using Serilog.Parsing;

namespace mRemoteUG.Tests.App;

/// <summary>
/// Guards the file behaviour the application depends on but never states out loud: which file
/// is the live one, how many backups survive, and that a log which cannot be written does not
/// take the process with it.
/// </summary>
/// <remarks>
/// The size limit is a constructor parameter precisely so these tests can drive a roll with a
/// few hundred bytes instead of the 10MB the application uses.
/// </remarks>
[TestFixture]
public class RollingLogFileSinkTests
{
    // Rebuilt per test in Setup, so no test sees another's backups.
    private string _tempDirectory = null!;
    private string _logFile = null!;

    [SetUp]
    public void Setup()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "mRemoteUG.Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _logFile = Path.Combine(_tempDirectory, "mRemoteUG.log");
    }

    [TearDown]
    public void TearDown()
    {
        try { Directory.Delete(_tempDirectory, true); } catch (IOException) { }
    }

    /// <summary>
    /// The whole reason this sink is hand-written rather than Serilog.Sinks.File. The file the
    /// user is told to attach has to be the file being written: Serilog's own rolling moves the
    /// live content off to mRemoteUG_001.log and leaves the oldest content sitting under the
    /// base name, which would quietly invalidate LogPath, the Open File button, the marker
    /// SelfTest reads back, and the instruction in README.
    /// </summary>
    [Test]
    public void TheLiveFileKeepsItsNameWhenItRolls()
    {
        using (RollingLogFileSink sink = NewSink(maximumFileSizeBytes: 200, maximumBackups: 3))
        {
            sink.Emit(Event("oldest line"));
            EmitUntilRolled(sink);
            sink.Emit(Event("newest line"));
        }

        Assert.Multiple(() =>
        {
            Assert.That(File.Exists(_logFile), Is.True, "The live log file is gone after a roll.");
            Assert.That(Contents(_logFile), Does.Contain("newest line"),
                        "The newest line is not in the file the user is told to attach.");
            Assert.That(File.Exists(_logFile + ".1"), Is.True, "The roll made no backup.");
            Assert.That(Contents(_logFile + ".1"), Does.Contain("oldest line"),
                        "The rolled-off content is not in .1.");
        });
    }

    [Test]
    public void BackupsDoNotOutnumberTheLimit()
    {
        const int backups = 2;

        using (RollingLogFileSink sink = NewSink(maximumFileSizeBytes: 120, maximumBackups: backups))
        {
            for (int i = 0; i < 200; i++)
            {
                sink.Emit(Event("line " + i));
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(File.Exists(_logFile + "." + backups), Is.True,
                        "The backups never filled up, so the limit was not exercised.");
            Assert.That(File.Exists(_logFile + "." + (backups + 1)), Is.False,
                        "A backup beyond the limit was kept.");
        });
    }

    /// <summary>
    /// --selftest writes a marker and reads it back within the same run, and five fixtures do
    /// the same. That only works because the sink shares the file for reading and flushes every
    /// event rather than buffering.
    /// </summary>
    [Test]
    public void TheLogCanBeReadWhileTheSinkHoldsItOpen()
    {
        using (RollingLogFileSink sink = NewSink())
        {
            sink.Emit(Event("held open"));

            Assert.That(Contents(_logFile), Does.Contain("held open"));
        }
    }

    /// <summary>
    /// TextLogMessageWriter has no try/catch of its own and log4net used to swallow appender
    /// failures internally, so a log path that cannot be opened has to cost lines rather than
    /// the process.
    /// </summary>
    [Test]
    public void APathThatCannotBeOpenedCostsLinesRatherThanThrowing()
    {
        // A directory standing where the file should be: it can never be opened for writing.
        string blocked = Path.Combine(_tempDirectory, "blocked.log");
        Directory.CreateDirectory(blocked);

        Assert.DoesNotThrow(() =>
        {
            using (var sink = new RollingLogFileSink(blocked, 1024, 3, new Log4NetStyleFormatter()))
            {
                sink.Emit(Event("swallowed"));
            }
        });
    }

    /// <summary>
    /// log4net wrote "%-6level- ", so the level is its own spelling - INFO, not Information -
    /// left-aligned in six columns with the hyphen immediately after. Anyone reading a log, or
    /// grepping one, sees the same columns either side of the framework change (ADR-0013).
    /// </summary>
    [Test]
    public void EachLevelIsSpelledAndPaddedTheWayLog4NetWroteIt()
    {
        using (RollingLogFileSink sink = NewSink())
        {
            sink.Emit(Event("d", LogEventLevel.Debug));
            sink.Emit(Event("i", LogEventLevel.Information));
            sink.Emit(Event("w", LogEventLevel.Warning));
            sink.Emit(Event("e", LogEventLevel.Error));
        }

        string contents = Contents(_logFile);
        Assert.Multiple(() =>
        {
            Assert.That(contents, Does.Contain("DEBUG - d"));
            Assert.That(contents, Does.Contain("INFO  - i"));
            Assert.That(contents, Does.Contain("WARN  - w"));
            Assert.That(contents, Does.Contain("ERROR - e"));
        });
    }

    /// <summary>
    /// Logger.SetLogPath disposes the Serilog pipeline and then the sink, and Serilog disposes
    /// the sinks it owns as well. One of those two is always a second call.
    /// </summary>
    [Test]
    public void DisposingTwiceIsHarmless()
    {
        RollingLogFileSink sink = NewSink();
        sink.Dispose();

        Assert.DoesNotThrow(() => sink.Dispose());
    }

    /// <summary>
    /// Disposing closes the handle, so whatever comes next - the next log path, a backup move,
    /// the user deleting the file - finds it free.
    /// </summary>
    [Test]
    public void DisposingReleasesTheFile()
    {
        RollingLogFileSink sink = NewSink();
        sink.Emit(Event("before dispose"));

        sink.Dispose();

        Assert.DoesNotThrow(() => OpenExclusively(_logFile).Dispose(), "The sink still holds the file.");
    }

    /// <summary>
    /// The limit is the most a file holds: one that has reached it exactly rolls.
    /// </summary>
    [Test]
    public void AFileThatReachesTheLimitExactlyRolls()
    {
        using (var sink = new RollingLogFileSink(_logFile, 10, 3, new FixedWidthFormatter(10)))
        {
            sink.Emit(Event("ten bytes"));
        }

        Assert.That(File.Exists(_logFile + ".1"), Is.True, "A file at the limit did not roll.");
    }

    /// <summary>
    /// A custom log path under a folder nobody has created yet still gets its log.
    /// </summary>
    [Test]
    public void AMissingLogDirectoryIsCreated()
    {
        string logFile = Path.Combine(_tempDirectory, "not", "yet", "mRemoteUG.log");

        using (var sink = new RollingLogFileSink(logFile, 1024, 3, new Log4NetStyleFormatter()))
        {
            sink.Emit(Event("first line"));
        }

        Assert.That(File.Exists(logFile), Is.True, "No log was written under the missing directory.");
        Assert.That(Contents(logFile), Does.Contain("first line"));
    }

    /// <summary>
    /// A live file another process holds without delete sharing cannot be renamed. The roll used
    /// to drop the oldest backup and walk the rest down before finding that out, so every later
    /// event deleted one more backup (#382). A roll that cannot happen must cost no backups, keep
    /// the lines, and say so in the log once.
    /// </summary>
    [Test]
    public void ALiveFileThatCannotBeRenamedLosesNoBackups()
    {
        const int backups = 3;
        for (int index = 1; index <= backups; index++)
        {
            File.WriteAllText(_logFile + "." + index, "backup " + index);
        }

        using (RollingLogFileSink sink = NewSink(maximumFileSizeBytes: 200, maximumBackups: backups))
        using (HoldWithoutDeleteSharing(_logFile))
        {
            for (int i = 0; i < 30; i++)
            {
                sink.Emit(Event("held line " + i));
            }
        }

        string live = Contents(_logFile);
        Assert.Multiple(() =>
        {
            for (int index = 1; index <= backups; index++)
            {
                string backup = _logFile + "." + index;
                Assert.That(File.Exists(backup) ? Contents(backup) : "(deleted)", Is.EqualTo("backup " + index),
                            $"Backup .{index} was lost to a roll that never happened.");
            }

            Assert.That(live, Does.Contain("held line 0").And.Contain("held line 29"),
                        "Lines written while the roll was failing were lost.");
            Assert.That(Occurrences(live, RollFailureNote), Is.EqualTo(1),
                        "The failed roll should be logged exactly once.");
        });
    }

    /// <summary>
    /// Once the file is free again, the roll happens at the next threshold and works as usual.
    /// </summary>
    [Test]
    public void AFailedRollIsTriedAgainAtTheNextThreshold()
    {
        using (RollingLogFileSink sink = NewSink(maximumFileSizeBytes: 200, maximumBackups: 3))
        {
            using (HoldWithoutDeleteSharing(_logFile))
            {
                sink.Emit(Event("first line"));
                for (int i = 0; i < 6; i++)
                {
                    sink.Emit(Event("held line " + i));
                }
            }

            Assume.That(File.Exists(_logFile + ".1"), Is.False, "The roll happened although the file was held.");
            EmitUntilRolled(sink);
        }

        Assert.Multiple(() =>
        {
            Assert.That(File.Exists(_logFile + ".1"), Is.True, "The roll was never tried again.");
            Assert.That(Contents(_logFile + ".1"), Does.Contain("first line"));
        });
    }

    /// <summary>
    /// Rolled more often than there are backups, the backups hold the newest rolled-off files in
    /// order, .1 the newest, and the older ones are gone.
    /// </summary>
    [Test]
    public void RollingPastTheLimitKeepsTheNewestBackupsInOrder()
    {
        using (var sink = new RollingLogFileSink(_logFile, 10, 3, new MessageWidthFormatter(10)))
        {
            for (int i = 1; i <= 5; i++)
            {
                sink.Emit(Event("roll " + i));
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(Contents(_logFile + ".1").Trim(), Is.EqualTo("roll 5"));
            Assert.That(Contents(_logFile + ".2").Trim(), Is.EqualTo("roll 4"));
            Assert.That(Contents(_logFile + ".3").Trim(), Is.EqualTo("roll 3"));
            Assert.That(File.Exists(_logFile + ".4"), Is.False, "A backup beyond the limit was kept.");
            Assert.That(Contents(_logFile), Is.Empty, "The live file should be new after the last roll.");
        });
    }

    /// <summary>
    /// The backup at the limit is dropped on every roll, even with nothing below it to take its
    /// place.
    /// </summary>
    [Test]
    public void ARollDropsTheBackupAtTheLimit()
    {
        File.WriteAllText(_logFile + ".3", "stale");

        using (var sink = new RollingLogFileSink(_logFile, 10, 3, new MessageWidthFormatter(10)))
        {
            sink.Emit(Event("rolled"));
        }

        Assert.Multiple(() =>
        {
            Assert.That(Contents(_logFile + ".1").Trim(), Is.EqualTo("rolled"));
            Assert.That(File.Exists(_logFile + ".3"), Is.False, "The backup at the limit survived a roll.");
        });
    }

    /// <summary>
    /// A roll that stopped between moving the live file aside and moving it to .1 leaves a
    /// .rolling file behind. The next roll moves over it rather than failing on it.
    /// </summary>
    [Test]
    public void ARollMovesOverAFileLeftFromAnInterruptedRoll()
    {
        File.WriteAllText(_logFile + ".rolling", "left over");

        using (var sink = new RollingLogFileSink(_logFile, 10, 3, new MessageWidthFormatter(10)))
        {
            sink.Emit(Event("rolled"));
        }

        Assert.Multiple(() =>
        {
            Assert.That(Contents(_logFile + ".1").Trim(), Is.EqualTo("rolled"));
            Assert.That(File.Exists(_logFile + ".rolling"), Is.False);
        });
    }

    /// <summary>
    /// After a failed roll the next try waits for one more limit's worth of lines, even once the
    /// file is free again, rather than coming on the next event.
    /// </summary>
    [Test]
    public void AfterAFailedRollTheNextTryWaitsForAnotherLimit()
    {
        using (var sink = new RollingLogFileSink(_logFile, 25, 3, new MessageWidthFormatter(10)))
        {
            using (HoldWithoutDeleteSharing(_logFile))
            {
                // 10, 20, then 30 bytes: past the limit, and the roll fails. The next try is at
                // 30 + 25 bytes; the failure note takes the file to 40.
                for (int i = 0; i < 3; i++)
                {
                    sink.Emit(Event("held " + i));
                }
            }

            Assume.That(File.Exists(_logFile + ".1"), Is.False, "The roll happened although the file was held.");
            sink.Emit(Event("free"));

            Assert.That(File.Exists(_logFile + ".1"), Is.False, "The roll was tried again before the next limit.");

            sink.Emit(Event("past"));
        }

        Assert.That(File.Exists(_logFile + ".1"), Is.True, "The roll was not tried at the next limit.");
    }

    /// <summary>
    /// The failure note is written once per run of failures: a roll that works in between means
    /// a later failure is news again.
    /// </summary>
    [Test]
    public void ARollThatFailsAgainAfterOneWorkedIsLoggedAgain()
    {
        using (RollingLogFileSink sink = NewSink(maximumFileSizeBytes: 200, maximumBackups: 3))
        {
            using (HoldWithoutDeleteSharing(_logFile))
            {
                EmitUntilNoted(sink);
            }

            EmitUntilRolled(sink);

            using (HoldWithoutDeleteSharing(_logFile))
            {
                EmitUntilNoted(sink);
            }
        }

        Assert.That(Occurrences(Contents(_logFile), RollFailureNote), Is.EqualTo(1),
                    "The second failed roll was not logged in the new live file.");
    }

    private void EmitUntilNoted(RollingLogFileSink sink)
    {
        for (int i = 0; i < 100 && Occurrences(Contents(_logFile), RollFailureNote) == 0; i++)
        {
            sink.Emit(Event("held " + i));
        }
    }

    private const string RollFailureNote = "could not be rolled";

    private static FileStream HoldWithoutDeleteSharing(string path)
    {
        return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite);
    }

    private static int Occurrences(string text, string value)
    {
        int count = 0;
        for (int at = text.IndexOf(value, StringComparison.Ordinal);
             at >= 0;
             at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static FileStream OpenExclusively(string path)
    {
        return new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    /// <summary>Writes exactly <c>width</c> ASCII bytes per event, whatever the event says.</summary>
    private sealed class FixedWidthFormatter : ITextFormatter
    {
        private readonly int _width;

        public FixedWidthFormatter(int width)
        {
            _width = width;
        }

        public void Format(LogEvent logEvent, TextWriter output)
        {
            output.Write(new string('x', _width));
        }
    }

    /// <summary>
    /// Writes each event's message padded with spaces to exactly <c>width</c> ASCII bytes, so a
    /// test knows both the size of the file and which event is in it.
    /// </summary>
    private sealed class MessageWidthFormatter : ITextFormatter
    {
        private readonly int _width;

        public MessageWidthFormatter(int width)
        {
            _width = width;
        }

        public void Format(LogEvent logEvent, TextWriter output)
        {
            string message =
                logEvent.Properties.TryGetValue(SerilogLogSink.MessageProperty, out LogEventPropertyValue? value)
                && value is ScalarValue { Value: string text }
                ? text
                : string.Empty;
            output.Write(message.Length >= _width ? message.Substring(0, _width) : message.PadRight(_width));
        }
    }

    private RollingLogFileSink NewSink(long maximumFileSizeBytes = 1024 * 1024, int maximumBackups = 5)
    {
        return new RollingLogFileSink(_logFile, maximumFileSizeBytes, maximumBackups,
                                      new Log4NetStyleFormatter());
    }

    private void EmitUntilRolled(RollingLogFileSink sink)
    {
        for (int i = 0; i < 100 && !File.Exists(_logFile + ".1"); i++)
        {
            sink.Emit(Event("filler " + i));
        }
    }

    private static LogEvent Event(string text, LogEventLevel level = LogEventLevel.Information)
    {
        var property = new LogEventProperty(SerilogLogSink.MessageProperty, new ScalarValue(text));
        MessageTemplate template = new MessageTemplateParser().Parse("{" + SerilogLogSink.MessageProperty + "}");

        return new LogEvent(DateTimeOffset.Now, level, null, template, new[] { property });
    }

    private static string Contents(string path)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var reader = new StreamReader(stream))
        {
            return reader.ReadToEnd();
        }
    }
}
