namespace HSB.Utils;

internal static class DictionaryExtensions
{

    public static string DictToString(this IReadOnlyDictionary<string, string> obj)
    {
        return obj.Aggregate("", (current, v) => current + (v.Key + " - " + v.Value + "\n"));
    }
}