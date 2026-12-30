using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Services;

public sealed partial class RustService
{
    /// <summary>
    /// Computes with a matrix of floating-point numbers in the Rust runtime, which is far faster there and works for large matrices.
    /// </summary>
    /// <remarks>
    /// This takes seconds for more than a thousand rows, and the runtime computes one matrix after the other. So never wait
    /// for it within a computation of MathComputationService, which would keep every other calculation waiting as well.<br/><br/>
    /// A failed call to the runtime comes back as an answer without success, never as a result.
    /// </remarks>
    /// <param name="request">The matrix and what to compute. All of its numbers are finite.</param>
    /// <param name="token">The cancellation token. The runtime finishes a computation it has begun all the same.</param>
    /// <returns>The result, or why there is none.</returns>
    public async Task<NumericalLinearAlgebraResponse> ComputeWithMatrixAsync(NumericalLinearAlgebraRequest request, CancellationToken token = default)
    {
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, "/mathematics/linear-algebra");
            message.Content = JsonContent.Create(request, options: JSON_OPTIONS);

            // Eigenvectors can take up more than 100 MB of JSON, which nobody needs in memory as a whole:
            using var response = await this.http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();

            var answer = await response.Content.ReadFromJsonAsync<NumericalLinearAlgebraResponse>(JSON_OPTIONS, token) ?? NumericalLinearAlgebraResponse.Failed("The runtime returned an empty response.");
            if (!answer.Success)
                this.logger?.LogError("The runtime could not compute with a matrix: {Message}", answer.Message);

            return answer;
        }

        // The client gives up after a while, which looks like a cancellation, too:
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            this.logger?.LogError(e, "Computing with a matrix failed in the runtime.");
            return NumericalLinearAlgebraResponse.Failed(e.Message);
        }
    }
}