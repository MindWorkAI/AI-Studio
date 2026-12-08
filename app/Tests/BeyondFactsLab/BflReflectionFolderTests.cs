using System.Globalization;

using AIStudio.Assistants.BeyondFactsLab;
using AIStudio.Chat;

namespace AIStudio.Tests.BeyondFactsLab;

/// <summary>
/// Checks how the BeyondFacts Lab puts the reflection folder together, without a model.
/// </summary>
/// <remarks>
/// The folder repeats what the person confirmed word for word, and it is meant to be passed on: personal disclosures
/// stay out unless the person includes them.
/// </remarks>
[TestFixture]
public sealed class BflReflectionFolderTests
{
    private static readonly DateTimeOffset NOW = new(2026, 11, 10, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public void AConfirmedWorkStateAppearsWordForWordUnderItsStep()
    {
        var workStates = new Dictionary<BflStep, BflWorkState>();
        Confirm(workStates, BflStep.KNOWLEDGE, new() { ["ESTABLISHED"] = "Gesichert-4711\n\n- mit Liste" });
        var established = BflWorkStateSections.ForStep(BflStep.KNOWLEDGE).Single(section => section.Key == "ESTABLISHED");

        var folder = Build(workStates);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folder, Does.Contain($"## {BflStep.KNOWLEDGE.Title}\n"));
            Assert.That(folder, Does.Contain($"### {established.Title}\n\nGesichert-4711\n\n- mit Liste\n"));
            Assert.That(folder.IndexOf("Gesichert-4711", StringComparison.Ordinal), Is.GreaterThan(folder.IndexOf($"## {BflStep.KNOWLEDGE.Title}", StringComparison.Ordinal)));
        }
    }

    [Test]
    public void ADraftNeverAppears()
    {
        var workStates = new Dictionary<BflStep, BflWorkState>
        {
            [BflStep.KNOWLEDGE] = new() { Draft = new(StringComparer.Ordinal) { ["ESTABLISHED"] = "ENTWURF-4711" } },
        };

        Assert.That(Build(workStates), Does.Not.Contain("ENTWURF-4711"));
    }

    [Test]
    public void EveryStepAppearsInItsOrderAlsoWithoutAConfirmation()
    {
        var folder = Build(new Dictionary<BflStep, BflWorkState>());
        var positions = BflStep.All.Select(step => folder.IndexOf($"## {step.Title}\n", StringComparison.Ordinal)).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(positions, Has.All.GreaterThanOrEqualTo(0));
            Assert.That(positions, Is.Ordered);
        }
    }

    [Test]
    public void APersonalSectionStaysOutUnlessThePersonIncludesIt()
    {
        var workStates = new Dictionary<BflStep, BflWorkState>();
        Confirm(workStates, BflStep.VALUES_AND_PERSPECTIVES, new() { ["VALUES"] = "Gerechtigkeit", ["PERSONAL_INVOLVEMENT"] = "PERSÖNLICH-4711" });

        var without = Build(workStates);
        var with = Build(workStates, includePersonalDisclosures: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(without, Does.Not.Contain("PERSÖNLICH-4711"));
            Assert.That(without, Does.Contain("Gerechtigkeit"));
            Assert.That(with, Does.Contain("PERSÖNLICH-4711"));
        }
    }

    [Test]
    public void TheOpenPointsOfAllStepsAreGatheredAfterTheSteps()
    {
        var workStates = new Dictionary<BflStep, BflWorkState>();
        Confirm(workStates, BflStep.FRAMEWORK, new() { ["FORMAT"] = "Podium", ["OPEN_POINTS"] = "OFFEN-1" });
        Confirm(workStates, BflStep.STRATEGY, new() { ["OPEN_POINTS"] = "OFFEN-5" });

        var folder = Build(workStates);
        var lastStep = folder.IndexOf($"## {BflStep.RESULTS.Title}\n", StringComparison.Ordinal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folder.IndexOf("OFFEN-1", StringComparison.Ordinal), Is.GreaterThan(lastStep));
            Assert.That(folder.IndexOf("OFFEN-5", StringComparison.Ordinal), Is.GreaterThan(folder.IndexOf("OFFEN-1", StringComparison.Ordinal)));
            Assert.That(folder.IndexOf("OFFEN-1", StringComparison.Ordinal), Is.EqualTo(folder.LastIndexOf("OFFEN-1", StringComparison.Ordinal)), "The open points appear once.");
        }
    }

    [Test]
    public void TheMaterialIsListedByName()
    {
        var materials = new List<BflMaterial>
        {
            new() { Name = "Studie_2026.pdf", Kind = BflMaterialKind.DOCUMENT, AddedAtUtc = NOW },
            new() { Name = "Interview.m4a", Kind = BflMaterialKind.RECORDING, AddedAtUtc = NOW.AddMinutes(1) },
        };

        var folder = BflReflectionFolder.Build(new BflReflectionFolderInput("Panel", new Dictionary<BflStep, BflWorkState>(), Forms(), materials, new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>(), false, CultureInfo.InvariantCulture, new BflStoryCollection()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folder, Does.Contain("- Studie\\_2026\\.pdf ("));
            Assert.That(folder, Does.Contain("- Interview\\.m4a ("));
        }
    }

    [Test]
    public void TheConversationsAppearOnlyWhenThePersonAddsThem()
    {
        var conversations = new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>
        {
            [BflStep.STRATEGY] = [new(true, "FRAGE-4711"), new(false, "ANTWORT-4711")],
        };

        var without = Build(new Dictionary<BflStep, BflWorkState>());
        var with = Build(new Dictionary<BflStep, BflWorkState>(), conversations: conversations);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(without, Does.Not.Contain("FRAGE-4711"));
            Assert.That(with, Does.Contain("FRAGE-4711"));
            Assert.That(with.IndexOf("ANTWORT-4711", StringComparison.Ordinal), Is.GreaterThan(with.IndexOf("FRAGE-4711", StringComparison.Ordinal)));
        }
    }

    [Test]
    public void TheConversationOfAStepWithPersonalDisclosuresStaysOutUnlessThePersonIncludesThem()
    {
        var conversations = new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>
        {
            [BflStep.VALUES_AND_PERSPECTIVES] = [new(true, "BETROFFEN-4711")],
            [BflStep.STRATEGY] = [new(true, "STRATEGIE-4711")],
        };

        var without = Build(new Dictionary<BflStep, BflWorkState>(), conversations: conversations);
        var with = Build(new Dictionary<BflStep, BflWorkState>(), includePersonalDisclosures: true, conversations: conversations);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflReflectionFolder.MayHoldPersonalDisclosures(BflStep.VALUES_AND_PERSPECTIVES), Is.True);
            Assert.That(BflReflectionFolder.MayHoldPersonalDisclosures(BflStep.STRATEGY), Is.False);
            Assert.That(without, Does.Not.Contain("BETROFFEN-4711"));
            Assert.That(without, Does.Contain("STRATEGIE-4711"));
            Assert.That(with, Does.Contain("BETROFFEN-4711"));
        }
    }

    [Test]
    public void TheStoriesAppearOnlyWithPersonalDisclosuresOtherwiseOnlyHowManyOfEachKind()
    {
        var stories = Stories();

        var without = Build(new Dictionary<BflStep, BflWorkState>(), stories: stories);
        var with = Build(new Dictionary<BflStep, BflWorkState>(), includePersonalDisclosures: true, stories: stories);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(without, Does.Contain("- **Summaries of published texts:** 1\n- **Fictional\\, AI\\-generated scenes:** 2\n"));
            Assert.That(without, Does.Not.Contain("PERSPEKTIVE-4711"));
            Assert.That(without, Does.Not.Contain("SZENE-4711"));
            Assert.That(without, Does.Not.Contain("ZUSAMMENFASSUNG-4711"));
            Assert.That(with, Does.Contain("- **Perspective:** PERSPEKTIVE\\-4711\n"));
            Assert.That(with, Does.Contain("- **Source:** AUTORIN\\-4711\\: WERK\\-4711\n"));
            Assert.That(with, Does.Contain("SZENE-4711-1\nSZENE-4711-2\n"));
            Assert.That(with, Does.Contain("found no text from this perspective whose source the lab could check"));
            Assert.That(with.IndexOf("SZENE-4711-1", StringComparison.Ordinal), Is.LessThan(with.IndexOf("ZUSAMMENFASSUNG-4711", StringComparison.Ordinal)), "The stories appear in the order the person read them.");
        }
    }

    [Test]
    public void TheLinksAndTheTraceOfTheSearchNeverAppear()
    {
        var folder = Build(new Dictionary<BflStep, BflWorkState>(), includePersonalDisclosures: true, stories: Stories());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folder, Does.Not.Contain("LINK-4711"));
            Assert.That(folder, Does.Not.Contain("ANFRAGE-4711"));
            Assert.That(folder, Does.Not.Contain("SEITE-4711"));
            Assert.That(folder, Does.Not.Contain("THEMA-4711"));
            Assert.That(folder, Does.Not.Contain("ZITAT-4711"));
        }
    }

    [Test]
    public void WithoutStoriesTheFolderLeavesTheirSectionOut()
    {
        var folder = Build(new Dictionary<BflStep, BflWorkState>(), includePersonalDisclosures: true);

        Assert.That(folder, Does.Not.Contain("Stories from other perspectives"));
    }

    [Test]
    public void StoriesWhichThisVersionCannotReadAreNamed()
    {
        var folder = BflReflectionFolder.Build(new BflReflectionFolderInput("Panel", new Dictionary<BflStep, BflWorkState>(), Forms(), [], new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>(), true, CultureInfo.InvariantCulture, null));

        Assert.That(folder, Does.Contain("## Stories from other perspectives\n\n_AI Studio could not read the stories\\._\n"));
    }

    [Test]
    public void TheMessagesOfAConversationLeaveOutWhatThePersonNeverSaw()
    {
        var thread = BflThreadFactory.Create(new BflStepThreadLocation(Guid.NewGuid(), BflStep.STRATEGY));
        thread.Blocks.Add(Block(ChatRole.USER, "VERSTECKT-4711", hidden: true));
        thread.Blocks.Add(Block(ChatRole.AI, "Willkommen"));
        thread.Blocks.Add(Block(ChatRole.USER, "  Meine Frage  "));
        thread.Blocks.Add(Block(ChatRole.AI, " "));

        var messages = BflReflectionFolder.MessagesOf(thread);

        Assert.That(messages, Is.EqualTo(new[] { new BflConversationMessage(false, "Willkommen"), new BflConversationMessage(true, "Meine Frage") }));
    }

    [Test]
    public void TheNameOfThePreparationCannotBreakTheHeading()
    {
        var folder = BflReflectionFolder.Build(new BflReflectionFolderInput("Panel\n# Kopf", new Dictionary<BflStep, BflWorkState>(), Forms(), [], new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>(), false, CultureInfo.InvariantCulture, new BflStoryCollection()));

        Assert.That(folder.Split('\n')[0], Does.StartWith("# ").And.Contain("Panel").And.Contain("Kopf"));
    }

    [Test]
    public void EveryLineEndsWithLfAlsoWhenATextComesWithCrLf()
    {
        var workStates = new Dictionary<BflStep, BflWorkState>();
        Confirm(workStates, BflStep.KNOWLEDGE, new() { ["ESTABLISHED"] = "GESICHERT-1\r\nGESICHERT-2", ["OPEN_POINTS"] = "OFFEN-1\r\nOFFEN-2" });
        var conversations = new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>
        {
            [BflStep.STRATEGY] = [new(false, "ANTWORT-1\r\n\r\nANTWORT-2")],
        };

        var folder = Build(workStates, conversations: conversations);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folder, Does.Not.Contain("\r"), "The folder must never mix two kinds of line breaks, also not on Windows.");
            Assert.That(folder, Does.Contain("GESICHERT-1\nGESICHERT-2\n"));
            Assert.That(folder, Does.Contain("OFFEN-1\nOFFEN-2\n"));
            Assert.That(folder, Does.Contain("ANTWORT-1\n\nANTWORT-2\n"));
        }
    }

    private static string Build(IReadOnlyDictionary<BflStep, BflWorkState> workStates, bool includePersonalDisclosures = false, IReadOnlyDictionary<BflStep, IReadOnlyList<BflConversationMessage>>? conversations = null, BflStoryCollection? stories = null) => BflReflectionFolder.Build(new BflReflectionFolderInput("Panel", workStates, Forms(), [], conversations ?? new Dictionary<BflStep, IReadOnlyList<BflConversationMessage>>(), includePersonalDisclosures, CultureInfo.InvariantCulture, stories ?? new BflStoryCollection()));

    private static Dictionary<BflStep, BflStepFormData> Forms() => BflStep.All.ToDictionary(step => step, _ => new BflStepFormData());

    /// <summary>
    /// Gets a summary of a published text and two scenes, one of them told after the search found no source; the
    /// summary was read last.
    /// </summary>
    private static BflStoryCollection Stories() => new()
    {
        Stories =
        [
            new()
            {
                Id = Guid.NewGuid(),
                Kind = BflStoryKind.LITERATURE,
                Perspective = "Pflegende Angehörige",
                Text = "ZUSAMMENFASSUNG-4711",
                Author = "AUTORIN-4711",
                Work = "WERK-4711",
                Url = "https://example.org/LINK-4711",
                Quote = "ZITAT-4711",
                SearchOutcome = BflStorySearchOutcome.VERIFIED_SOURCE,
                SearchedEventTopic = "THEMA-4711",
                SearchQueries = ["ANFRAGE-4711"],
                Pages = [new() { Url = "https://example.org/SEITE-4711", Title = "SEITE-4711" }],
                CreatedAtUtc = NOW.AddMinutes(2),
            },
            new()
            {
                Id = Guid.NewGuid(),
                Kind = BflStoryKind.FICTIONAL_SCENE,
                Perspective = "PERSPEKTIVE-4711",
                Text = "SZENE-4711-1\r\nSZENE-4711-2",
                CreatedAtUtc = NOW,
            },
            new()
            {
                Id = Guid.NewGuid(),
                Kind = BflStoryKind.FICTIONAL_SCENE,
                Perspective = "Nachbarschaft",
                Text = "Eine weitere Szene.",
                SearchOutcome = BflStorySearchOutcome.NO_VERIFIED_SOURCE,
                SearchedEventTopic = "THEMA-4711",
                SearchQueries = ["ANFRAGE-4711"],
                CreatedAtUtc = NOW.AddMinutes(1),
            },
        ],
    };

    private static ContentBlock Block(ChatRole role, string text, bool hidden = false) => new()
    {
        Time = NOW,
        ContentType = ContentType.TEXT,
        Role = role,
        Content = new ContentText { Text = text },
        HideFromUser = hidden,
    };

    private static void Confirm(Dictionary<BflStep, BflWorkState> workStates, BflStep step, Dictionary<string, string> sections)
    {
        if (!workStates.TryGetValue(step, out var workState))
        {
            workState = new BflWorkState();
            workStates[step] = workState;
        }

        workState.Confirm(sections, BflStaleness.UpstreamRevisionsOf(step, workStates), BflStaleness.FingerprintOf(new BflStepFormData()), NOW);
    }
}