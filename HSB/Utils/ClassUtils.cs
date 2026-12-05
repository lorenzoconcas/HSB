// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;

namespace HSB.Utils;

internal static class ClassUtils
{
    public static List<Type> GetClassesWithAttribute<T>() where T : Attribute
    {
        string[] excludeList = ["System", "Microsoft", "Internal"];

        var assemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.FullName != null)
            .Where(a => !excludeList.Any(e => a.FullName!.StartsWith(e)));

        var types = new List<Type>();

        foreach (var assembly in assemblies)
        {
            try
            {
                types.AddRange(assembly.GetTypes());
            }
            catch (ReflectionTypeLoadException ex)
            {
                types.AddRange(ex.Types.Where(t => t != null)!);
            }
        }

        return types
            .Where(t => t.IsClass)
            .Where(t => t.GetCustomAttribute<T>() != null)
            .ToList();
    }

    public static List<MethodInfo> GetClassMethods(Type type)
    {
        return type
            .GetMethods()
            .ToList();
    }
}