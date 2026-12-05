// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using HSB.Utils;

namespace HSB.Components;


/// <summary>
/// Represents a generic part of a multipart form
/// </summary>
public class FormPart
{
    public string ContentDisposition { get; set; }
    public string Name { get; set; }
    public byte[] Data { get; set; }

    internal FormPart(byte[] data)
    {
        int offset = ArrayExtensions.IndexOf(data, Encoding.UTF8.GetBytes("\r\n")) + 2;
        ContentDisposition = Encoding.UTF8.GetString(data[..offset]);
        Name = ContentDisposition.Split(";")[1].Split("=")[1].Replace("\"", "");
        Data = data[offset..^2];

    }

    internal FormPart(string contentDisposition, string name, byte[] data)
    {
        ContentDisposition = contentDisposition;
        Name = name;
        Data = data;
    }

    public virtual long Length => Data.LongLength;

    public override string ToString()
    {
        return "FormPart : " + ContentDisposition;
    }

    internal static FormPart Build(byte[] data)
    {
        var formPart = new FormPart(data);
        if (formPart.ContentDisposition.Contains("filename"))
        {
            return new FilePart(data);
        }
        return formPart;
    }
}
