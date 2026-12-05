// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text.Json;

namespace HSB.Routing;

/// <summary>Turns the text of a route, query or body value into the type of a parameter. Culture never matters.</summary>
internal static class ValueConverter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly Dictionary<Type, Func<string, object>> Scalars = new()
    {
        [typeof(string)] = v => v,
        [typeof(bool)] = v => bool.Parse(v),
        [typeof(char)] = v => char.Parse(v),
        [typeof(sbyte)] = v => sbyte.Parse(v, CultureInfo.InvariantCulture),
        [typeof(byte)] = v => byte.Parse(v, CultureInfo.InvariantCulture),
        [typeof(short)] = v => short.Parse(v, CultureInfo.InvariantCulture),
        [typeof(ushort)] = v => ushort.Parse(v, CultureInfo.InvariantCulture),
        [typeof(int)] = v => int.Parse(v, CultureInfo.InvariantCulture),
        [typeof(uint)] = v => uint.Parse(v, CultureInfo.InvariantCulture),
        [typeof(long)] = v => long.Parse(v, CultureInfo.InvariantCulture),
        [typeof(ulong)] = v => ulong.Parse(v, CultureInfo.InvariantCulture),
        // no thousands separators: "1,5" is a mistake, not fifteen
        [typeof(float)] = v => float.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture),
        [typeof(double)] = v => double.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture),
        [typeof(decimal)] = v => decimal.Parse(v, NumberStyles.Number & ~NumberStyles.AllowThousands, CultureInfo.InvariantCulture),
        [typeof(Guid)] = v => Guid.Parse(v),
        [typeof(DateTime)] = v => DateTime.Parse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        [typeof(DateTimeOffset)] = v => DateTimeOffset.Parse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        [typeof(DateOnly)] = v => DateOnly.Parse(v, CultureInfo.InvariantCulture),
        [typeof(TimeOnly)] = v => TimeOnly.Parse(v, CultureInfo.InvariantCulture),
        [typeof(TimeSpan)] = v => TimeSpan.Parse(v, CultureInfo.InvariantCulture)
    };

    private static Type Plain(Type type) => Nullable.GetUnderlyingType(type) ?? type;

    /// <summary>Whether a route or query value can be converted to this type.</summary>
    public static bool IsScalar(Type type) => Plain(type).IsEnum || Scalars.ContainsKey(Plain(type));

    /// <summary>Throws <see cref="FormatException"/> when the text is not a value of the type.</summary>
    public static object FromText(string text, Type type)
    {
        var target = Plain(type);
        try
        {
            if (!target.IsEnum)
            {
                return Scalars[target](text);
            }

            var value = Enum.Parse(target, text, ignoreCase: true);
            return Enum.IsDefined(target, value) || target.IsDefined(typeof(FlagsAttribute), false)
                ? value
                : throw new FormatException($"'{text}' is not a {target.Name}");
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        {
            throw new FormatException($"'{text}' is not a {target.Name}", e);
        }
    }

    /// <summary>Throws <see cref="FormatException"/> when the JSON value does not fit the type.</summary>
    public static object? FromJson(JsonElement element, Type type)
    {
        // a number, boolean or enum written as a string is accepted
        if (element.ValueKind == JsonValueKind.String && type != typeof(string) && IsScalar(type))
        {
            return FromText(element.GetString()!, type);
        }

        try
        {
            return element.Deserialize(type, Json);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            throw new FormatException($"The value is not a {Plain(type).Name}", e);
        }
    }
}
