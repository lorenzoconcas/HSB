// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Components;

/// <summary>
/// An <c>application/x-www-form-urlencoded</c> body: names and values are percent-decoded (<c>+</c> is a space),
/// a name without a value is an empty value, and when a name repeats the first occurrence wins.
/// </summary>
public class Form
{
    private readonly Dictionary<string, string> parts = new(StringComparer.Ordinal);

    internal Form(string body)
    {
        foreach (var pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            var name = Decode(separator < 0 ? pair : pair[..separator]);
            var value = separator < 0 ? "" : Decode(pair[(separator + 1)..]);

            if (name.Length > 0)
            {
                parts.TryAdd(name, value);
            }
        }
    }

    /// <summary>The names present in the form, in the order they first appeared.</summary>
    public IReadOnlyCollection<string> Keys => parts.Keys;

    /// <summary>The value of a field, or an empty string when the field is absent.</summary>
    public string Get(string value)
    {
        return parts.TryGetValue(value, out var found) ? found : "";
    }

    public bool TryGet(string name, out string value)
    {
        return parts.TryGetValue(name, out value!);
    }

    private static string Decode(string text)
    {
        try
        {
            return Uri.UnescapeDataString(text.Replace('+', ' '));
        }
        catch (UriFormatException)
        {
            return text; // a malformed escape is kept as typed instead of failing the whole request
        }
    }
}
