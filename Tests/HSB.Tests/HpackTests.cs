// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Http.Http2;
using Xunit;

namespace HSB.Tests;

public sealed class HpackTests
{
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Decoder_ReproducesTheRfcExamples_IncludingTheDynamicTableAndEviction(int group)
    {
        // C.3/C.4 are requests (4096 byte table); C.5/C.6 are responses with a 256 byte table that evicts entries
        var decoder = new HpackDecoder(group >= 5 ? 256 : 4096);
        foreach (var (hex, expected) in HpackRfcVectors.Groups[group])
        {
            var decoded = decoder.Decode(Convert.FromHexString(hex));
            Assert.Equal(expected, decoded);
        }
    }

    [Fact]
    public void Integers_MatchTheRfcExamples()
    {
        var position = 0;
        Assert.Equal(10, HpackDecoder.ReadInteger([0b01001010], ref position, 5));
        position = 0;
        Assert.Equal(1337, HpackDecoder.ReadInteger([0b00011111, 0b10011010, 0b00001010], ref position, 5));
        position = 0;
        Assert.Equal(42, HpackDecoder.ReadInteger([42], ref position, 8));

        using var output = new MemoryStream();
        HpackEncoder.WriteInteger(output, 1337, 5, 0);
        Assert.Equal(new byte[] { 0x1f, 0x9a, 0x0a }, output.ToArray());
    }

    [Fact]
    public void Encoder_RoundTripsThroughTheDecoder_IncludingNonAsciiAndLongValues()
    {
        var headers = new List<(string, string)>
        {
            (":status", "200"), (":method", "GET"), ("content-type", "text/html; charset=utf-8"),
            ("x-custom", new string('a', 600)), ("set-cookie", "a=b; HttpOnly"), ("authorization", "Bearer abc"),
            ("x-latin", "café"), ("x-empty", "")
        };
        var block = new HpackEncoder().Encode(headers);
        Assert.Equal(headers, new HpackDecoder(maxStringLength: 4096).Decode(block));
    }

    [Fact]
    public void Encoder_NeverIndexesSecrets_AndUsesTheStaticTableForExactMatches()
    {
        var plain = new HpackEncoder().Encode([(":status", "200")]);
        Assert.Equal(new byte[] { 0x88 }, plain);

        var secret = new HpackEncoder().Encode([("set-cookie", "x=y")]);
        Assert.Equal(0x10, secret[0] & 0xF0);
    }

    [Fact]
    public void Huffman_RoundTripsEveryByteValue()
    {
        var all = Enumerable.Range(0, 256).Select(i => (byte) i).ToArray();
        using var output = new MemoryStream();
        HpackHuffman.Encode(all, output);
        Assert.Equal(all, HpackHuffman.Decode(output.ToArray(), 1024));
    }

    [Theory]
    [InlineData("ff")]                       // padding that is not a valid prefix / too long
    [InlineData("fffffffc")]                 // EOS-looking bits
    [InlineData("00")]                       // a symbol followed by zero padding
    public void Huffman_RejectsBadPaddingAndEos(string hex)
    {
        Assert.Throws<HpackException>(() => HpackHuffman.Decode(Convert.FromHexString(hex), 1024));
    }

    [Theory]
    [InlineData("80")]                       // index 0
    [InlineData("ff7f")]                     // index beyond the tables
    [InlineData("4005")]                     // truncated literal
    [InlineData("0084")]                     // truncated name length
    [InlineData("7fffffffffff")]             // integer overflow
    public void Decoder_RejectsMalformedBlocks(string hex)
    {
        Assert.Throws<HpackException>(() => new HpackDecoder().Decode(Convert.FromHexString(hex)));
    }

    [Fact]
    public void Decoder_RejectsATableSizeUpdateAboveTheLimit_OrAfterAHeader()
    {
        // size update to 8192 while only 4096 is allowed
        Assert.Throws<HpackException>(() => new HpackDecoder(4096).Decode(Convert.FromHexString("3fe13f")));
        // a header then a size update
        Assert.Throws<HpackException>(() => new HpackDecoder(4096).Decode(Convert.FromHexString("8220")));
    }

    [Fact]
    public void Decoder_EnforcesTheHeaderListAndStringLimits()
    {
        var big = new HpackEncoder().Encode([("x-a", new string('b', 3000))]);
        Assert.Throws<HpackException>(() => new HpackDecoder(maxStringLength: 1000).Decode(big));
        var many = new HpackEncoder().Encode(Enumerable.Range(0, 50).Select(i => ($"x-{i}", new string('v', 100))));
        Assert.Throws<HpackException>(() => new HpackDecoder(maxHeaderListBytes: 2000).Decode(many));
    }
}
