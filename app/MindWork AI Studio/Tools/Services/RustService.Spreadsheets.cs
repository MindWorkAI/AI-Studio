using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Services;

public sealed partial class RustService
{
    /// <summary>
    /// Checks and computes the formulas of a table in the Rust runtime.
    /// </summary>
    /// <remarks>
    /// The runtime computes only what it knows to be safe and quick, and says what is wrong with every other formula. A
    /// failed call to the runtime comes back as an answer without success, never as a table without results.
    /// </remarks>
    /// <param name="request">The table and the values its formulas use.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The results, or why there are none.</returns>
    public async Task<ComputeFormulasResponse> ComputeFormulasAsync(ComputeFormulasRequest request, CancellationToken token = default)
    {
        try
        {
            using var response = await this.http.PostAsJsonAsync("/spreadsheet/formulas/compute", request, JSON_OPTIONS, token);
            response.EnsureSuccessStatusCode();

            var answer = await response.Content.ReadFromJsonAsync<ComputeFormulasResponse>(JSON_OPTIONS, token) ?? ComputeFormulasResponse.Failed("The runtime returned an empty response.");
            if (!answer.Success)
                this.logger?.LogError("The runtime could not compute the formulas of a table: {Message}", answer.Message);

            return answer;
        }

        // The client gives up after a while, which looks like a cancellation, too:
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            this.logger?.LogError(e, "Computing the formulas of a table failed in the runtime.");
            return ComputeFormulasResponse.Failed(e.Message);
        }
    }
}