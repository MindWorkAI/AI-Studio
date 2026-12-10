using AIStudio.Models;
using AIStudio.Models.Live;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Models.Live;

/// <summary>
/// Checks how AI Studio keeps the context windows the providers stated between two runs.
/// </summary>
[TestFixture]
public sealed class ModelListingsStoreTests
{
    private const string ONE_MACHINE = "11111111-1111-1111-1111-111111111111";
    private const string A_DELETED_MACHINE = "33333333-3333-3333-3333-333333333333";

    /// <summary>
    /// A model named in several scripts, with a decomposed "ä", since an organization may name its own models any way it likes.
    /// </summary>
    private const string A_MODEL_WITH_A_NAME_BEYOND_ASCII = "modèle-ä-ä-ß-ж-日本-한";

    private string dataDirectory = null!;

    [SetUp]
    public void CreateDataDirectory() => this.dataDirectory = Directory.CreateTempSubdirectory("model-listings-").FullName;

    [TearDown]
    public void DeleteDataDirectory() => Directory.Delete(this.dataDirectory, true);

    private static bool OnlyOneMachineIsConfigured(string id) => string.Equals(id, ONE_MACHINE, StringComparison.OrdinalIgnoreCase);

    [Test]
    public async Task WhatAMachineStatedIsKnownAgainAfterARestart()
    {
        var before = new ListedModels();
        before.Report(ONE_MACHINE, [new("Qwen/Qwen3.8-27B-FP8", ContextWindow.Of(262_144)), new(A_MODEL_WITH_A_NAME_BEYOND_ASCII, ContextWindow.Of(32_768))]);
        await ModelListingsStore.SaveAsync(this.dataDirectory, before.Snapshot(OnlyOneMachineIsConfigured), NullLogger.Instance, CancellationToken.None);

        var stored = await ModelListingsStore.TryLoadAsync(this.dataDirectory, NullLogger.Instance, CancellationToken.None);
        var after = new ListedModels();
        after.Restore(stored!, OnlyOneMachineIsConfigured);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(after.Of(ONE_MACHINE, "Qwen/Qwen3.8-27B-FP8").Context.DefaultTokens, Is.EqualTo(262_144));
            Assert.That(after.Of(ONE_MACHINE, A_MODEL_WITH_A_NAME_BEYOND_ASCII).Context.DefaultTokens, Is.EqualTo(32_768));
        }
    }

    [Test]
    public async Task NothingStoredIsNothingToRestore()
    {
        Assert.That(await ModelListingsStore.TryLoadAsync(this.dataDirectory, NullLogger.Instance, CancellationToken.None), Is.Null);
    }

    [TestCase("not json at all", TestName = "A file which is no JSON")]
    [TestCase("""{ "version": 99, "windows": {} }""", TestName = "A file of another version")]
    [TestCase("""{ "version": 1, "windows": null }""", TestName = "A file without windows")]
    public async Task AFileWhichCannotBeReadIsAsGoodAsNone(string content)
    {
        await File.WriteAllTextAsync(Path.Combine(this.dataDirectory, ModelListingsStore.FILE_NAME), content);

        Assert.That(await ModelListingsStore.TryLoadAsync(this.dataDirectory, NullLogger.Instance, CancellationToken.None), Is.Null);
    }

    [Test]
    public void AMachineNobodyConfiguresAnyMoreIsLeftOut()
    {
        var listed = new ListedModels();
        listed.Report(ONE_MACHINE, [new("qwen3-32b", ContextWindow.Of(32_768))]);
        listed.Report(A_DELETED_MACHINE, [new("qwen3-32b", ContextWindow.Of(8_192))]);

        var stored = listed.Snapshot(OnlyOneMachineIsConfigured);
        var restored = new ListedModels();
        restored.Restore(new() { Windows = new() { [A_DELETED_MACHINE] = new() { ["qwen3-32b"] = 8_192 } } }, OnlyOneMachineIsConfigured);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stored.Windows.Keys, Is.EquivalentTo(new[] { ONE_MACHINE }));
            Assert.That(restored.Of(A_DELETED_MACHINE, "qwen3-32b"), Is.EqualTo(ModelListing.NOTHING));
        }
    }

    [Test]
    public void WhatAMachineStatesInThisRunWinsOverWhatWasKept()
    {
        var listed = new ListedModels();
        listed.Report(ONE_MACHINE, [new("qwen3-32b", ContextWindow.Of(16_384))]);
        listed.Restore(new() { Windows = new() { [ONE_MACHINE] = new() { ["qwen3-32b"] = 32_768 } } }, OnlyOneMachineIsConfigured);

        Assert.That(listed.Of(ONE_MACHINE, "qwen3-32b").Context.DefaultTokens, Is.EqualTo(16_384));
    }

    [Test]
    public void AKeptWindowWhichIsNoWidthIsDropped()
    {
        var listed = new ListedModels();
        listed.Restore(new() { Windows = new() { [ONE_MACHINE] = new() { ["qwen3-32b"] = 0, ["gemma3-27b"] = 16_384 } } }, OnlyOneMachineIsConfigured);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(listed.Of(ONE_MACHINE, "qwen3-32b"), Is.EqualTo(ModelListing.NOTHING));
            Assert.That(listed.Of(ONE_MACHINE, "gemma3-27b").Context.DefaultTokens, Is.EqualTo(16_384));
        }
    }

    [Test]
    public void ANewStatementIsAChange()
    {
        var listed = new ListedModels();
        var changes = 0;
        listed.Changed += () => changes++;

        listed.Report(ONE_MACHINE, [new("qwen3-32b", ContextWindow.Of(32_768))]);
        listed.Report(ONE_MACHINE, [new("qwen3-32b", ContextWindow.Of(16_384))]);
        listed.Report(ONE_MACHINE, [new("qwen3-32b", ContextWindow.Of(16_384)), new("gemma3-27b", ContextWindow.Of(16_384))]);
        listed.Report(ONE_MACHINE, [new("gemma3-27b", ContextWindow.Of(16_384))]);

        Assert.That(changes, Is.EqualTo(4));
    }

    [Test]
    public void SayingTheSameAgainIsNoChange()
    {
        //
        // The model list loads before every chat round. Were every load a change, the windows would
        // be written to disk with every message.
        //
        var listed = new ListedModels();
        listed.Report(ONE_MACHINE, [new("qwen3-32b", ContextWindow.Of(32_768))]);
        listed.Report(A_DELETED_MACHINE, []);

        var changes = 0;
        listed.Changed += () => changes++;
        listed.Report(ONE_MACHINE, [new("Qwen3-32B", ContextWindow.Of(32_768))]);
        listed.Report(A_DELETED_MACHINE, []);
        listed.Report("44444444-4444-4444-4444-444444444444", [new("qwen3-32b", ContextWindow.UNKNOWN)]);

        Assert.That(changes, Is.Zero);
    }
}