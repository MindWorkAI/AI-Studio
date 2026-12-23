using System.Net;
using System.Text;
using System.Text.Json;

namespace AIStudio.Tests.Tools.Media;

/// <summary>
/// Plays the media jobs of the runtime for a test.
/// </summary>
/// <remarks>
/// It prepares nothing: every recording ends as the same few bytes, which begin as a WebM file does. The events are
/// spelled out in the wire format of the runtime, so a test fails as soon as the app stops understanding what the runtime
/// actually sends.
/// </remarks>
internal sealed class FakeMediaRuntime : HttpMessageHandler
{
    private static readonly byte[] WEBM = [0x1A, 0x45, 0xDF, 0xA3, 1, 2, 3];

    private string outputPath = string.Empty;

    /// <summary>
    /// Whether the runtime finds something to hear in the recording.
    /// </summary>
    public bool HasAudibleSignal { get; init; } = true;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        switch (request.RequestUri!.AbsolutePath)
        {
            case "/media/jobs":
                using (var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)))
                    this.outputPath = body.RootElement.GetProperty("output_path").GetString()!;

                await File.WriteAllBytesAsync(this.outputPath, WEBM, cancellationToken);
                return Answer("""{"job_id":"job"}""", "application/json");

            case "/media/jobs/job/events":
                var result = JsonSerializer.Serialize(new { output_path = this.outputPath, output_format = "webm", output_codec = "opus", detected_format = "mp3", detected_codec = "mp3", duration_ms = 1_000, pass_through = false, has_audible_signal = this.HasAudibleSignal });
                return Answer(string.Join("\n\n",
                    """data: {"phase":"PROBING","progress":0.0,"result":null,"error":null}""",
                    """data: {"phase":"TRANSCODING","progress":0.25,"result":null,"error":null}""",
                    """data: {"phase":"TRANSCODING","progress":0.75,"result":null,"error":null}""",
                    $$"""data: {"phase":"COMPLETED","progress":1.0,"result":{{result}},"error":null}""") + "\n\n", "text/event-stream");

            default:
                return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private static HttpResponseMessage Answer(string body, string mediaType) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
}