using System.Text.Json;

namespace AtPet.Gateway.Http;

/// <summary>Senders are lenient with types, so a field of an unexpected type counts as missing.</summary>
internal static class JsonFields
{
    extension(JsonElement body)
    {
        /// <summary>The first of these fields that is a non-blank string, trimmed; otherwise empty.</summary>
        public string Text(params ReadOnlySpan<string> names)
        {
            foreach (string name in names)
            {
                if (body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    && value.GetString()!.Trim() is { Length: > 0 } text) return text;
            }
            return "";
        }

        /// <summary>Like <see cref="Text"/>, but shows structured values as JSON.</summary>
        public string TextOrJson(string name) => body.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.String
            ? value.ToString() : body.Text(name);

        public bool IsTrue(string name) => body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
    }
}
