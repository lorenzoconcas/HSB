// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Xunit;

namespace HSB.Tests;

/// <summary>
/// The public API of HSB is written down in PublicApi.txt. A change to it fails this test until the file is updated, so
/// that every addition and every break is seen in review. See docs-src/developers/reference/compatibility.md.
/// </summary>
public sealed class PublicApiTests
{
    [Fact]
    public void PublicApi_MatchesTheRecordedOne()
    {
        var folder = Path.GetDirectoryName(ThisFile())!;
        var recordedPath = Path.Combine(folder, "PublicApi.txt");
        var receivedPath = Path.Combine(folder, "PublicApi.received.txt");
        var actual = Describe(typeof(Server).Assembly);
        var recorded = File.Exists(recordedPath) ? File.ReadAllText(recordedPath).ReplaceLineEndings("\n") : "";

        if (actual == recorded)
        {
            File.Delete(receivedPath);
            return;
        }

        File.WriteAllText(receivedPath, actual);
        var before = recorded.Split('\n').ToHashSet();
        var after = actual.Split('\n').ToHashSet();
        Assert.Fail("The public API changed. If this is intended, replace PublicApi.txt with PublicApi.received.txt.\n" +
                    $"Removed:\n{string.Join('\n', before.Except(after).Take(30))}\nAdded:\n{string.Join('\n', after.Except(before).Take(30))}");
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;

    private const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static string Describe(Assembly assembly)
    {
        var text = new StringBuilder();
        foreach (var type in assembly.GetExportedTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            var kind = type.IsEnum ? "enum" : type.IsInterface ? "interface" : type.IsValueType ? "struct" :
                type.IsSubclassOf(typeof(MulticastDelegate)) ? "delegate" :
                type is {IsAbstract: true, IsSealed: true} ? "static class" : type.IsAbstract ? "abstract class" :
                type.IsSealed ? "sealed class" : "class";
            var parents = new[] {type.BaseType}.Concat(type.GetInterfaces().OrderBy(i => i.Name, StringComparer.Ordinal))
                .Where(t => t != null && t != typeof(object) && t != typeof(ValueType) && t != typeof(Enum) && t.IsPublic)
                .Select(t => Name(t!)).ToList();
            text.Append(kind).Append(' ').Append(Name(type));
            if (!type.IsEnum && parents.Count > 0) text.Append(" : ").Append(string.Join(", ", parents));
            text.Append('\n');

            var members = type.IsEnum
                ? Enum.GetNames(type).Select(n => $"{n} = {Convert.ToInt64(Enum.Parse(type, n))}")
                : type.GetMembers(Declared).Select(Member).OfType<string>().Order(StringComparer.Ordinal);
            foreach (var member in members) text.Append("    ").Append(member).Append('\n');
        }

        return text.ToString();
    }

    private static bool Visible(MethodBase? method) => method != null && (method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly);

    private static string Static(bool isStatic) => isStatic ? "static " : "";

    private static string? Member(MemberInfo member)
    {
        var obsolete = member.GetCustomAttribute<ObsoleteAttribute>() is { } o ? o.IsError ? "[Obsolete error] " : "[Obsolete] " : "";
        var text = member switch
        {
            ConstructorInfo c when Visible(c) && !c.IsStatic => $"new({Parameters(c)})",
            MethodInfo m when Visible(m) && !m.IsSpecialName && !m.Name.Contains('<') =>
                $"{Static(m.IsStatic)}{Name(m.ReturnType)} {m.Name}{Generics(m)}({Parameters(m)})",
            MethodInfo m when Visible(m) && m.Name.StartsWith("op_", StringComparison.Ordinal) =>
                $"static {Name(m.ReturnType)} {m.Name}({Parameters(m)})",
            PropertyInfo p when Visible(p.GetMethod) || Visible(p.SetMethod) =>
                $"{Static((p.GetMethod ?? p.SetMethod)!.IsStatic)}{Name(p.PropertyType)} {p.Name}" +
                (p.GetIndexParameters().Length > 0 ? "[]" : "") + " {" + (Visible(p.GetMethod) ? " get;" : "") +
                (Visible(p.SetMethod)
                    ? p.SetMethod!.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)) ? " init;" : " set;"
                    : "") + " }",
            FieldInfo f when f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly =>
                $"{(f.IsLiteral ? "const " : Static(f.IsStatic) + (f.IsInitOnly ? "readonly " : ""))}{Name(f.FieldType)} {f.Name}",
            EventInfo e when Visible(e.AddMethod) => $"event {Name(e.EventHandlerType!)} {e.Name}",
            _ => null
        };
        return text == null ? null : obsolete + text;
    }

    private static string Generics(MethodInfo method) =>
        method.IsGenericMethod ? $"<{string.Join(", ", method.GetGenericArguments().Select(Name))}>" : "";

    private static string Parameters(MethodBase method) => string.Join(", ", method.GetParameters().Select(p =>
        $"{Name(p.ParameterType)} {p.Name}{(p.IsOptional ? " = optional" : "")}"));

    private static string Name(Type type)
    {
        if (type.IsGenericParameter) return type.Name;
        if (type.IsByRef) return "ref " + Name(type.GetElementType()!);
        if (type.IsArray) return Name(type.GetElementType()!) + "[]";
        var name = (type.Namespace == null ? "" : type.Namespace + ".") +
                   (type.IsNested ? Name(type.DeclaringType!).Split('.').Last() + "+" : "") + type.Name;
        if (!type.IsGenericType) return name;
        var tick = name.IndexOf('`');
        return (tick < 0 ? name : name[..tick]) + "<" + string.Join(", ", type.GetGenericArguments().Select(Name)) + ">";
    }
}
