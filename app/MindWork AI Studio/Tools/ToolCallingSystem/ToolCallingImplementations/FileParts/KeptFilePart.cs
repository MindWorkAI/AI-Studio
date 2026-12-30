using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// What of a part of a file fits into the room for it, see FilePartText.KeepWithin.
/// </summary>
/// <param name="Segments">The segments kept, in order; the last one may be cut.</param>
/// <param name="Rest">The request which reads on behind what was kept, or null when the whole part was kept.</param>
/// <param name="LeftOutFirstLine">Whether the first line of the file, which came along in front of the part, did not fit and was left out.</param>
/// <param name="Formulas">The formulas behind the rows kept, or null when the part has none.</param>
internal sealed record KeptFilePart(IReadOnlyList<FilePartSegment> Segments, FilePartRequest? Rest, bool LeftOutFirstLine, FileFormulas? Formulas = null);