using GraveyardKeepelago.Archipelago;
using KaitoKid.Utilities.Interfaces;
using Moq;

namespace GraveyardKeepelago.Tests;

public class ConnectionLoggerTests
{
    [Theory]
    [InlineData("The server refused slot PrivateKeeper with password secret", "The server refused slot [redacted] with password [redacted]")]
    [InlineData("Connection to private.example timed out", "Connection to [redacted] timed out")]
    [InlineData("The server refused [redacted]", "The server refused [redacted]")]
    [InlineData(null, null)]
    public void MenuFailureUsesReadableFallbackForMaskedOrMissingDetails(string? message, string? diagnostic)
    {
        var target = new Mock<ILogger>();
        var logger = new ConnectionLogger(target.Object);
        logger.Protect(new ConnectionSettings("private.example", 38281, "PrivateKeeper", "secret", false));

        Assert.Equal("Connection failed. Check the server address, slot name, and room password, then try again.",
            logger.ReportMenuFailure(message));

        if (diagnostic is not null)
            target.Verify(log => log.LogError(diagnostic), Times.Once);
        target.VerifyNoOtherCalls();
    }

    [Fact]
    public void MenuFailureKeepsDetailsThatCanBeDisplayedSafely()
    {
        var target = new Mock<ILogger>();
        var logger = new ConnectionLogger(target.Object);
        logger.Protect(new ConnectionSettings("private.example", 38281, "PrivateKeeper", "secret", false));
        const string message = "The room password is incorrect.";

        Assert.Equal(message, logger.ReportMenuFailure(message));

        target.Verify(log => log.LogError(message), Times.Once);
        target.VerifyNoOtherCalls();
    }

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
