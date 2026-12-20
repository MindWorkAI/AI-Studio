namespace AIStudio.Tools.Git;

/// <summary>
/// What AI Studio knows about one Git work tree, read from the files Git keeps.
/// </summary>
/// <param name="WorkTreePath">The full path of the folder which holds the checked out files and the .git entry.</param>
/// <param name="GitDirectory">The full path of the folder in which Git keeps the state of this work tree, e.g. .git, or a folder below .git/worktrees for a linked work tree.</param>
/// <param name="Branch">The checked out branch, in Unicode normalization form C, or null when no branch is checked out, e.g. for a detached HEAD, or when HEAD cannot be read.</param>
/// <param name="IsGitAtWork">Whether a Git command is changing the work tree right now, which Git tells by its index.lock.</param>
public sealed record GitWorkTreeState(string WorkTreePath, string GitDirectory, string? Branch, bool IsGitAtWork);