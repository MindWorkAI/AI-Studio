namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Names one secret tool setting in the keyring, as "tool::ownerId::fieldName".
/// </summary>
/// <param name="OwnerId">The settings owner of the tool, see ToolSettingsService.GetSettingsOwnerId.</param>
/// <param name="FieldName">The setting, as the schema of the tool names it.</param>
internal sealed record ToolSettingsSecretId(string OwnerId, string FieldName) : ISecretId
{
    public string SecretId => this.OwnerId;

    public string SecretName => this.FieldName;
}