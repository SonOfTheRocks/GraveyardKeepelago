using GraveyardKeepelago.Archipelago;
using KaitoKid.Utilities.Interfaces;
using Moq;

namespace GraveyardKeepelago.Tests;

public class ConnectionLoggerTests
{
    [Fact]
    public void CredentialsAreRedactedAtEveryLogLevelIncludingEarlierConnections()
    {
        var target = new Mock<ILogger>();
        var logger = new ConnectionLogger(target.Object);
        logger.Protect(new ConnectionSettings("first.example", 38281, "FirstKeeper", "old-password", false));
        logger.Protect(new ConnectionSettings("second.example", 38281, "SecondKeeper", "new-password", false));
        const string input = "first.example FirstKeeper old-password second.example SecondKeeper new-password";
        const string output = "[redacted] [redacted] [redacted] [redacted] [redacted] [redacted]";
        logger.LogInfo(input);
        logger.LogError(input);
        logger.LogWarning(input);
        logger.LogMessage(input);
        logger.LogDebug(input);
        target.Verify(log => log.LogInfo(output), Times.Once);
        target.Verify(log => log.LogError(output), Times.Once);
        target.Verify(log => log.LogWarning(output), Times.Once);
        target.Verify(log => log.LogMessage(output), Times.Once);
        target.Verify(log => log.LogDebug(output), Times.Once);
        target.VerifyNoOtherCalls();
    }

    [Fact]
    public void EmptyCredentialsDoNotAlterDiagnosticsAndOverlappingValuesDoNotLeak()
    {
        var target = new Mock<ILogger>();
        var logger = new ConnectionLogger(target.Object);
        logger.Protect(new ConnectionSettings("", 38281, "", "", false));
        logger.LogWarning("Connection lost");
        target.Verify(log => log.LogWarning("Connection lost"), Times.Once);
        logger.Protect(new ConnectionSettings("keeper.example", 38281, "keeper", "keeper-secret", false));
        logger.LogError("keeper-secret keeper.example keeper");
        target.Verify(log => log.LogError("[redacted] [redacted] [redacted]"), Times.Once);
        target.VerifyNoOtherCalls();
    }
}
