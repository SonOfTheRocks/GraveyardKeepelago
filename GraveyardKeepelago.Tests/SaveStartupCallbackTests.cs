using System.Reflection;
using GraveyardKeepelago.GameModifications.Patches;
using GraveyardKeepelago.Progression;
using HarmonyLib;

namespace GraveyardKeepelago.Tests;

public class SaveStartupCallbackTests
{
    private static SaveStartupGuard Guard(string seed = "Seed") => new(seed, 0, 1);
    private static List<string> Records()
    {
        var records = new List<string>();
        Guard().ContinueNewSave(records, () => { });
        return records;
    }

    [Fact]
    public void LoadedSaveUsesTheCurrentConnectionBeforeNativeWorldAssignment()
    {
        var records = Records();
        var before = records.ToArray();
        var calls = new List<string>();
        SaveStartupCallbacks.Load(() => { calls.Add("validate"); return Guard(); }, records,
            () => { Assert.Equal(before, records); calls.Add("native load"); }, Assert.Fail);
        Assert.Equal(new[] { "validate", "native load" }, calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisconnectedOrChangedConnectionRejectsLoadedApSaveWithoutContinuing(bool connected)
    {
        var records = Records();
        var before = records.ToArray();
        var errors = new List<string>();
        SaveStartupCallbacks.Load(() => connected ? Guard("Other") : null!, records,
            () => Assert.Fail("Rejected save reached world assignment"), errors.Add);
        Assert.Single(errors);
        Assert.Equal(before, records);
    }

    [Fact]
    public void VanillaLoadWithoutConnectionKeepsTheNativeContinuation()
    {
        var records = new List<string> { "vanilla phrase" };
        var loaded = 0;
        SaveStartupCallbacks.Load(() => null!, records, () => loaded++, Assert.Fail);
        Assert.Equal(1, loaded);
        Assert.Equal(new[] { "vanilla phrase" }, records);
    }

    [Fact]
    public void NullSaveAndPendingConnectionUseTheRejectionPath()
    {
        var errors = new List<string>();
        SaveStartupCallbacks.Load(() => null!, null!, () => Assert.Fail("Missing save loaded"), errors.Add);
        SaveStartupCallbacks.Load(() => throw new InvalidDataException("Connection pending validation"),
            Records(), () => Assert.Fail("Unvalidated session loaded a save"), errors.Add);
        Assert.Equal(2, errors.Count);
        Assert.Contains("corrupt", errors[0]);
        Assert.Equal("Connection pending validation", errors[1]);
    }

    [Fact]
    public void NewGameReadsTheFinishedNativeSaveAndBindsBeforeItsFirstWrite()
    {
        List<string>? records = null;
        var saved = 0;
        var callback = SaveStartupCallbacks.New(Guard(), () => Guard(), () => records!, () =>
        {
            var progress = SaveProgress.Bind(records!, ("Seed", 0, 1), newSave: false);
            Assert.Empty(progress.Data.Receipts);
            saved++;
        }, Assert.Fail);
        // Native CreateNewSave schedules its completion after initializing a new save object.
        records = new List<string> { "native initial phrase" };
        callback();
        Assert.Equal(1, saved);
        Assert.Equal(2, records.Count);
        Assert.Contains("native initial phrase", records);
    }

    [Theory]
    [InlineData(null, "Seed")]
    [InlineData("Seed", null)]
    [InlineData("Seed", "Other")]
    public void ConnectionChangesDuringNativeCreationCannotWriteOrBindTheNewSave(string? selected, string? current)
    {
        var records = new List<string> { "native initial phrase" };
        var errors = new List<string>();
        var callback = SaveStartupCallbacks.New(selected == null ? null! : Guard(selected),
            () => current == null ? null! : Guard(current), () => records,
            () => Assert.Fail("Changed connection saved a new game"), errors.Add);
        callback();
        Assert.Single(errors);
        Assert.Equal(new[] { "native initial phrase" }, records);
    }

    [Fact]
    public void NewVanillaGameDoesNotReadOrCreateApMetadata()
    {
        var saved = 0;
        var callback = SaveStartupCallbacks.New(null!, () => null!,
            () => throw new Exception("Vanilla path inspected AP metadata"), () => saved++, Assert.Fail);
        callback();
        Assert.Equal(1, saved);
    }

    [Fact]
    public void FailedRevalidationRejectsBeforeNewSaveBinding()
    {
        var errors = new List<string>();
        var records = new List<string>();
        var callback = SaveStartupCallbacks.New(Guard(),
            () => throw new InvalidDataException("Connection pending validation"), () => records,
            () => Assert.Fail("Pending connection saved a new game"), errors.Add);
        callback();
        Assert.Equal(new[] { "Connection pending validation" }, errors);
        Assert.Empty(records);
    }

    [Fact]
    public void ReplacedSaveObjectCannotReceiveTheCapturedNewGameBinding()
    {
        var records = new List<string>();
        var errors = new List<string>();
        var callback = SaveStartupCallbacks.New(Guard(), () => Guard(),
            () => throw new InvalidDataException("The selected save changed"),
            () => Assert.Fail("Superseded save was written"), errors.Add);
        callback();
        Assert.Equal(new[] { "The selected save changed" }, errors);
        Assert.Empty(records);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeContinuationErrorsPropagateWithoutReportingAValidationFailure(bool newSave)
    {
        var nativeError = new InvalidDataException("Native continuation failed");
        Action continuation = () => throw nativeError;
        var records = newSave ? new List<string>() : Records();
        Action run = newSave
            ? SaveStartupCallbacks.New(Guard(), () => Guard(), () => records, continuation, Assert.Fail)
            : () => SaveStartupCallbacks.Load(() => Guard(), records, continuation, Assert.Fail);
        Assert.Same(nativeError, Assert.Throws<InvalidDataException>(run));
    }

    [Theory]
    [InlineData(typeof(ExistingSaveStartupPatch), typeof(PlatformSpecific), nameof(PlatformSpecific.LoadGame))]
    [InlineData(typeof(NewSaveStartupPatch), typeof(GameSave), nameof(GameSave.CreateNewSave))]
    public void StartupPatchesTargetTheNativeCallbackBoundaries(Type patch, Type native, string method)
    {
        var target = Assert.Single(patch.GetCustomAttributes<HarmonyPatch>());
        Assert.Equal(native, target.info.declaringType);
        Assert.Equal(method, target.info.methodName);
        var nativeMethod = Assert.Single(native.GetMethods(), candidate => candidate.Name == method);
        Assert.Contains(nativeMethod.GetParameters(), parameter => typeof(Delegate).IsAssignableFrom(parameter.ParameterType));
    }
}
