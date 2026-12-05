// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Utils;

internal static class DictionaryExtensions
{

    public static string DictToString(this IReadOnlyDictionary<string, string> obj)
    {
        return obj.Aggregate("", (current, v) => current + (v.Key + " - " + v.Value + "\n"));
    }
}