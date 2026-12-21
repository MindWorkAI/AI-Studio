using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Services;

public sealed partial class RustService
{
    public async Task<UpdateResponse> CheckForUpdate()
    {
        try
        {
            // The runtime asks up to three update sources, for at most 30 seconds each, before it answers.
            // This stays below the 100 seconds after which the client gives up anyway:
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(95));
            var response = await this.http.GetFromJsonAsync<UpdateResponse>("/updates/check", JSON_OPTIONS, cts.Token);
            
            if (response == default)
            {
                this.logger!.LogError("Failed to check for an update: the Rust endpoint returned an empty response.");
                return new UpdateResponse
                {
                    Error = true,
                    UpdateIsAvailable = false,
                    NewVersion = string.Empty,
                    Changelog = string.Empty
                };
            }

            if (response.Error)
                this.logger!.LogWarning("The Rust updater reported an error while checking for updates.");

            this.logger!.LogInformation($"Checked for an update: update available='{response.UpdateIsAvailable}'; error='{response.Error}'; next version='{response.NewVersion}'; changelog len='{response.Changelog.Length}'");
            return response;
        }
        catch (Exception e)
        {
            this.logger!.LogError(e, "Failed to check for an update.");
            return new UpdateResponse
            {
                Error = true,
                UpdateIsAvailable = false,
                NewVersion = string.Empty,
                Changelog = string.Empty
            };
        }
    }
    
    public async Task InstallUpdate()
    {
        try
        {
            await this.updateInstallationHttp.GetAsync("/updates/install");
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            throw;
        }
    }
}