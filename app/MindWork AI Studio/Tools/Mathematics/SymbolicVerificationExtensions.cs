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
}