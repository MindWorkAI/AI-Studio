using System.Text.Json;

namespace AIStudio.Assistants.BeyondFactsLab;

public sealed partial class BeyondFactsLabStore
{
    /// <summary>
    /// The file in the folder of the step "Values and perspectives" which holds the stories of the window "Another
    /// reality".
    /// </summary>
    private const string STORIES_FILE_NAME = "stories.json";

    /// <summary>
    /// Loads the stories of the window "Another reality" of a preparation.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="token">Cancels the loading.</param>
    /// <returns>The stories; empty when the lab told none yet.</returns>
    /// <exception cref="InvalidDataException">The stories are damaged, or a newer version of AI Studio stored them.</exception>
    public async Task<BflStoryCollection> LoadStoriesAsync(Guid projectId, CancellationToken token = default)
    {
        await this.InitializeAsync(token);
        return await this.LoadStoriesWithoutInitializeAsync(projectId, token) ?? new BflStoryCollection();
    }

    /// <summary>
    /// Stores the perspective which the person entered in the window "Another reality" of a preparation.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="perspective">The perspective; empty when the person cleared it.</param>
    /// <param name="token">Cancels the storing.</param>
    /// <returns>The preparation, with the time of its last change.</returns>
    /// <exception cref="FileNotFoundException">The preparation does not exist.</exception>
    /// <exception cref="InvalidDataException">The stories are damaged, or a newer version of AI Studio stored them; they stay as they are.</exception>
    public Task<BflProject> SaveStoryPerspectiveAsync(Guid projectId, string perspective, CancellationToken token = default) => this.ChangeStoriesAsync(projectId, stories => stories.PerspectiveDraft = perspective, token);

    /// <summary>
    /// Adds a story to the window "Another reality" of a preparation.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="story">The story.</param>
    /// <param name="token">Cancels the storing.</param>
    /// <returns>The preparation, with the time of its last change.</returns>
    /// <exception cref="FileNotFoundException">The preparation does not exist.</exception>
    /// <exception cref="InvalidDataException">The stories are damaged, or a newer version of AI Studio stored them; they stay as they are.</exception>
    public Task<BflProject> AddStoryAsync(Guid projectId, BflStory story, CancellationToken token = default) => this.ChangeStoriesAsync(projectId, stories => stories.Stories.Add(story), token);

    /// <summary>
    /// Deletes a story of the window "Another reality" of a preparation. A story which is no longer there is fine.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="storyId">The ID of the story.</param>
    /// <param name="token">Cancels the deleting.</param>
    /// <returns>The preparation, with the time of its last change.</returns>
    /// <exception cref="FileNotFoundException">The preparation does not exist.</exception>
    /// <exception cref="InvalidDataException">The stories are damaged, or a newer version of AI Studio stored them; they stay as they are.</exception>
    public Task<BflProject> DeleteStoryAsync(Guid projectId, Guid storyId, CancellationToken token = default) => this.ChangeStoriesAsync(projectId, stories => stories.Stories.RemoveAll(story => story.Id == storyId), token);

    /// <summary>
    /// Changes the stories of a preparation while holding its lock, so that a story the lab adds and a perspective the
    /// person enters at the same time both remain.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="change">The change.</param>
    /// <param name="token">Cancels the storing.</param>
    /// <returns>The preparation, with the time of its last change.</returns>
    private async Task<BflProject> ChangeStoriesAsync(Guid projectId, Action<BflStoryCollection> change, CancellationToken token)
    {
        await this.InitializeAsync(token);
        var gate = this.GetLock(projectId);
        await gate.WaitAsync(token);
        try
        {
            var project = await this.LoadRequiredWithoutInitializeAsync(projectId, token);

            // Stories which a newer version stored, or which are damaged, stay as they are:
            var stories = await this.LoadStoriesWithoutInitializeAsync(projectId, token) ?? new BflStoryCollection();
            change(stories);

            stories.SchemaVersion = BflStoryCollection.CURRENT_SCHEMA_VERSION;
            await WriteTextAtomicAsync(this.StoriesPath(projectId), JsonSerializer.Serialize(stories, JSON_OPTIONS), token);

            project.ModifiedAtUtc = DateTimeOffset.UtcNow;
            await this.StoreProjectAsync(project, token);
            return project;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Loads the stories of a preparation from their file.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    /// <param name="token">Cancels the loading.</param>
    /// <returns>The stories, or null when the file does not exist.</returns>
    /// <exception cref="InvalidDataException">The stories are damaged, or a newer version of AI Studio stored them.</exception>
    private async Task<BflStoryCollection?> LoadStoriesWithoutInitializeAsync(Guid projectId, CancellationToken token)
    {
        var path = this.StoriesPath(projectId);
        if (!File.Exists(path))
            return null;

        BflStoryCollection? stories;
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65_536, true);
            stories = await JsonSerializer.DeserializeAsync<BflStoryCollection>(stream, JSON_OPTIONS, token);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new InvalidDataException("This version of AI Studio cannot open the stories.", exception);
        }

        if (stories is null || stories.SchemaVersion is < 1 or > BflStoryCollection.CURRENT_SCHEMA_VERSION || IsNull(stories.PerspectiveDraft) || IsNull(stories.Stories) || stories.Stories.Any(IsBroken))
            throw new InvalidDataException("This version of AI Studio cannot open the stories.");

        return stories;
    }

    /// <summary>
    /// Tells whether a stored story lacks something every story has.
    /// </summary>
    /// <param name="story">The story.</param>
    private static bool IsBroken(BflStory? story) => story is null || !Enum.IsDefined(story.Kind) || !Enum.IsDefined(story.SearchOutcome) || IsNull(story.Perspective) || IsNull(story.Text) || IsNull(story.Author) || IsNull(story.Work) || IsNull(story.Url) || IsNull(story.Quote) || IsNull(story.SearchedEventTopic) || IsNull(story.SearchQueries) || story.SearchQueries.Any(IsNull) || IsNull(story.Pages) || story.Pages.Any(page => IsNull(page) || IsNull(page.Title) || IsNull(page.Url));

    /// <summary>
    /// Gets the file with the stories of a preparation.
    /// </summary>
    /// <param name="projectId">The ID of the preparation.</param>
    private string StoriesPath(Guid projectId) => Path.Combine(this.ProjectDirectory(projectId), STEPS_DIRECTORY_NAME, BflStep.VALUES_AND_PERSPECTIVES.FolderName, STORIES_FILE_NAME);
}