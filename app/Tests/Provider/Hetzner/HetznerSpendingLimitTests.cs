using AIStudio.Provider.Hetzner;

namespace AIStudio.Tests.Provider.Hetzner;

/// <summary>
/// Checks that a full spending limit and too many requests are told apart at Hetzner.
/// </summary>
/// <remarks>
/// Hetzner answers both with the status 429 and "ResourceExhausted", which AI Studio takes for too
/// many requests and sends again for minutes. That is right for the rate limit, which passes by
/// itself, and wrong for the spending limit, which stays until the next month. The texts below are
/// the ones Hetzner documents for the two cases.
/// </remarks>
[TestFixture]
public sealed class HetznerSpendingLimitTests
{
    [TestCase("ResourceExhausted - token limit exceeded")]
    [TestCase("""{ "error": { "message": "ResourceExhausted - token limit exceeded" } }""")]
    [TestCase("resourceexhausted - TOKEN LIMIT EXCEEDED")]
    public void AFullSpendingLimitIsRecognized(string answer)
    {
        Assert.That(ProviderHetzner.HasReachedSpendingLimit(answer), Is.True);
    }

    [TestCase("ResourceExhausted - rate limit exceeded")]
    [TestCase("""{ "error": { "message": "ResourceExhausted - rate limit exceeded" } }""")]
    [TestCase("")]
    [TestCase(null)]
    public void EverythingElseIsNoSpendingLimit(string? answer)
    {
        Assert.That(ProviderHetzner.HasReachedSpendingLimit(answer), Is.False);
    }
}