namespace AIStudio.Tools.FileReading;

/// <summary>
/// How a part of a file ended, as the runtime tells it.
/// </summary>
/// <param name="IsComplete">Whether the part arrived whole. When reading stopped at the character limit before, the part goes on at ResumeUnit.</param>
/// <param name="ResumeUnit">The unit at which an incomplete part goes on, or null for a file without units.</param>
/// <param name="ResumeSheet">The sheet of a workbook in which an incomplete part goes on, by the name the facts give it, or null for any other file. Each sheet numbers its rows from 1, so ResumeUnit alone does not tell where.</param>
/// <param name="MoreFollows">Whether the file holds more content behind what arrived, inside the part or behind it.</param>
/// <param name="LastUnit">The last unit of the file, once the runtime knows it.</param>
public sealed record FilePartEnd(bool IsComplete, int? ResumeUnit, string? ResumeSheet, bool MoreFollows, int? LastUnit);