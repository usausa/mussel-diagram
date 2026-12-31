namespace MusselDiagram;

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class EmbeddedDiagramTests
{
    private const string NoData = "The image does not have the data of a diagram.";

    private const string TooLarge = "The data of the diagram in the image is too large.";

    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private static readonly byte[] Svg = """<svg xmlns="http://www.w3.org/2000/svg" data-note="a>b" data-other='c"d>'><g/></svg>"""u8.ToArray();

    private static readonly DiagramSchema ImageSchema = Schema with
    {
        NodeTypes =
        [
            .. Schema.NodeTypes,
            new DiagramNodeType { Name = "typed", DataType = TestJsonContext.Default.ServerData, GetReferences = static data => data is ServerData { ConfigId: { } id } ? [id] : [] },
            new DiagramNodeType { Name = "gateway", Size = new DiagramSize(40, 40), Attachable = true }
        ],
        SharedItemTypes = [new DiagramSharedItemType { Name = "config", DataType = TestJsonContext.Default.ServerData }]
    };

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ImagesWithTheDiagramOpenAsTheDiagram(bool png, bool asynchronous)
    {
        var source = CreateDiagram();
        using var image = png ? EmbeddedDiagram.ToPng(Png, source.ToJson()) : EmbeddedDiagram.ToSvg(Svg, source.ToJson());

        var result = await ReadAsync(image, asynchronous);

        Assert.Empty(result.Issues);
        Assert.True(SnapshotContent.Same(source.Snapshot, result.Snapshot));
    }

    [Theory]
    [InlineData("json", false)]
    [InlineData("json", true)]
    [InlineData("png", false)]
    [InlineData("png", true)]
    [InlineData("svg", false)]
    [InlineData("svg", true)]
    public async Task StreamsThatGiveOneByteAtATimeOpenToo(string format, bool asynchronous)
    {
        var source = CreateDiagram();
        var json = source.ToJson();
        var data = format switch
        {
            "png" => EmbeddedDiagram.ToPng(Png, json).ToArray(),
            "svg" => EmbeddedDiagram.ToSvg(Svg, json).ToArray(),
            _ => Encoding.UTF8.GetBytes(json)
        };
        var stream = new TrickleStream(data);
        await using (stream.ConfigureAwait(true))
        {
            var result = await ReadAsync(stream, asynchronous);

            Assert.True(SnapshotContent.Same(source.Snapshot, result.Snapshot));
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task LoadingADiagramOpensImagesToo(bool png, bool asynchronous)
    {
        var source = CreateDiagram();
        using var image = png ? EmbeddedDiagram.ToPng(Png, source.ToJson()) : EmbeddedDiagram.ToSvg(Svg, source.ToJson());
        var target = new Diagram(ImageSchema);

        Assert.Empty(await LoadAsync(target, image, asynchronous));
        Assert.True(SnapshotContent.Same(source.Snapshot, target.Snapshot));
    }

    [Fact]
    public void ThePngGetsAValidTextChunkAfterTheHeaderAndKeepsItsChunks()
    {
        using var image = EmbeddedDiagram.ToPng(Png, """{"a":1}""");

        var chunks = ChunksOf(image.ToArray());

        Assert.Equal(["IHDR", "iTXt", "IDAT", "IEND"], chunks.Select(static x => x.Type));
        Assert.All(chunks, static x => Assert.Equal(Checksum([.. Encoding.ASCII.GetBytes(x.Type), .. x.Data]), x.Crc));
        var text = chunks[1].Data;
        Assert.Equal([.. "mussel-diagram"u8, 0, 1, 0, 0, 0], text[..19]);
        Assert.Equal("""{"a":1}""", Encoding.UTF8.GetString(Inflate(text[19..])));
        Assert.Equal(ChunksOf(Png).Select(static x => x.Data), chunks.Where(static x => x.Type != "iTXt").Select(static x => x.Data));
    }

    [Fact]
    public void TheChecksumIsTheOneOfPng()
    {
        Assert.Equal(0xAE426082u, Checksum("IEND"u8));
        Assert.Equal(0xAE426082u, EmbeddedDiagram.Crc("IEND"u8));
        Assert.All(ChunksOf(Png), static x => Assert.Equal(x.Crc, EmbeddedDiagram.Crc([.. Encoding.ASCII.GetBytes(x.Type), .. x.Data])));
    }

    [Fact]
    public void TheSvgGetsTheDataAsTheFirstChildOfTheRoot()
    {
        using var image = EmbeddedDiagram.ToSvg(Svg, """{"a":"<&>"}""");

        Assert.Equal(
            """<svg xmlns="http://www.w3.org/2000/svg" data-note="a>b" data-other='c"d>'><metadata id="mussel-diagram">{"a":"&lt;&amp;&gt;"}</metadata><g/></svg>""",
            Encoding.UTF8.GetString(image.ToArray()));
        Assert.Equal("""{"a":"<&>"}""", TextOf(image.ToArray()));
    }

    [Theory]
    [InlineData("<g/>")]
    [InlineData("<svg width=\"1\"")]
    public void AnSvgWithoutTheStartOfItsRootIsLeftAsItIs(string svg)
    {
        var data = Encoding.UTF8.GetBytes(svg);

        using var image = EmbeddedDiagram.ToSvg(data, "{}");

        Assert.Equal(data, image.ToArray());
    }

    [Theory]
    [InlineData("png", false)]
    [InlineData("png", true)]
    [InlineData("cut", false)]
    [InlineData("cut", true)]
    [InlineData("other text", false)]
    [InlineData("broken zlib", false)]
    [InlineData("broken zlib", true)]
    [InlineData("other method", false)]
    [InlineData("short", false)]
    [InlineData("no ends", false)]
    [InlineData("svg", false)]
    [InlineData("svg", true)]
    [InlineData("other metadata", false)]
    [InlineData("broken xml", false)]
    [InlineData("broken xml", true)]
    public async Task ImagesWithoutTheDataOfADiagramThrow(string name, bool asynchronous)
    {
        var data = name switch
        {
            "png" => Png,
            "cut" => Png[..20],
            "other text" => WithChunks(Chunk("iTXt", TextData("Comment", false, string.Empty, string.Empty, "{}"u8.ToArray()))),
            "broken zlib" => WithChunks(Chunk("iTXt", TextData("mussel-diagram", true, string.Empty, string.Empty, "{}"u8.ToArray()))),
            "other method" => WithChunks(Chunk("iTXt", [.. "mussel-diagram"u8, 0, 1, 1, 0, 0, .. Deflate("{}"u8.ToArray())])),
            "short" => WithChunks(Chunk("iTXt", [.. "mussel-diagram"u8, 0, 1])),
            "no ends" => WithChunks(Chunk("iTXt", [.. "mussel-diagram"u8, 0, 0, 0, .. "ja"u8])),
            "svg" => Svg,
            "other metadata" => """<svg><metadata id="other">{}</metadata></svg>"""u8.ToArray(),
            _ => """<svg><metadata id="mussel-diagram">{}</svg>"""u8.ToArray()
        };
        using var stream = new MemoryStream(data);

        var error = asynchronous
            ? await Assert.ThrowsAsync<DiagramException>(() => DiagramJson.ReadAsync(stream, ImageSchema, TestContext.Current.CancellationToken))
            : Assert.Throws<DiagramException>(() => DiagramJson.Read(stream, ImageSchema));

        Assert.Equal(NoData, error.Message);
    }

    [Theory]
    [InlineData(true, 100, true)]
    [InlineData(true, 101, false)]
    [InlineData(false, 96, true)]
    [InlineData(false, 97, false)]
    public void TheDataIsReadUpToTheLimit(bool compressed, int length, bool read)
    {
        var text = Enumerable.Repeat((byte)' ', length).ToArray();
        var data = WithChunks(Chunk("iTXt", TextData("mussel-diagram", compressed, string.Empty, string.Empty, compressed ? Deflate(text) : text)));
        using var stream = new MemoryStream(data);

        if (read)
        {
            using var opened = EmbeddedDiagram.Open(stream, 100);
            Assert.Equal(text, ReadAll(opened));
        }
        else
        {
            Assert.Equal(TooLarge, Assert.Throws<DiagramException>(() => EmbeddedDiagram.Open(stream, 100)).Message);
        }
    }

    [Fact]
    public void ADecompressionBombIsNotReadPastTheLimit()
    {
        var data = WithChunks(Chunk("iTXt", TextData("mussel-diagram", true, string.Empty, string.Empty, Deflate(new byte[EmbeddedDiagram.MaxLength + 1]))));
        using var stream = new MemoryStream(data);

        Assert.Equal(TooLarge, Assert.Throws<DiagramException>(() => DiagramJson.Read(stream, ImageSchema)).Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextWithALanguageOrWithoutCompressionIsRead(bool compressed)
    {
        var json = """{"a":1}"""u8.ToArray();
        var data = WithChunks(Chunk("iTXt", TextData("mussel-diagram", compressed, "ja", "zu", compressed ? Deflate(json) : json)));

        Assert.Equal("""{"a":1}""", TextOf(data));
    }

    [Fact]
    public void OtherChunksAreSkipped()
    {
        var json = """{"a":1}"""u8.ToArray();
        byte[] data =
        [
            .. Png[..33],
            .. Chunk("tEXt", [.. "Software"u8, 0, .. "x"u8]),
            .. Chunk("iTXt", [.. "Title"u8, 0]),
            .. Chunk("iTXt", TextData("Comment", false, string.Empty, string.Empty, new byte[300])),
            .. Chunk("iTXt", [.. "mussel-diagrams"u8, 0, 0, 0, 0, 0]),
            .. Png[33..^12],
            .. Chunk("iTXt", TextData("mussel-diagram", true, string.Empty, string.Empty, Deflate(json))),
            .. Png[^12..]
        ];

        Assert.Equal("""{"a":1}""", TextOf(data));
    }

    [Fact]
    public void JsonStillOpensWithAByteOrderMarkAndLeadingSpaces()
    {
        var source = CreateDiagram();
        using var stream = new MemoryStream([0xEF, 0xBB, 0xBF, 0x0D, 0x0A, 0x20, 0x09, .. Encoding.UTF8.GetBytes(source.ToJson())]);

        var result = DiagramJson.Read(stream, ImageSchema);

        Assert.True(SnapshotContent.Same(source.Snapshot, result.Snapshot));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SvgStillOpensWithALeadingPartOrADocumentType(bool declared)
    {
        var json = """{"a":1}""";
        var start = declared
            ? """<?xml version="1.0" encoding="UTF-8"?><!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd"><!-- note -->"""
            : "  ";
        byte[] data = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(start), .. EmbeddedDiagram.ToSvg(Svg, json).ToArray()];

        Assert.Equal(json, TextOf(data));
    }

    [Theory]
    [InlineData("web", "web", "", "", "cfg")]
    [InlineData("web,asg", "web", "asg", "", "cfg")]
    [InlineData("web,db,asg", "web,db", "asg", "", "cfg")]
    [InlineData("asg", "", "", "", "")]
    [InlineData("web,db,l1", "web,db", "", "l1", "cfg")]
    [InlineData("web,l1", "web", "", "", "cfg")]
    [InlineData("db,l1", "db", "", "", "")]
    [InlineData("db,missing", "db", "", "", "")]
    [InlineData("vpc,web,db,gw,asg,l1", "web,db,gw", "vpc,asg", "l1", "cfg")]
    public void TheSubsetHasTheChosenElementsAndTheSharedItemsTheyUse(string chosen, string nodes, string groups, string links, string shared)
    {
        var diagram = CreateDiagram();

        var subset = EmbeddedDiagram.Subset(diagram.Snapshot, diagram.Index, chosen.Split(','));

        Assert.Equal(Split(nodes), subset.Nodes.Select(static x => x.Id));
        Assert.Equal(Split(groups), subset.Groups.Select(static x => x.Id));
        Assert.Equal(Split(links), subset.Links.Select(static x => x.Id));
        Assert.Equal(Split(shared), subset.SharedItems.Select(static x => x.Id));
        Assert.All(subset.Groups.Where(static x => x.Kind == DiagramGroupKind.Overlay), x => Assert.Equal(Split(nodes).Intersect(["web", "db"]), x.MemberIds));
        string[] all = [.. Split(nodes), .. Split(groups), .. Split(links), .. Split(shared)];
        Assert.Equal(all.Order(StringComparer.Ordinal), subset.Elements.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ElementsWhoseParentIsLeftOutComeOutOfIt()
    {
        var diagram = CreateDiagram();
        diagram.Add(Group("subnet", 20, 20, 200, 200, "vpc") with { Type = "subnet" });

        var outside = EmbeddedDiagram.Subset(diagram.Snapshot, diagram.Index, ["web", "gw", "subnet"]);
        var inside = EmbeddedDiagram.Subset(diagram.Snapshot, diagram.Index, ["vpc", "web", "gw", "subnet"]);

        Assert.All(outside.Nodes, static x => Assert.Equal((null, null), (x.ParentId, x.Attachment)));
        Assert.Null(Assert.Single(outside.Groups).ParentId);
        Assert.Equal(["vpc", "vpc"], inside.Nodes.Select(static x => x.ParentId));
        Assert.Equal(new DiagramAttachment(DiagramSide.Right, 0.5), inside.Nodes.Single(static x => x.Id == "gw").Attachment);
        Assert.Equal("vpc", inside.Groups.Single(static x => x.Id == "subnet").ParentId);
    }

    [Fact]
    public void TheJsonIsTheWholeDiagramWithoutIds()
    {
        var diagram = CreateDiagram();

        Assert.Equal(diagram.ToJson(), EmbeddedDiagram.ToJson(diagram.Snapshot, diagram.Index, null));
        Assert.Equal(DiagramJsonFormat.ToJson(EmbeddedDiagram.Subset(diagram.Snapshot, diagram.Index, ["db"]), diagram.Index), EmbeddedDiagram.ToJson(diagram.Snapshot, diagram.Index, ["db"]));
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(ImageSchema);
        diagram.Add(Group("vpc", 0, 0, 600, 400) with { Label = "<VPC & co>" });
        diagram.Add(Node("web", 40, 80, "vpc", type: "typed") with { Data = new ServerData("web", "cfg") });
        diagram.Add(Node("db", 300, 80, "vpc"));
        diagram.Add(new DiagramNode { Id = "gw", Type = "gateway", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "vpc", Attachment = new DiagramAttachment(DiagramSide.Right, 0.5) });
        diagram.Add(new DiagramGroup { Id = "asg", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["web", "db"] });
        diagram.Connect(Link("l1", "web", "db"));
        diagram.Add(new DiagramSharedItem { Id = "cfg", Type = "config", Label = "Config", Data = new ServerData("cfg") });
        diagram.Add(new DiagramSharedItem { Id = "unused", Type = "config", Label = "Unused", Data = new ServerData("unused") });
        return diagram;
    }

    private static Task<DiagramLoadResult> ReadAsync(Stream stream, bool asynchronous) =>
        asynchronous ? DiagramJson.ReadAsync(stream, ImageSchema, TestContext.Current.CancellationToken) : Task.FromResult(DiagramJson.Read(stream, ImageSchema));

    private static Task<ImmutableArray<DiagramIssue>> LoadAsync(Diagram target, Stream stream, bool asynchronous) =>
        asynchronous ? target.LoadAsync(stream, cancellationToken: TestContext.Current.CancellationToken) : Task.FromResult(target.Load(stream));

    private static string[] Split(string ids) => ids.Split(',', StringSplitOptions.RemoveEmptyEntries);

    private static string TextOf(byte[] data)
    {
        using var stream = new MemoryStream(data);
        using var opened = EmbeddedDiagram.Open(stream);
        return Encoding.UTF8.GetString(ReadAll(opened));
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static byte[] WithChunks(params byte[][] chunks) => [.. Png[..33], .. chunks.SelectMany(static x => x), .. Png[33..]];

    private static byte[] TextData(string keyword, bool compressed, string language, string translated, byte[] text) =>
        [.. Encoding.ASCII.GetBytes(keyword), 0, compressed ? (byte)1 : (byte)0, 0, .. Encoding.ASCII.GetBytes(language), 0, .. Encoding.ASCII.GetBytes(translated), 0, .. text];

    private static byte[] Chunk(string type, byte[] data)
    {
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)data.Length);
        Encoding.ASCII.GetBytes(type, chunk.AsSpan(4));
        data.CopyTo(chunk, 8);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), Checksum(chunk.AsSpan(4, 4 + data.Length)));
        return chunk;
    }

    private static List<(string Type, byte[] Data, uint Crc)> ChunksOf(byte[] png)
    {
        var chunks = new List<(string Type, byte[] Data, uint Crc)>();
        for (var i = 8; i < png.Length;)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(i));
            chunks.Add((Encoding.ASCII.GetString(png, i + 4, 4), png[(i + 8)..(i + 8 + length)], BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(i + 8 + length))));
            i += 12 + length;
        }

        return chunks;
    }

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    private static byte[] Inflate(byte[] data)
    {
        using var zlib = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        return ReadAll(zlib);
    }

    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc >> 1) ^ ((crc & 1) * 0xEDB88320);
            }
        }

        return ~crc;
    }

    private sealed class TrickleStream(byte[] data) : Stream
    {
        private readonly MemoryStream inner = new(data);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, Math.Min(count, 1));

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            return inner.Read(buffer.Span[..Math.Min(buffer.Length, 1)]);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
