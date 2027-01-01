namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Checks which arguments an operation takes, for a tool whose arguments depend on what it is asked to do.
/// </summary>
/// <remarks>
/// The schema of such a tool can only mark an argument as optional. An argument which the operation does not use
/// is refused rather than ignored, since the model meant something by it, and one which the operation needs is
/// asked for by name.
/// </remarks>
/// <param name="operationName">The operation, as the model names it.</param>
/// <param name="argumentName">The argument which names the operation, or which decides in another way what the tool takes, such as how a loan is repaid.</param>
internal sealed class OperationArguments(string operationName, string argumentName = "operation")
{
    /// <summary>
    /// Refuses an argument which was given, but which the operation does not use.
    /// </summary>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="value">What the model gave for it, or null for nothing.</param>
    /// <param name="isUsed">Whether the operation uses it.</param>
    /// <exception cref="ArgumentException">The argument was given without being used.</exception>
    public void RefuseUnused(string argument, object? value, bool isUsed)
    {
        if (value is not null && !isUsed)
            throw new ArgumentException($"Argument '{argument}' is not used by the {argumentName} '{operationName}'. Leave it out.");
    }

    /// <summary>
    /// Asks for an argument which the operation needs, but which was not given.
    /// </summary>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="value">What the model gave for it, or null for nothing.</param>
    /// <param name="isRequired">Whether the operation needs it.</param>
    /// <param name="meaning">What the argument says, as a clause without a period, e.g., it names the point the variable approaches.</param>
    /// <exception cref="ArgumentException">The argument is missing.</exception>
    public void Require(string argument, object? value, bool isRequired, string meaning)
    {
        if (value is null && isRequired)
            throw new ArgumentException($"Argument '{argument}' is required for the {argumentName} '{operationName}': {meaning}.");
    }
}