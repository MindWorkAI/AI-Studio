using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that a service which needs the configuration of an organization waits for the plugins, but
/// never for good.
/// </summary>
/// <remarks>
/// The embedding providers of an organization come with its configuration plugin. Right after a
/// backup was restored, the settings do not hold them yet, and a first indexing run which starts
/// before the plugins were loaded finds the data sources of the user without their embedding provider.
/// In the same way, the first search for updates would miss that the organization turned off updates
/// since the last start. Should loading fail, though, waiting for it must not keep every data source
/// from being indexed, nor AI Studio from finding updates.
/// </remarks>
[TestFixture]
public sealed class FirstPluginLoadTests
{
    [Test]
    public async Task WaitsUntilThePluginsWereLoaded()
    {
        var firstLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wait = PluginFactory.WaitForFirstLoadAsync(firstLoad.Task, TimeSpan.FromMinutes(1), CancellationToken.None);

        await Task.Delay(50);
        Assert.That(wait.IsCompleted, Is.False, "The plugins are still loading.");

        firstLoad.SetResult();
        Assert.That(await wait, Is.True);
    }

    [Test]
    public async Task GoesOnWhenLoadingThePluginsTakesTooLong()
    {
        var neverLoaded = new TaskCompletionSource();

        var loadedInTime = await PluginFactory.WaitForFirstLoadAsync(neverLoaded.Task, TimeSpan.FromMilliseconds(50), CancellationToken.None);

        Assert.That(loadedInTime, Is.False, "Loading may fail for good, and the service must do its work all the same.");
    }

    [Test]
    public void StoppingAIStudioEndsTheWait()
    {
        var neverLoaded = new TaskCompletionSource();
        using var stopping = new CancellationTokenSource();
        stopping.Cancel();

        var waiting = PluginFactory.WaitForFirstLoadAsync(neverLoaded.Task, TimeSpan.FromMinutes(1), stopping.Token);
        Assert.That(async () => await waiting, Throws.InstanceOf<OperationCanceledException>());
    }
}