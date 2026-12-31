namespace mRemoteUG.App;

/// <summary>
/// The claim that this process is the one running instance, held while the main form is open.
/// </summary>
/// <remarks>
/// The lock is a named mutex that is never waited on: it is held by existing. Whoever creates
/// the name is first, and the name disappears with the last open handle to it, which is ours.
/// Releasing it is therefore closing that handle, and a second start after that becomes an
/// instance of its own, on the same connections file.
/// </remarks>
internal sealed class SingleInstanceLock : IDisposable
{
    private readonly Mutex _mutex;

    private SingleInstanceLock(Mutex mutex)
    {
        _mutex = mutex;
    }

    /// <summary>
    /// Takes the lock, or returns <see langword="null"/> when another process already holds it.
    /// </summary>
    public static SingleInstanceLock? TryAcquire(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var mutex = new Mutex(false, name, out bool createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return null;
        }

        return new SingleInstanceLock(mutex);
    }

    /// <summary>
    /// Releases the lock once <paramref name="mainForm"/> has really closed, by whatever path.
    /// </summary>
    /// <remarks>
    /// <c>FormClosed</c> rather than straight after a <c>Close()</c> call: a close can be
    /// cancelled in <c>FormClosing</c> - answering No to the exit confirmation does it - and
    /// <c>Close()</c> returns the same way either way. File &gt; Exit, the tray icon's Exit, the
    /// title bar and <c>Application.Exit</c> all raise <c>FormClosed</c> only on a close that
    /// went through, so they all release here.
    /// </remarks>
    public void ReleaseWhenClosed(Form mainForm)
    {
        ArgumentNullException.ThrowIfNull(mainForm);

        mainForm.FormClosed += (_, _) => Release();
    }

    /// <summary>
    /// Releases the lock. Safe to call more than once.
    /// </summary>
    public void Release()
    {
        _mutex.Dispose();
    }

    public void Dispose()
    {
        Release();
    }
}
