using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Settings;

/// <summary>
/// Reads and writes an enumeration of the settings where one property needs another value for an unknown name than
/// UnknownSettingsValues has for the enumeration.
/// </summary>
/// <param name="whenUnknown">What an unknown name counts as.</param>
/// <typeparam name="TEnum">The enumeration.</typeparam>
internal abstract class SettingsEnumConverter<TEnum>(TEnum whenUnknown) : JsonConverter<TEnum> where TEnum : struct, Enum
{
    /// <inheritdoc />
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => (TEnum)TolerantEnumConverter.ReadName(ref reader, typeof(TEnum), whenUnknown);

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}