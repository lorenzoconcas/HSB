// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;

namespace HSB.Http.Http2;

/// <summary>The peer sent a header block that cannot be decoded (HTTP/2 error COMPRESSION_ERROR).</summary>
internal sealed class HpackException(string message) : Exception(message);

/// <summary>HPACK Huffman coding (RFC 7541 section 5.2).</summary>
internal static class HpackHuffman
{
    private sealed class Node
    {
        public Node? Zero, One;
        public int Symbol = -1;
    }

    private static readonly Node Root = BuildTree();

    private static Node BuildTree()
    {
        var root = new Node();
        for (var symbol = 0; symbol < HpackTables.Huffman.Length; symbol++)
        {
            var (code, bits) = HpackTables.Huffman[symbol];
            var node = root;
            for (var i = bits - 1; i >= 0; i--)
            {
                var one = (code >> i & 1) == 1;
                node = one ? node.One ??= new Node() : node.Zero ??= new Node();
            }

            node.Symbol = symbol;
        }

        return root;
    }

    public static int EncodedLength(ReadOnlySpan<byte> data)
    {
        long bits = 0;
        foreach (var b in data)
        {
            bits += HpackTables.Huffman[b].Bits;
        }

        return (int) ((bits + 7) / 8);
    }

    public static void Encode(ReadOnlySpan<byte> data, Stream output)
    {
        ulong buffer = 0;
        var count = 0;
        foreach (var b in data)
        {
            var (code, bits) = HpackTables.Huffman[b];
            buffer = buffer << bits | code;
            count += bits;
            while (count >= 8)
            {
                count -= 8;
                output.WriteByte((byte) (buffer >> count));
            }
        }

        if (count > 0)
        {
            // pad with the most significant bits of EOS, i.e. ones
            output.WriteByte((byte) (buffer << (8 - count) | (uint) (0xFF >> count)));
        }
    }

    /// <summary>Decodes a Huffman string, enforcing the padding rules (at most 7 bits, all ones, no EOS).</summary>
    public static byte[] Decode(ReadOnlySpan<byte> data, int maxLength)
    {
        var output = new List<byte>(data.Length * 2);
        var node = Root;
        var bitsSinceSymbol = 0;
        var onlyOnes = true;
        foreach (var b in data)
        {
            for (var i = 7; i >= 0; i--)
            {
                var one = (b >> i & 1) == 1;
                node = (one ? node.One : node.Zero) ?? throw new HpackException("invalid Huffman code");
                bitsSinceSymbol++;
                onlyOnes &= one;
                if (node.Symbol < 0)
                {
                    continue;
                }

                if (node.Symbol == 256)
                {
                    throw new HpackException("EOS inside a Huffman string");
                }

                if (output.Count >= maxLength)
                {
                    throw new HpackException("header string too long");
                }

                output.Add((byte) node.Symbol);
                node = Root;
                bitsSinceSymbol = 0;
                onlyOnes = true;
            }
        }

        if (bitsSinceSymbol > 7 || !onlyOnes)
        {
            throw new HpackException("invalid Huffman padding");
        }

        return output.ToArray();
    }
}

/// <summary>The dynamic table shared by an HPACK encoder or decoder (RFC 7541 section 4).</summary>
internal sealed class HpackDynamicTable(int maxSize)
{
    private readonly List<(string Name, string Value)> entries = [];
    private int size;

    public int MaxSize { get; private set; } = maxSize;
    public int Count => entries.Count;
    public int Size => size;

    private static int EntrySize((string Name, string Value) e) => e.Name.Length + e.Value.Length + 32;

    public void Resize(int newMax)
    {
        MaxSize = newMax;
        Evict(0);
    }

    public void Add(string name, string value)
    {
        var entry = (name, value);
        var entrySize = EntrySize(entry);
        Evict(entrySize);
        if (entrySize <= MaxSize)
        {
            entries.Insert(0, entry);
            size += entrySize;
        }
    }

    private void Evict(int incoming)
    {
        while (entries.Count > 0 && size + incoming > MaxSize)
        {
            size -= EntrySize(entries[^1]);
            entries.RemoveAt(entries.Count - 1);
        }
    }

    /// <summary>1-based index across the static table (1..61) followed by the dynamic one.</summary>
    public (string Name, string Value) Get(int index)
    {
        if (index >= 1 && index < HpackTables.Static.Length)
        {
            return HpackTables.Static[index];
        }

        var dynamicIndex = index - HpackTables.Static.Length;
        if (index < 1 || dynamicIndex >= entries.Count)
        {
            throw new HpackException($"header index {index} is out of range");
        }

        return entries[dynamicIndex];
    }
}

/// <summary>Decodes HPACK header blocks (RFC 7541). One decoder per connection: the dynamic table is connection state.</summary>
internal sealed class HpackDecoder(int maxTableSize = 4096, int maxHeaderListBytes = 64 * 1024, int maxStringLength = 16 * 1024)
{
    private readonly HpackDynamicTable table = new(maxTableSize);

    /// <summary>Largest dynamic table size the application allowed (SETTINGS_HEADER_TABLE_SIZE).</summary>
    private int allowedTableSize = maxTableSize;

    public HpackDynamicTable Table => table;

    /// <summary>Applies a new SETTINGS_HEADER_TABLE_SIZE we announced.</summary>
    public void SetAllowedTableSize(int size) => allowedTableSize = size;

    public List<(string Name, string Value)> Decode(ReadOnlySpan<byte> block)
    {
        var headers = new List<(string Name, string Value)>();
        var position = 0;
        var listBytes = 0;
        var sawHeader = false;

        void Emit(string name, string value)
        {
            listBytes += name.Length + value.Length + 32;
            if (listBytes > maxHeaderListBytes)
            {
                throw new HpackException("header list too large");
            }

            headers.Add((name, value));
        }

        while (position < block.Length)
        {
            var first = block[position];
            if ((first & 0x80) != 0)
            {
                // indexed header field
                var index = ReadInteger(block, ref position, 7);
                if (index == 0)
                {
                    throw new HpackException("index 0 is not valid");
                }

                var (name, value) = table.Get(index);
                Emit(name, value);
                sawHeader = true;
            }
            else if ((first & 0x20) != 0 && (first & 0x40) == 0)
            {
                // dynamic table size update: only allowed at the start of a block
                if (sawHeader)
                {
                    throw new HpackException("table size update after a header field");
                }

                var newSize = ReadInteger(block, ref position, 5);
                if (newSize > allowedTableSize)
                {
                    throw new HpackException("table size update above the allowed maximum");
                }

                table.Resize(newSize);
            }
            else
            {
                // literal header field: with indexing (01), without (0000) or never indexed (0001)
                var incremental = (first & 0x40) != 0;
                var index = ReadInteger(block, ref position, incremental ? 6 : 4);
                var name = index == 0 ? ReadString(block, ref position) : table.Get(index).Name;
                var value = ReadString(block, ref position);
                if (incremental)
                {
                    table.Add(name, value);
                }

                Emit(name, value);
                sawHeader = true;
            }
        }

        return headers;
    }

    internal static int ReadInteger(ReadOnlySpan<byte> data, ref int position, int prefixBits)
    {
        if (position >= data.Length)
        {
            throw new HpackException("truncated header block");
        }

        var mask = (1 << prefixBits) - 1;
        long value = data[position++] & mask;
        if (value < mask)
        {
            return (int) value;
        }

        var shift = 0;
        while (true)
        {
            if (position >= data.Length)
            {
                throw new HpackException("truncated integer");
            }

            var b = data[position++];
            value += (long) (b & 0x7F) << shift;
            if (value > int.MaxValue)
            {
                throw new HpackException("integer too large");
            }

            if ((b & 0x80) == 0)
            {
                return (int) value;
            }

            shift += 7;
            if (shift > 28)
            {
                throw new HpackException("integer too long");
            }
        }
    }

    private string ReadString(ReadOnlySpan<byte> data, ref int position)
    {
        if (position >= data.Length)
        {
            throw new HpackException("truncated header block");
        }

        var huffman = (data[position] & 0x80) != 0;
        var length = ReadInteger(data, ref position, 7);
        if (length > data.Length - position)
        {
            throw new HpackException("string longer than the header block");
        }

        if (length > maxStringLength)
        {
            throw new HpackException("header string too long");
        }

        var raw = data.Slice(position, length);
        position += length;
        var bytes = huffman ? HpackHuffman.Decode(raw, maxStringLength) : raw.ToArray();
        return Encoding.Latin1.GetString(bytes);
    }
}

/// <summary>
/// Encodes HPACK header blocks. It never adds entries to the dynamic table (always valid, a bit larger on the wire):
/// fields found in the static table are sent as indexes, the rest as Huffman-compressed literals.
/// </summary>
internal sealed class HpackEncoder
{
    private static readonly HashSet<string> NeverIndexed = new(StringComparer.Ordinal)
    {
        "authorization", "cookie", "set-cookie", "proxy-authorization"
    };


    public byte[] Encode(IEnumerable<(string Name, string Value)> headers)
    {
        using var output = new MemoryStream();
        foreach (var (rawName, value) in headers)
        {
            var name = rawName.ToLowerInvariant();
            var nameIndex = 0;
            var exact = 0;
            for (var i = 1; i < HpackTables.Static.Length; i++)
            {
                var entry = HpackTables.Static[i];
                if (entry.Name != name)
                {
                    continue;
                }

                if (nameIndex == 0)
                {
                    nameIndex = i;
                }

                if (entry.Value == value)
                {
                    exact = i;
                    break;
                }
            }

            if (exact != 0 && !NeverIndexed.Contains(name))
            {
                WriteInteger(output, exact, 7, 0x80);
                continue;
            }

            // literal without indexing (0000) or never indexed (0001)
            WriteInteger(output, nameIndex, 4, NeverIndexed.Contains(name) ? 0x10 : 0x00);
            if (nameIndex == 0)
            {
                WriteString(output, name);
            }

            WriteString(output, value);
        }

        return output.ToArray();
    }

    internal static void WriteInteger(Stream output, int value, int prefixBits, int flags)
    {
        var mask = (1 << prefixBits) - 1;
        if (value < mask)
        {
            output.WriteByte((byte) (flags | value));
            return;
        }

        output.WriteByte((byte) (flags | mask));
        value -= mask;
        while (value >= 128)
        {
            output.WriteByte((byte) (value % 128 + 128));
            value /= 128;
        }

        output.WriteByte((byte) value);
    }

    private static void WriteString(Stream output, string text)
    {
        var bytes = Encoding.Latin1.GetBytes(text);
        var huffmanLength = HpackHuffman.EncodedLength(bytes);
        if (huffmanLength < bytes.Length)
        {
            WriteInteger(output, huffmanLength, 7, 0x80);
            HpackHuffman.Encode(bytes, output);
        }
        else
        {
            WriteInteger(output, bytes.Length, 7, 0);
            output.Write(bytes);
        }
    }
}
