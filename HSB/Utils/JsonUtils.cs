using System.Text.Json;

namespace HSB.Utils;

internal static class JsonUtils
{
    /// <summary>Finds a property ignoring case, so "publicUrl", "PublicUrl" and "PublicURL" are the same key.</summary>
    public static bool Find(JsonElement json, string name, out JsonElement value)
    {
        if (json.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in json.EnumerateObject())
            {
                if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }
}
