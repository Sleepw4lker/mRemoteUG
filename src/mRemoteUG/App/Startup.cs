using System.Diagnostics;
using System.Globalization;

using mRemoteUG.App.Initialization;
using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Messages;
using mRemoteUG.Tools.Cmdline;


namespace mRemoteUG.App;

public static class Startup
{
    public static void InitializeProgram(MessageCollector messageCollector)
    {
        Debug.Print("---------------------------"
                    + Environment.NewLine
                    + "[START] - "
                    + Convert.ToString(DateTime.Now, CultureInfo.InvariantCulture));
        var startupLogger = new StartupDataLogger(messageCollector);
        startupLogger.LogStartupData();
        ParseCommandLineArgs(messageCollector);
        PuttyPasswordHandoff.SweepAtStartup(messageCollector);
        DefaultConnectionInfo.Instance.LoadFrom(Settings.Default, a => "ConDefault" + a);
        DefaultConnectionInheritance.Instance.LoadFrom(Settings.Default, a => "InhDefault" + a);
    }

    private static void ParseCommandLineArgs(MessageCollector messageCollector)
    {
        var interpreter = new StartupArgumentsInterpreter(messageCollector);
        interpreter.ParseArguments(Environment.GetCommandLineArgs());
    }

}
