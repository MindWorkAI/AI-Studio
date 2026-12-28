using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Settings;

/// <summary>
/// Tries to convert a JSON string to an enum value.
/// </summary>
/// <remarks>
/// When the target enum value does not exist, the value will be the one UnknownSettingsValues
/// has for the enum, or else the default value.
/// This converter handles enum values as property names and values.
/// <br/><br/>
/// We assume that enum names are in UPPER_SNAKE_CASE, and the JSON strings may be
/// in any case style (e.g., camelCase, PascalCase, snake_case, UPPER_SNAKE_CASE, etc.)
/// Only a single name counts, never a number nor several names at once, see EnumNames.
/// </remarks>
public sealed class TolerantEnumConverter : JsonConverter<object>
{
    private static readonly ILogger<TolerantEnumConverter> LOG = Program.LOGGER_FACTORY.CreateLogger<TolerantEnumConverter>();
    
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override object Read(ref Utf8JsonReader reader, Type enumType, JsonSerializerOptions options) => ReadName(ref reader, enumType, WhenUnknown(enumType));

    public override object ReadAsPropertyName(ref Utf8JsonReader reader, Type enumType, JsonSerializerOptions options) => ReadName(ref reader, enumType, WhenUnknown(enumType));

    public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString());
    }
    
    public override void WriteAsPropertyName(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
    {
        writer.WritePropertyName(value.ToString()!);
    }

    /// <summary>
    /// Reads the current token, a text or the name of a property, as the name of an enum value.
    /// </summary>
    /// <param name="reader">The reader, which stays at the token.</param>
    /// <param name="enumType">The enum type.</param>
    /// <param name="whenUnknown">The value to use when the enum type has none with this name.</param>
    /// <returns>The value with this name, or the one for unknown names.</returns>
    internal static object ReadName(ref Utf8JsonReader reader, Type enumType, object whenUnknown)
    {
        if (TryReadName(ref reader, enumType, out var value))
            return value;

        LOG.LogWarning("Cannot read '{Name}' as '{Enumeration}' enum. Using '{WhenUnknown}' instead.", reader.GetString(), enumType.Name, whenUnknown);
        return whenUnknown;
    }

    /// <summary>
    /// Reads the current token, a text or the name of a property, as the name of an enum value.
    /// </summary>
    /// <param name="reader">The reader, which stays at the token.</param>
    /// <param name="enumType">The enum type.</param>
    /// <param name="value">The value with this name, or null when the enum type has none.</param>
    /// <returns>True when the enum type has a value with this name.</returns>
    /// <exception cref="JsonException">The token is neither a text nor the name of a property.</exception>
    internal static bool TryReadName(ref Utf8JsonReader reader, Type enumType, [NotNullWhen(true)] out object? value)
    {
        //
        // Anything else is no name at all. Such settings are damaged, so they must not be read, and then stored,
        // with a value which nobody chose:
        //
        if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.PropertyName))
            throw new JsonException($"Cannot read the token type '{reader.TokenType}' as '{enumType.Name}' enum.");

        return EnumNames.TryParse(enumType, ConvertToUpperSnakeCase(reader.GetString()), out value);
    }

    private static object WhenUnknown(Type enumType) => UnknownSettingsValues.TryGet(enumType, out var value) ? value : Activator.CreateInstance(enumType)!;

    /// <summary>
    /// Converts a string to UPPER_SNAKE_CASE.
    /// </summary>
    /// <param name="text">The text to convert.</param>
    /// <returns>The converted text as UPPER_SNAKE_CASE.</returns>
    private static string ConvertToUpperSnakeCase(string? text)
    {
        // Handle null or empty strings:
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;
        
        // Create a string builder with the same length as the
        // input text. We will add underscores as needed, which
        // may increase the length -- we cannot predict how many
        // underscores will be added, so we just start with the
        // original length:
        var sb = new StringBuilder(text.Length);
        
        // State to track if the last character was lowercase.
        // This helps to determine when to add underscores:
        var lastCharWasLowerCase = false;
        
        // Iterate through each character in the input text:
        foreach(var c in text)
        {
            // If the current character is uppercase and the last
            // character was lowercase, we need to add an underscore:
            if (char.IsUpper(c) && lastCharWasLowerCase)
                sb.Append('_');
			
            // Append the uppercase version of the current character:
            sb.Append(char.ToUpperInvariant(c));
            
            // Keep track of whether the current character is lowercase:
            lastCharWasLowerCase = char.IsLower(c);
        }
	
        return sb.ToString();
    }
}