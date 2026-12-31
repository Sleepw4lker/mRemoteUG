namespace mRemoteUG.Tools;

public class PuttyProcessController : ProcessController
{
    public bool Start(IEnumerable<string>? arguments = null)
    {
        return Start(PuttyPathProvider.ResolvedPath, arguments);
    }
}
