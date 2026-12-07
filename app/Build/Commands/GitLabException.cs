namespace Build.Commands;

/// <summary>
/// Ends mirroring to GitLab, because GitLab refused a step which every further step builds on.
/// </summary>
/// <remarks>
/// GitLabMirror catches it, prints its message, and goes on with the summary, so that the other mirror keeps its
/// result. The message never contains the token.
/// </remarks>
/// <param name="message">What went wrong, in one line, for the output of the command.</param>
public sealed class GitLabException(string message) : Exception(message);