namespace AIStudio.Tools.Databases.IndexStore;

/// <summary>
/// A stored chunk which goes to an embedding provider once more, to compare the vector it gets now with the stored one.
/// </summary>
/// <param name="ChunkId">The id of the chunk, which is also the id of its point in the vector store.</param>
/// <param name="Text">Its text, exactly as it went to the embedding provider.</param>
public sealed record ProbeChunk(string ChunkId, string Text);