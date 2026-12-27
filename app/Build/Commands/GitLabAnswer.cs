using System.Net;
using System.Text.Json.Nodes;

using Build.Tools;

namespace Build.Commands;

/// <summary>
/// An answer of the REST API of GitLab.
/// </summary>
/// <param name="Status">The HTTP status of the answer.</param>
/// <param name="Json">The content of the answer, or null when it holds no JSON.</param>
public sealed record GitLabAnswer(HttpStatusCode Status, JsonNode? Json)
{
    /// <summary>
    /// Whether GitLab did what the request asked for.
    /// </summary>
    public bool IsSuccess => (int)this.Status is >= 200 and < 300;

    /// <summary>
    /// Describes the answer in one line, with the message of GitLab when it sent one, e.g., 403 Forbidden: 403 Forbidden.
    /// </summary>
    public string Description
    {
        get
        {
            var status = $"{(int)this.Status} {this.Status}";
            var message = JsonFields.ReadString(this.Json, "message") ?? JsonFields.ReadString(this.Json, "error") ?? (this.Json as JsonObject)?["message"]?.ToJsonString();
            return message is null ? status : $"{status}: {message}";
        }
    }

    /// <summary>
    /// Ends mirroring to GitLab, unless GitLab did what the request asked for.
    /// </summary>
    /// <param name="what">What the request was for, e.g., "list the files of the package".</param>
    /// <returns>The answer, for chaining.</returns>
    public GitLabAnswer EnsureSuccess(string what) => this.IsSuccess ? this : throw new GitLabException($"GitLab refused to {what}: {this.Description}");
}