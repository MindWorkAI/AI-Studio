namespace AIStudio.Tools.Mathematics;

/// <summary>
/// What the results of the tools call a verification.
/// </summary>
public static class SymbolicVerificationExtensions
{
    /// <param name="verification">The verification.</param>
    extension(SymbolicVerification verification)
    {
        /// <summary>
        /// The name of the verification in the result for the model.
        /// </summary>
        public string ResultName => verification switch
        {
            SymbolicVerification.PROVED => "proved",
            SymbolicVerification.PASSED => "passed",
            SymbolicVerification.FAILED => "failed",
            _ => "not_possible",
        };
    }

    extension(SymbolicVerification)
    {
        /// <summary>
        /// The verification with a name of ResultName; NOT_POSSIBLE without a name and for one which nobody knows, since nothing is known about the check then.
        /// </summary>
        /// <param name="name">The name, e.g., from the file of a stored result.</param>
        public static SymbolicVerification FromResultName(string? name) => Enum.GetValues<SymbolicVerification>().FirstOrDefault(verification => verification.ResultName.Equals(name, StringComparison.Ordinal), SymbolicVerification.NOT_POSSIBLE);
    }
}