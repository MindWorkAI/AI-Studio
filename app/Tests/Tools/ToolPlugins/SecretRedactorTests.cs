using AIStudio.Tools.PluginSystem.ToolPlugins;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks that the secrets of a call leave no trace in what a tool plugin hands on.
/// </summary>
/// <remarks>
/// The values are synthetic: none of them is a real password or key, and none has the form of one.
/// </remarks>
[TestFixture]
public sealed class SecretRedactorTests
{
    private const string SECRET = "synthetic-sëcret-4711";

    [Test]
    public void EverySecretIsRemoved()
    {
        var redactor = new SecretRedactor([SECRET, "zweites-geheimnis"]);

        var redacted = redactor.Redact($"Login failed for {SECRET}; retried with {SECRET} and zweites-geheimnis.");

        Assert.That(redacted, Is.EqualTo($"Login failed for {SecretRedactor.MASK}; retried with {SecretRedactor.MASK} and {SecretRedactor.MASK}."));
    }

    [Test]
    public void ALongerSecretIsRemovedBeforeAShorterOneInsideIt()
    {
        var redactor = new SecretRedactor(["4711", SECRET]);

        Assert.That(redactor.Redact($"Password: {SECRET}"), Is.EqualTo($"Password: {SecretRedactor.MASK}"), "No part of the longer secret may stay behind.");
    }

    [Test]
    public void ASecretCountsInEveryUnicodeForm()
    {
        var composed = "geheim-\u00E4-日本";
        var decomposed = "geheim-a\u0308-日本";
        var redactor = new SecretRedactor([composed]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(redactor.Redact($"echo {decomposed}"), Is.EqualTo($"echo {SecretRedactor.MASK}"), "A server may answer with the decomposed form.");
            Assert.That(new SecretRedactor([decomposed]).Redact($"echo {composed}"), Is.EqualTo($"echo {SecretRedactor.MASK}"));
        }
    }

    [Test]
    public void ASecretOfWhiteSpaceOnlyIsLeftAlone()
    {
        var redactor = new SecretRedactor([" ", "", "\t"]);

        Assert.That(redactor.Redact("Nothing to hide here."), Is.EqualTo("Nothing to hide here."));
    }

    [Test]
    public void ShorteningComesAfterRemoving()
    {
        var redactor = new SecretRedactor([SECRET]);

        var shortened = redactor.RedactAndShorten($"Failed: {SECRET}", 12);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shortened, Has.Length.LessThanOrEqualTo(12));
            Assert.That(shortened, Does.Not.Contain("synthetic"), "Shortening first would leave the beginning of the secret behind.");
            Assert.That(shortened, Does.EndWith("…"));
        }
    }

    [TestCase("abc😀😀😀", 7, "abc😀…", Description = "An emoji takes two chars and is never cut in half.")]
    [TestCase("xa\u0308yz", 3, "x…", Description = "A decomposed ä stays together with its diaeresis.")]
    [TestCase("ß € ж 日本 한", 6, "ß € ж…")]
    public void ShorteningKeepsWholeCharacters(string text, int maxLength, string expected)
    {
        Assert.That(SecretRedactor.NONE.RedactAndShorten(text, maxLength), Is.EqualTo(expected));
    }

    [Test]
    public void AShortTextStaysAsItIs()
    {
        Assert.That(SecretRedactor.NONE.RedactAndShorten("short", 100), Is.EqualTo("short"));
    }
}