using System.Runtime.CompilerServices;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature.Arxiv;

/// <summary>
/// Loads the answers of arXiv in the Fixtures folder next to this file.
/// </summary>
/// <remarks>
/// The API sent them on 2026-12-31. The descriptions of the papers are in the public domain (CC0), see the terms of use of
/// the API.
/// </remarks>
internal static class ArxivFixtures
{
    /// <summary>
    /// A search for the phrase "active retrieval" and the word "generation", with 3 of 35 papers.
    /// </summary>
    public static string Search => Load("search.xml");

    /// <summary>
    /// A paper with an ID from before 2007, a journal, and a DOI.
    /// </summary>
    public static string PaperWithJournal => Load("paper-with-journal.xml");

    /// <summary>
    /// A search which found nothing.
    /// </summary>
    public static string NothingFound => Load("nothing-found.xml");

    /// <summary>
    /// The description of an error, which came with HTTP 500.
    /// </summary>
    public static string Error => Load("error.xml");

    private static string Load(string fileName, [CallerFilePath] string sourceFilePath = "") => File.ReadAllText(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "Fixtures", fileName));
}