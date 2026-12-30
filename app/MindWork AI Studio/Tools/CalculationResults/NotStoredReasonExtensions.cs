using System.Globalization;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Words why a calculation result was not stored.
/// </summary>
public static class NotStoredReasonExtensions
{
    /// <param name="reason">Why the result was not stored.</param>
    extension(NotStoredReason reason)
    {
        /// <summary>
        /// What the model has to know about it, which follows on a sentence that names the result.
        /// </summary>
        public string DescriptionForModel => reason switch
        {
            NotStoredReason.TOO_LARGE => string.Create(CultureInfo.InvariantCulture, $"A stored result takes up at most {CalculationResultLimits.MAX_FILE_MEGABYTES:N0} MB, and this one takes up more."),
            NotStoredReason.NO_ROOM_LEFT => $"The stored results of a chat take up at most {CalculationResultLimits.MAX_GIGABYTES_PER_PLACE} GB together, and this one takes up more than what is left. There is room again in a new chat, or once the user deleted answers which stored results.",
            NotStoredReason.TOO_MANY_COLUMNS => string.Create(CultureInfo.InvariantCulture, $"A stored table has at most {CalculationResultLimits.MAX_TABLE_COLUMNS} columns, and this one has more."),
            _ => "Its file could not be written.",
        };
    }
}