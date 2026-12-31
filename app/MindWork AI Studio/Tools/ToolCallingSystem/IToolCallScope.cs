namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What a call would work on, as its tool found out while describing it, such as the mails which fit its conditions.
/// </summary>
/// <remarks>
/// The arguments of a call may say in general what it works on, and by the time the user confirms it, more may fit them. A
/// tool which changes or deletes something then keeps to the scope the user was told about, see
/// ToolExecutionContext.ConfirmedCall. Each such tool has a type of its own. The user never sees it, and nobody stores it.
/// </remarks>
public interface IToolCallScope;