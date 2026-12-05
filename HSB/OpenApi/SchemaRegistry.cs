// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections;
using System.Reflection;
using HSB.OpenApi.Attributes;
using HSB.OpenApi.Models;

namespace HSB.OpenApi;

/// <summary>The schemas of one document: every <c>$ref</c> it hands out points to a component it has defined.</summary>
internal sealed class SchemaRegistry
{
    private readonly Dictionary<Type, string> names = [];

    public Dictionary<string, Schema> Components { get; } = [];

    /// <summary>The schema of a .NET type; classes become components and are referred to.</summary>
    public Schema For(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (Scalar(type) is { } scalar)
        {
            return new Schema {Type = scalar};
        }

        var framework = type.Namespace?.Split('.')[0] is "System" or "Microsoft";
        if (typeof(IDictionary).IsAssignableFrom(type) || ElementOf(type, typeof(IDictionary<,>)) != null || type == typeof(object) ||
            framework && !typeof(IEnumerable).IsAssignableFrom(type))
        {
            return new Schema {Type = "object"};
        }

        if (typeof(IEnumerable).IsAssignableFrom(type))
        {
            var element = type.IsArray ? type.GetElementType() : ElementOf(type, typeof(IEnumerable<>));
            return new Schema {Type = "array", Items = element == null ? new Schema() : For(element)};
        }

        return new Schema {Ref = $"#/components/schemas/{Define(type)}"};
    }

    /// <summary>Adds the component of a class or interface, once, and returns its name.</summary>
    public string Define(Type type)
    {
        if (names.TryGetValue(type, out var name))
        {
            return name;
        }

        name = Clean(type.Name);
        if (Components.ContainsKey(name))
        {
            name = Clean(type.FullName ?? type.Name);
        }

        for (var i = 2; Components.ContainsKey(name); i++)
        {
            name = $"{Clean(type.Name)}{i}";
        }

        // registered before its properties are read: a type may refer to itself
        names[type] = name;
        var properties = new Dictionary<string, Schema>();
        Components[name] = new Schema(type.GetCustomAttribute<ApiResponseModelAttribute>()?.Name ?? type.Name, properties)
        {
            Type = "object"
        };

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length == 0)
            {
                properties.TryAdd(property.Name, For(property.PropertyType));
            }
        }

        return name;
    }

    private static string? Scalar(Type type)
    {
        if (type == typeof(bool)) return "boolean";
        if (type == typeof(float) || type == typeof(double) || type == typeof(decimal)) return "number";
        if (type.IsEnum) return "string";
        if (type.IsPrimitive && type != typeof(char)) return "integer";
        if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) || type == typeof(Uri) ||
            type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(DateOnly) ||
            type == typeof(TimeOnly) || type == typeof(TimeSpan) || type == typeof(byte[])) return "string";
        return null;
    }

    private static Type? ElementOf(Type type, Type definition) => type.GetInterfaces().Append(type)
        .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == definition)?.GetGenericArguments()[^1];

    // component names are limited to letters, digits, '.', '-' and '_'
    private static string Clean(string name) =>
        new(name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray());
}
