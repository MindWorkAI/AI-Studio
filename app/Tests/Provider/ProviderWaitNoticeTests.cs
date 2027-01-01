using AIStudio.Provider;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks that the user reads once that requests wait for a provider, and no longer than they do.
/// </summary>
[TestFixture]
public sealed class ProviderWaitNoticeTests
{
    private const string MESSAGE = "The provider is overloaded.";

    [Test]
    public async Task ANoticeStaysUntilTheRequestGoesOn()
    {
        var provider = NewProvider();
        using var collector = new WaitNoticeCollector(provider);

        await using (var notice = new ProviderWaitNotice(provider))
        {
            await notice.ShowAsync(MESSAGE);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(collector.IsVisible, Is.True);
                Assert.That(collector.Shown.Single().Message, Is.EqualTo(MESSAGE));
                Assert.That(collector.Shown.Single().StaysUntilClosed, Is.True);
            }
        }

        Assert.That(collector.IsVisible, Is.False);
    }

    [Test]
    public async Task ARequestWhichWaitsAgainShowsNoSecondNotice()
    {
        var provider = NewProvider();
        using var collector = new WaitNoticeCollector(provider);

        await using (var notice = new ProviderWaitNotice(provider))
        {
            await notice.ShowAsync(MESSAGE);
            await notice.ShowAsync("Another reason.");
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collector.Shown, Has.Count.EqualTo(1));
            Assert.That(collector.IsVisible, Is.False, "Counted twice, the request would leave its notice behind.");
        }
    }

    [Test]
    public async Task SeveralRequestsShareOneNoticeUntilTheLastGoesOn()
    {
        var provider = NewProvider();
        using var collector = new WaitNoticeCollector(provider);
        var notices = Enumerable.Range(0, 20).Select(_ => new ProviderWaitNotice(provider)).ToList();

        await Task.WhenAll(notices.Select(notice => Task.Run(() => notice.ShowAsync(MESSAGE))));
        await Task.WhenAll(notices.Skip(1).Select(notice => Task.Run(() => notice.DisposeAsync().AsTask())));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collector.Shown, Has.Count.EqualTo(1));
            Assert.That(collector.IsVisible, Is.True);
        }

        await notices[0].DisposeAsync();
        Assert.That(collector.IsVisible, Is.False);
    }

    [Test]
    public async Task ALaterWaitShowsANewNotice()
    {
        var provider = NewProvider();
        using var collector = new WaitNoticeCollector(provider);

        await using (var first = new ProviderWaitNotice(provider))
            await first.ShowAsync(MESSAGE);

        await using (var second = new ProviderWaitNotice(provider))
        {
            await second.ShowAsync(MESSAGE);
            Assert.That(collector.IsVisible, Is.True);
        }

        Assert.That(collector.Shown, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task EachProviderHasItsOwnNotice()
    {
        var provider = NewProvider();
        var otherProvider = NewProvider();
        using var collector = new WaitNoticeCollector(provider);
        using var otherCollector = new WaitNoticeCollector(otherProvider);

        await using var notice = new ProviderWaitNotice(provider);
        await notice.ShowAsync(MESSAGE);
        await using (var otherNotice = new ProviderWaitNotice(otherProvider))
            await otherNotice.ShowAsync(MESSAGE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collector.IsVisible, Is.True);
            Assert.That(otherCollector.Shown, Has.Count.EqualTo(1));
            Assert.That(otherCollector.IsVisible, Is.False);
        }
    }

    [Test]
    public async Task ARequestWhichNeverWaitedSaysNothing()
    {
        var provider = NewProvider();
        using var collector = new WaitNoticeCollector(provider);

        await new ProviderWaitNotice(provider).DisposeAsync();

        Assert.That(collector.Shown, Is.Empty);
    }

    private static string NewProvider() => Guid.NewGuid().ToString();
}