namespace AIStudio.Tools.FileReading;

/// <summary>
/// How a part of a file ended, as the runtime tells it.
/// </summary>
/// <param name="IsComplete">Whether the part arrived whole. When reading stopped at the character limit before, the part goes on at ResumeUnit.</param>
/// <param name="ResumeUnit">The unit at which an incomplete part goes on, or null for a file without units.</param>
/// <param name="MoreFollows">Whether the file holds more content behind what arrived, inside the part or behind it.</param>
/// <param name="LastUnit">The last unit of the file, once the runtime knows it.</param>
public sealed record FilePartEnd(bool IsComplete, int? ResumeUnit, bool MoreFollows, int? LastUnit);