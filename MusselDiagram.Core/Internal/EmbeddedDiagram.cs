namespace MusselDiagram.Internal;

using System.Buffers.Binary;
using System.Collections.Immutable;
using System.IO.Compression;
using System.Text;
using System.Xml;

internal static class EmbeddedDiagram
{
    public const int MaxLength = 64 * 1024 * 1024;

    private const int HeadLength = 512;

    private const int TypeOffset = 4;

    private const int ChunkHeaderLength = 8;

    private const int CrcLength = 4;

    private const int BufferLength = 81920;

    private const string NoDataMessage = "The image does not have the data of a diagram.";

    private static readonly uint[] CrcTable = CreateCrcTable();

    private enum Content
    {
        Json,
        Png,
        Svg
    }

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> ByteOrderMark => [0xEF, 0xBB, 0xBF];

    private static ReadOnlySpan<byte> Spaces => " \t\r\n"u8;

    private static ReadOnlySpan<byte> Keyword => "mussel-diagram"u8;

    private static ReadOnlySpan<byte> TextHeader => [0, 1, 0, 0, 0];

    private static ReadOnlySpan<byte> TextType => "iTXt"u8;

    private static ReadOnlySpan<byte> EndType => "IEND"u8;

    public static string ToJson(DiagramSnapshot snapshot, SchemaIndex index, IEnumerable<string>? ids) =>
        DiagramJsonFormat.ToJson(ids is null ? snapshot : Subset(snapshot, index, ids), index);

    public static DiagramSnapshot Subset(DiagramSnapshot snapshot, SchemaIndex index, IEnumerable<string> ids)
    {
        var chosen = ids.ToHashSet(StringComparer.Ordinal);
        ImmutableArray<DiagramGroup> groups = [.. snapshot.Groups.Where(x => chosen.Contains(x.Id) && ((x.Kind == DiagramGroupKind.Tree) || x.MemberIds.Any(chosen.Contains))).Select(x => Detach(x, chosen))];
        ImmutableArray<DiagramNode> nodes = [.. snapshot.Nodes.Where(x => chosen.Contains(x.Id)).Select(x => Detach(x, chosen))];
        ImmutableArray<DiagramLink> links = [.. snapshot.Links.Where(x => chosen.Contains(x.Id) && chosen.Contains(x.Source.ElementId) && chosen.Contains(x.Target.ElementId))];
        var referenced = groups.Concat<DiagramElement>(nodes).Concat(links).SelectMany(x => DiagramRules.References(x, index)).ToHashSet(StringComparer.Ordinal);
        ImmutableArray<DiagramSharedItem> shared = [.. snapshot.SharedItems.Where(x => referenced.Contains(x.Id))];
        var elements = groups.Concat<DiagramElement>(nodes).Concat(links).Concat(shared).ToImmutableDictionary(static x => x.Id, StringComparer.Ordinal);
        return new DiagramSnapshot(snapshot.Version, elements, nodes, groups, links, shared);
    }

    public static MemoryStream ToPng(ReadOnlySpan<byte> png, string json)
    {
        using var text = new MemoryStream();
        using (var zlib = new ZLibStream(text, CompressionLevel.Optimal, true))
        {
            zlib.Write(Encoding.UTF8.GetBytes(json));
        }

        var length = Keyword.Length + TextHeader.Length + (int)text.Length;
        var chunk = new byte[ChunkHeaderLength + length + CrcLength];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)length);
        TextType.CopyTo(chunk.AsSpan(TypeOffset));
        Keyword.CopyTo(chunk.AsSpan(ChunkHeaderLength));
        TextHeader.CopyTo(chunk.AsSpan(ChunkHeaderLength + Keyword.Length));
        text.GetBuffer().AsSpan(0, (int)text.Length).CopyTo(chunk.AsSpan(ChunkHeaderLength + Keyword.Length + TextHeader.Length));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(ChunkHeaderLength + length), Crc(chunk.AsSpan(TypeOffset, TextType.Length + length)));
        var header = (int)BinaryPrimitives.ReadUInt32BigEndian(png[Signature.Length..]);
        return Join(png, Signature.Length + ChunkHeaderLength + header + CrcLength, chunk);
    }

    public static MemoryStream ToSvg(ReadOnlySpan<byte> svg, string json)
    {
        var at = StartTagEnd(svg);
        if (at < 0)
        {
            return Join(svg, svg.Length, []);
        }

        return Join(svg, at, Encoding.UTF8.GetBytes(String.Concat("<metadata id=\"", DiagramJsonFormat.FormatName, "\">", Escape(json), "</metadata>")));
    }

    public static Stream Open(Stream stream, int maxLength = MaxLength)
    {
        var head = new byte[HeadLength];
        var count = stream.ReadAtLeast(head, head.Length, false);
        var source = new PrefixStream(head, count, stream);
        return KindOf(head.AsSpan(0, count)) switch
        {
            Content.Png => ReadPng(source, maxLength),
            Content.Svg => ReadSvg(source),
            _ => source
        };
    }

    public static async Task<Stream> OpenAsync(Stream stream, CancellationToken cancellationToken, int maxLength = MaxLength)
    {
        var head = new byte[HeadLength];
        var count = await stream.ReadAtLeastAsync(head, head.Length, false, cancellationToken).ConfigureAwait(false);
        var content = KindOf(head.AsSpan(0, count));
        if (content == Content.Json)
        {
            return new PrefixStream(head, count, stream);
        }

        using var buffer = new MemoryStream();
        await buffer.WriteAsync(head.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        buffer.Position = 0;
        return content == Content.Png ? ReadPng(buffer, maxLength) : ReadSvg(buffer);
    }

    internal static uint Crc(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var value in data)
        {
            crc = CrcTable[(byte)(crc ^ value)] ^ (crc >> 8);
        }

        return ~crc;
    }

    private static DiagramGroup Detach(DiagramGroup group, HashSet<string> chosen) =>
        group with { ParentId = IsOutside(group.ParentId, chosen) ? null : group.ParentId, MemberIds = group.MemberIds.RemoveAll(x => !chosen.Contains(x)) };

    private static DiagramNode Detach(DiagramNode node, HashSet<string> chosen) =>
        IsOutside(node.ParentId, chosen) ? node with { ParentId = null, Attachment = null } : node;

    private static bool IsOutside(string? parentId, HashSet<string> chosen) =>
        (parentId is not null) && !chosen.Contains(parentId);

    private static MemoryStream Join(ReadOnlySpan<byte> content, int at, ReadOnlySpan<byte> inserted)
    {
        var result = new MemoryStream(content.Length + inserted.Length);
        result.Write(content[..at]);
        result.Write(inserted);
        result.Write(content[at..]);
        result.Position = 0;
        return result;
    }

    private static int StartTagEnd(ReadOnlySpan<byte> svg)
    {
        var start = svg.IndexOf("<svg"u8);
        if (start < 0)
        {
            return -1;
        }

        byte quote = 0;
        for (var i = start; i < svg.Length; i++)
        {
            var value = svg[i];
            if (quote != 0)
            {
                quote = value == quote ? (byte)0 : quote;
            }
            else if (value is (byte)'"' or (byte)'\'')
            {
                quote = value;
            }
            else if (value == (byte)'>')
            {
                return i + 1;
            }
        }

        return -1;
    }

    private static string Escape(string json) =>
        json.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    private static Content KindOf(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith(Signature))
        {
            return Content.Png;
        }

        var text = head.StartsWith(ByteOrderMark) ? head[ByteOrderMark.Length..] : head;
        var start = text.IndexOfAnyExcept(Spaces);
        return (start >= 0) && (text[start] == (byte)'<') ? Content.Svg : Content.Json;
    }

    private static MemoryStream ReadPng(Stream source, int maxLength)
    {
        try
        {
            Skip(source, Signature.Length);
            var header = new byte[ChunkHeaderLength];
            var keyword = new byte[Keyword.Length + 1];
            while (true)
            {
                source.ReadExactly(header);
                var length = (long)BinaryPrimitives.ReadUInt32BigEndian(header);
                var type = header.AsSpan(TypeOffset);
                if (type.SequenceEqual(EndType))
                {
                    break;
                }

                if (type.SequenceEqual(TextType) && (length >= keyword.Length))
                {
                    source.ReadExactly(keyword);
                    length -= keyword.Length;
                    if (keyword.AsSpan(0, Keyword.Length).SequenceEqual(Keyword) && (keyword[^1] == 0))
                    {
                        return ReadText(source, length, maxLength);
                    }
                }

                Skip(source, length + CrcLength);
            }
        }
        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException)
        {
            throw NoData(ex);
        }

        throw NoData();
    }

    private static MemoryStream ReadText(Stream source, long length, int maxLength)
    {
        if (length > maxLength)
        {
            throw TooLarge();
        }

        var data = new byte[length];
        source.ReadExactly(data);
        var rest = data.AsSpan();
        if (rest.Length < 2)
        {
            throw NoData();
        }

        var compressed = rest[0] != 0;
        var method = rest[1];
        rest = rest[2..];
        for (var field = 0; field < 2; field++)
        {
            var end = rest.IndexOf((byte)0);
            if (end < 0)
            {
                throw NoData();
            }

            rest = rest[(end + 1)..];
        }

        if (!compressed)
        {
            return new MemoryStream(rest.ToArray());
        }

        if (method != 0)
        {
            throw NoData();
        }

        return Inflate(data, data.Length - rest.Length, maxLength);
    }

    private static MemoryStream Inflate(byte[] data, int offset, int maxLength)
    {
        using var zlib = new ZLibStream(new MemoryStream(data, offset, data.Length - offset), CompressionMode.Decompress);
        var result = new MemoryStream();
        var buffer = new byte[BufferLength];
        int read;
        while ((read = zlib.Read(buffer)) > 0)
        {
            if (result.Length + read > maxLength)
            {
                throw TooLarge();
            }

            result.Write(buffer, 0, read);
        }

        result.Position = 0;
        return result;
    }

    private static MemoryStream ReadSvg(Stream source)
    {
        try
        {
            using var reader = XmlReader.Create(source, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
            while (reader.Read())
            {
                if ((reader.NodeType == XmlNodeType.Element) &&
                    String.Equals(reader.LocalName, "metadata", StringComparison.Ordinal) &&
                    String.Equals(reader.GetAttribute("id"), DiagramJsonFormat.FormatName, StringComparison.Ordinal))
                {
                    return new MemoryStream(Encoding.UTF8.GetBytes(reader.ReadElementContentAsString()));
                }
            }
        }
        catch (XmlException ex)
        {
            throw NoData(ex);
        }

        throw NoData();
    }

    private static void Skip(Stream source, long count)
    {
        var buffer = new byte[Math.Min(count, BufferLength)];
        while (count > 0)
        {
            var length = (int)Math.Min(buffer.Length, count);
            source.ReadExactly(buffer, 0, length);
            count -= length;
        }
    }

    private static DiagramException NoData() => new(NoDataMessage);

    private static DiagramException NoData(Exception innerException) => new(NoDataMessage, innerException);

    private static DiagramException TooLarge() => new("The data of the diagram in the image is too large.");

    private static uint[] CreateCrcTable()
    {
        var table = new uint[256];
        for (var i = 0u; i < table.Length; i++)
        {
            var value = i;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) == 0 ? value >> 1 : 0xEDB88320 ^ (value >> 1);
            }

            table[i] = value;
        }

        return table;
    }
}
