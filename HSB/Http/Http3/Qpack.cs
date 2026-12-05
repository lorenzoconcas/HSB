// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using HSB.Http.Http2;

namespace HSB.Http.Http3;

/// <summary>A QPACK stream cannot be decoded (HTTP/3 error QPACK_DECOMPRESSION_FAILED).</summary>
internal sealed class QpackException(string message) : Exception(message);

/// <summary>
/// QPACK field-section coding (RFC 9204) restricted to the static table and literals: HSB announces a dynamic table
/// capacity of zero, so a conforming peer never references (or inserts into) a dynamic table. Huffman coding is the
/// same code as HPACK's.
/// </summary>
internal static class Qpack
{
    public static List<(string Name, string Value)> Decode(ReadOnlySpan<byte> section, int maxListBytes, int maxStringLength)
    {
        var position = 0;
        var requiredInsertCount = ReadInteger(section, ref position, 8);
        if (requiredInsertCount != 0)
        {
            throw new QpackException("the field section needs a dynamic table, which is disabled");
        }

        if (position >= section.Length)
        {
            throw new QpackException("truncated field section prefix");
        }

        ReadInteger(section, ref position, 7); // delta base: irrelevant without a dynamic table

        var headers = new List<(string Name, string Value)>();
        var listBytes = 0;
        while (position < section.Length)
        {
            var first = section[position];
            string name, value;
            if ((first & 0x80) != 0)
            {
                // indexed field line
                if ((first & 0x40) == 0)
                {
                    throw new QpackException("dynamic table reference");
                }

                var index = ReadInteger(section, ref position, 6);
                (name, value) = StaticEntry(index);
            }
            else if ((first & 0x40) != 0)
            {
                // literal field line with name reference: 01NT....
                if ((first & 0x10) == 0)
                {
                    throw new QpackException("dynamic table reference");
                }

                var index = ReadInteger(section, ref position, 4);
                name = StaticEntry(index).Name;
                value = ReadString(section, ref position, 7, maxStringLength);
            }
            else if ((first & 0x20) != 0)
            {
                // literal field line with literal name: 001NH...
                name = ReadString(section, ref position, 3, maxStringLength);
                value = ReadString(section, ref position, 7, maxStringLength);
            }
            else
            {
                throw new QpackException("post-base reference (dynamic table)");
            }

            listBytes += name.Length + value.Length + 32;
            if (listBytes > maxListBytes)
            {
                throw new QpackException("field section too large");
            }

            headers.Add((name, value));
        }

        return headers;
    }

    private static (string Name, string Value) StaticEntry(int index) =>
        index < QpackTables.Static.Length ? QpackTables.Static[index] : throw new QpackException($"static index {index} out of range");

    /// <summary>Prefix integer (RFC 7541 section 5.1, also used by QPACK).</summary>
    internal static int ReadInteger(ReadOnlySpan<byte> data, ref int position, int prefixBits)
    {
        try
        {
            return HpackDecoder.ReadInteger(data, ref position, prefixBits);
        }
        catch (HpackException e)
        {
            throw new QpackException(e.Message);
        }
    }

    private static string ReadString(ReadOnlySpan<byte> data, ref int position, int lengthPrefixBits, int maxLength)
    {
        if (position >= data.Length)
        {
            throw new QpackException("truncated field section");
        }

        var huffman = (data[position] & (1 << lengthPrefixBits)) != 0;
        var length = ReadInteger(data, ref position, lengthPrefixBits);
        if (length > data.Length - position || length > maxLength)
        {
            throw new QpackException("string longer than allowed");
        }

        var raw = data.Slice(position, length);
        position += length;
        try
        {
            return Encoding.Latin1.GetString(huffman ? HpackHuffman.Decode(raw, maxLength) : raw.ToArray());
        }
        catch (HpackException e)
        {
            throw new QpackException(e.Message);
        }
    }

    /// <summary>Encodes a response field section with static references and literals only.</summary>
    public static byte[] Encode(IEnumerable<(string Name, string Value)> headers)
    {
        using var output = new MemoryStream();
        output.WriteByte(0); // required insert count
        output.WriteByte(0); // delta base
        foreach (var (rawName, value) in headers)
        {
            var name = rawName.ToLowerInvariant();
            int exact = -1, nameOnly = -1;
            for (var i = 0; i < QpackTables.Static.Length; i++)
            {
                if (QpackTables.Static[i].Name != name)
                {
                    continue;
                }

                if (nameOnly < 0)
                {
                    nameOnly = i;
                }

                if (QpackTables.Static[i].Value == value)
                {
                    exact = i;
                    break;
                }
            }

            var secret = name is "authorization" or "cookie" or "set-cookie" or "proxy-authorization";
            if (exact >= 0 && !secret)
            {
                HpackEncoder.WriteInteger(output, exact, 6, 0xC0); // indexed, static
            }
            else if (nameOnly >= 0)
            {
                // literal with static name reference; N=1 for secrets so intermediaries never index them
                HpackEncoder.WriteInteger(output, nameOnly, 4, secret ? 0x70 : 0x50);
                WriteString(output, value, 7, 0x80);
            }
            else
            {
                // literal with literal name: 001NH + 3-bit length
                var bytes = Encoding.Latin1.GetBytes(name);
                WriteStringBytes(output, bytes, 3, 0x20 | (secret ? 0x10 : 0), 0x08);
                WriteString(output, value, 7, 0x80);
            }
        }

        return output.ToArray();
    }

    private static void WriteString(Stream output, string text, int prefixBits, int huffmanFlag) =>
        WriteStringBytes(output, Encoding.Latin1.GetBytes(text), prefixBits, 0, huffmanFlag);

    private static void WriteStringBytes(Stream output, byte[] bytes, int prefixBits, int flags, int huffmanFlag)
    {
        var huffmanLength = HpackHuffman.EncodedLength(bytes);
        if (huffmanLength < bytes.Length)
        {
            HpackEncoder.WriteInteger(output, huffmanLength, prefixBits, flags | huffmanFlag);
            HpackHuffman.Encode(bytes, output);
        }
        else
        {
            HpackEncoder.WriteInteger(output, bytes.Length, prefixBits, flags);
            output.Write(bytes);
        }
    }
}
