using System.Text;
using System.Text.Json;

namespace AtPet.Core.Pets;

/// <summary>
/// Reads JSON written by strangers. Once <see cref="Parse"/> returned, no accessor below can throw:
/// missing, null and mistyped values all look absent.
/// </summary>
internal static class PetJson
{
    public static JsonElement Parse(string text)
    {
        byte[] json = Encoding.UTF8.GetBytes(text);
        try
        {
            // An escaped half of a surrogate pair is only noticed when its string is read, so read them all now.
            var reader = new Utf8JsonReader(json);
            while (reader.Read())
                if (reader.TokenType is JsonTokenType.PropertyName or JsonTokenType.String) reader.GetString();
            return JsonElement.Parse(json);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new PetException(PetProblem.InvalidJson, ex.Message, ex);
        }
    }

    extension(JsonElement value)
    {
        public bool IsMissing => value.ValueKind == JsonValueKind.Undefined;

        public JsonElement Field(string key) =>
            value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field) &&
            field.ValueKind != JsonValueKind.Null ? field : default;

        public string? Text(string key) =>
            value.Field(key) is { ValueKind: JsonValueKind.String } field &&
            field.GetString() is { } text && !string.IsNullOrWhiteSpace(text) ? text : null;

        public double? Number() => value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

        /// <summary>Null unless this is a whole number. Huge values saturate instead of wrapping around.</summary>
        public int? Integer() =>
            value.Number() is { } number && number == Math.Floor(number)
                ? (int)Math.Clamp(number, int.MinValue, int.MaxValue) : null;
    }
}
