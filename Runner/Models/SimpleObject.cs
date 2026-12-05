// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Runner.Models;

public class SimpleObject
{
    public int i;
    public string s;
    public float f;
    public double d;
    public char c;

    public SimpleObject()
    {
        i = 0;
        s = "s";
        f = 0.0f;
        d = 0.0;
        c = 'c';
    }
}