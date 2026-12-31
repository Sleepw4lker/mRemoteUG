using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tree;

using NSubstitute;

using NUnit.Framework;


namespace mRemoteUG.Tests.Tree;

public class OpenConnectionClickHandlerTests
{
    // Rebuilt per test in Setup: a substitute records every call it receives.
    private OpenConnectionClickHandler _clickHandler = null!;
    private IConnectionInitiator _connectionInitiator = null!;

    [SetUp]
    public void Setup()
    {
        _connectionInitiator = Substitute.For<IConnectionInitiator>();
        _clickHandler = new OpenConnectionClickHandler(_connectionInitiator);
    }

    [Test]
    public void ConnectionOpened()
    {
        var connectionInfo = new ConnectionInfo();
        _clickHandler.Execute(connectionInfo);
        _connectionInitiator.Received().OpenConnection(connectionInfo, ConnectionInfo.Force.None);
    }

    [Test]
    public void ConnectionOpenedTheWayTheHandlerWasMadeFor()
    {
        var connectionInfo = new ConnectionInfo();
        new OpenConnectionClickHandler(_connectionInitiator, ConnectionInfo.Force.InBackground).Execute(connectionInfo);
        _connectionInitiator.Received().OpenConnection(connectionInfo, ConnectionInfo.Force.InBackground);
    }

    [Test]
    public void DoesNothingWhenGivenContainerInfo()
    {
        _clickHandler.Execute(new ContainerInfo());
        Assert.That(_connectionInitiator.ReceivedCalls(), Is.Empty);
    }

    [Test]
    public void ExceptionThrownWhenConstructorGivenNullArg()
    {
        // ReSharper disable once ObjectCreationAsStatement
        Assert.Throws<ArgumentNullException>(() => new OpenConnectionClickHandler(null!));
    }

    [Test]
    public void ThrowWhenExecuteGivenNullArg()
    {
        Assert.Throws<ArgumentNullException>(() => _clickHandler.Execute(null!));
    }
}
