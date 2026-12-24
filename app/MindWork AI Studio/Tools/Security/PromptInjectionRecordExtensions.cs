namespace AIStudio.Tools.Security;

public static class PromptInjectionRecordExtensions
{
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
    }
}