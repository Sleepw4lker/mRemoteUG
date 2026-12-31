using System.Collections.Specialized;
using System.ComponentModel;

using mRemoteUG.Tools;
using mRemoteUG.Tree.Root;
// ReSharper disable ArrangeAccessorOwnerBody

namespace mRemoteUG.Config.Putty;

public class PuttySessionsManager
{
    public static PuttySessionsManager Instance { get; } = new PuttySessionsManager();

    private readonly List<AbstractPuttySessionsProvider> _providers = new List<AbstractPuttySessionsProvider>();
    public IEnumerable<AbstractPuttySessionsProvider> Providers
    {
        get { return _providers; }
    }

    public List<RootPuttySessionsNodeInfo> RootPuttySessionsNodes { get; } = new List<RootPuttySessionsNodeInfo>();

    /// <summary>
    /// Marshals watcher-driven refreshes onto the thread <see cref="StartWatcher"/> was called
    /// from. Null until then, and again after <see cref="StopWatcher"/>.
    /// </summary>
    private CoalescingDispatcher? _watcherRefresh;

    /// <summary>Whether a provider added or removed a session since <see cref="AddSessions"/> began.</summary>
    private bool _sessionsChanged;

    /// <remarks>
    /// <c>internal</c> rather than private only so the tests can build a manager of their own
    /// and point its registry provider at a scratch key; the application uses
    /// <see cref="Instance"/>.
    /// </remarks>
    internal PuttySessionsManager()
    {
        AddProvider(new PuttySessionsRegistryProvider());
    }


    #region Public Methods
    /// <summary>
    /// Re-reads every provider and raises <see cref="PuttySessionsRefreshed"/> once at the end,
    /// when anything was added or removed.
    /// </summary>
    public void AddSessions()
    {
        _sessionsChanged = false;
        foreach (AbstractPuttySessionsProvider provider in Providers)
        {
            AddSessionsFromProvider(provider);
        }

        if (_sessionsChanged)
        {
            _sessionsChanged = false;
            PuttySessionsRefreshed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void AddSessionsFromProvider(AbstractPuttySessionsProvider puttySessionProvider)
    {
        ArgumentNullException.ThrowIfNull(puttySessionProvider);

        RootPuttySessionsNodeInfo rootTreeNode = puttySessionProvider.RootInfo;
        puttySessionProvider.GetSessions();

        if (!RootPuttySessionsNodes.Contains(rootTreeNode) && rootTreeNode.HasChildren())
        {
            RootPuttySessionsNodes.Add(rootTreeNode);
        }

        rootTreeNode.SortRecursive();
    }

    /// <remarks>
    /// Called on the UI thread during startup, which is where the dispatcher gets the context
    /// it later posts refreshes to.
    /// </remarks>
    public void StartWatcher()
    {
        _watcherRefresh ??= new CoalescingDispatcher(AddSessions);

        foreach (AbstractPuttySessionsProvider provider in Providers)
        {
            provider.StartWatcher();
            provider.PuttySessionChanged += PuttySessionChanged;
        }
    }

    public void StopWatcher()
    {
        foreach (AbstractPuttySessionsProvider provider in Providers)
        {
            provider.StopWatcher();
            provider.PuttySessionChanged -= PuttySessionChanged;
        }

        _watcherRefresh?.Stop();
        _watcherRefresh = null;
    }

    public void AddProvider(AbstractPuttySessionsProvider newProvider)
    {
        if (_providers.Contains(newProvider))
        {
            return;
        }

        _providers.Add(newProvider);
        newProvider.PuttySessionsCollectionChanged += RaisePuttySessionCollectionChangedEvent;
    }

    /// <summary>
    /// Arrives on a thread pool thread from the registry watcher. The refresh itself must not
    /// run there: it mutates and enumerates the PuTTY Profile tree, which the UI thread reads
    /// whenever that subtree is expanded, filtered or rebuilt, and the connection property grid
    /// reads through <see cref="SessionList"/>. Doing the work off-thread crashed the process
    /// with "Collection was modified; enumeration operation may not execute" when a profile was
    /// saved in PuTTY.
    /// </summary>
    public void PuttySessionChanged(object? sender, PuttySessionChangedEventArgs e)
    {
        CoalescingDispatcher? refresh = _watcherRefresh;
        if (refresh == null)
        {
            return;   // watcher stopped; nothing left to refresh
        }

        refresh.Request();
    }
    #endregion

    #region Private Methods
    private string[] GetSessionNames(bool raw = false)
    {
        var sessionNames = new List<string>();
        foreach (AbstractPuttySessionsProvider provider in Providers)
        {
            sessionNames.AddRange(provider.GetSessionNames(raw));
        }
        return sessionNames.ToArray();
    }

    #endregion

    #region Public Classes
    public class SessionList : StringConverter
    {
        public static string[] Names
        {
            get { return Instance.GetSessionNames(); }
        }

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        {
            return new StandardValuesCollection(Names);
        }

        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context)
        {
            return true;
        }

        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context)
        {
            return true;
        }
    }
    #endregion

    /// <summary>
    /// Raised once per <see cref="AddSessions"/> that added or removed a session, after the
    /// sessions are sorted and <see cref="RootPuttySessionsNodes"/> is up to date. This, not
    /// <see cref="PuttySessionsCollectionChanged"/>, is what a view rebuilds on: that one is
    /// raised per session, while the new session is still last and before the sort.
    /// </summary>
    public event EventHandler? PuttySessionsRefreshed;

    /// <summary>How many handlers <see cref="PuttySessionsRefreshed"/> holds; for the tests.</summary>
    internal int PuttySessionsRefreshedSubscriberCount =>
        PuttySessionsRefreshed?.GetInvocationList().Length ?? 0;

    public event NotifyCollectionChangedEventHandler? PuttySessionsCollectionChanged;
    protected void RaisePuttySessionCollectionChangedEvent(object? sender, NotifyCollectionChangedEventArgs args)
    {
        _sessionsChanged = true;
        PuttySessionsCollectionChanged?.Invoke(sender, args);
    }

}
