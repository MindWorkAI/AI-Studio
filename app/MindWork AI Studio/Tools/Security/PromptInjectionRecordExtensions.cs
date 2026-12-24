using System.Text;

using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Security;

public static class PromptInjectionRecordExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(PromptInjectionRecordExtensions).Namespace, nameof(PromptInjectionRecordExtensions));

    extension(PromptInjectionRecord record)
    {
        /// <summary>
        /// Says how many more passages were removed than the record holds, or nothing when it holds them all.
        /// </summary>
        public string UnlistedPassagesNote => (record.RedactedCount - record.Findings.Count) switch
        {
            <= 0 => string.Empty,
            1 => TB("And one more passage."),
            var count => string.Format(TB("And {0} more passages."), count.CompactCount()),
        };
    }

    /// <param name="records">What was filtered so far, with one record per source.</param>
    extension(IReadOnlyList<PromptInjectionRecord> records)
    {
        /// <summary>
        /// Returns the records together with what was filtered out of one more piece of content.
        /// </summary>
        /// <remarks>
        /// Results of one source, such as two passages of one file or the mails of one mailbox, share
        /// one record: the user cares about the file, not about how many pieces it was read in. The
        /// list and its records stay as they are, since the user interface may read them meanwhile.
        /// </remarks>
        /// <param name="result">What was filtered out of the content.</param>
        /// <returns>The records in the order their sources came in.</returns>
        public List<PromptInjectionRecord> Including(PromptInjectionScanResult result)
        {
            var updatedRecords = new List<PromptInjectionRecord>(records);
            var index = updatedRecords.FindIndex(record => record.Source == result.Source);
            if (index < 0)
            {
                index = updatedRecords.Count;
                updatedRecords.Add(new()
                {
                    SourceKind = result.Source.Kind,
                    SourceName = result.Source.NotificationLabel,
                    SourceLabel = result.Source.Label,
                });
            }

            var known = updatedRecords[index];
            updatedRecords[index] = known with
            {
                Findings = known.Findings.Concat(result.Findings).Distinct().Take(PromptInjectionRecord.MAX_FINDINGS).ToList(),
                RedactedCount = known.RedactedCount + result.RedactedCount,
            };

            return updatedRecords;
        }

        /// <summary>
        /// Writes the records as a Markdown table, such as for a report of a false alarm.
        /// </summary>
        /// <remarks>
        /// Names each source by its short name only: a path tells more than the reader of a report needs, such
        /// as the name of the user. The rule keeps its technical name, by which the developers find it.
        /// </remarks>
        /// <returns>The table with one row per finding.</returns>
        public string ToMarkdownTable()
        {
            var rows = new List<IReadOnlyList<string>>();
            foreach (var record in records)
            {
                var kind = MarkdownTable.EscapeCell(record.SourceKind.DisplayName);
                var source = MarkdownTable.CodeCell(record.SourceName);
                foreach (var finding in record.Findings)
                    rows.Add([kind, source, MarkdownTable.EscapeCell(finding.Category.DisplayName), MarkdownTable.CodeCell(finding.RuleId), MarkdownTable.CodeCell(finding.Sentence), MarkdownTable.CodeCell(finding.Removed)]);

                if (record.UnlistedPassagesNote is { Length: > 0 } note)
                    rows.Add([kind, source, MarkdownTable.EscapeCell(note), string.Empty, string.Empty, string.Empty]);
            }

            var markdown = new StringBuilder();
            MarkdownTable.Append(markdown, [TB("Source type"), TB("Source"), TB("Suspected attack"), TB("Rule"), TB("Sentence"), TB("Removed passage")], rows);
            return markdown.ToString();
        }
    }
}