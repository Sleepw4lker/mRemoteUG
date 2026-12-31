using System.Diagnostics;

namespace mRemoteUG.Tools;

public class ProcessController : IDisposable
{
    private readonly Process _process = new Process();

    public bool Start(string fileName, IEnumerable<string>? arguments = null)
    {
        _process.StartInfo.UseShellExecute = false;
        _process.StartInfo.FileName = fileName;
        if (arguments != null)
        {
            foreach (string argument in arguments)
            {
                _process.StartInfo.ArgumentList.Add(argument);
            }
        }

        return _process.Start();
    }

    /// <summary>
    /// Releases this object's handle on the started process. The process itself keeps running.
    /// </summary>
    public void Dispose()
    {
        _process.Dispose();
        GC.SuppressFinalize(this);
    }
}
