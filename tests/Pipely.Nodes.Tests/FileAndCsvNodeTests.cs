using Pipely.Nodes.Actions;
using static Pipely.Nodes.Tests.NodeHarness;

namespace Pipely.Nodes.Tests;

public sealed class FileAndCsvNodeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("pipely-nodes-").FullName;

    private string PathOf(string name) => Path.Combine(_dir, name);

    [Fact]
    public async Task File_WriteReadRenameMoveDelete()
    {
        var node = new FileNode();
        var source = PathOf("in.txt");

        await RunAsync(node, Context(new { operation = "write", path = source, content = "hello" }));
        var read = await RunAsync(node, Context(new { operation = "read", path = source }));
        var renamed = await RunAsync(node, Context(new { operation = "rename", path = source, destination = "2026_{{ $json.name }}" }, [Item(new { name = "in.txt" })]));
        Directory.CreateDirectory(PathOf("archive"));
        var moved = await RunAsync(node, Context(new { operation = "move", path = PathOf("2026_in.txt"), destination = PathOf("archive") }));
        await RunAsync(node, Context(new { operation = "delete", path = PathOf("archive/2026_in.txt") }));

        Assert.Equal("hello", read.Outputs["main"][0]["content"]!.GetValue<string>());
        Assert.Equal("2026_in.txt", renamed.Outputs["main"][0]["name"]!.GetValue<string>());
        Assert.Equal(Path.Combine(_dir, "archive", "2026_in.txt"), moved.Outputs["main"][0]["path"]!.GetValue<string>());
        Assert.False(File.Exists(PathOf("archive/2026_in.txt")));
    }

    [Fact]
    public async Task File_RefusesToOverwrite_AndRenameAcrossDirectories()
    {
        var node = new FileNode();
        await File.WriteAllTextAsync(PathOf("a.txt"), "x", TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<IOException>(() => RunAsync(node, Context(new { operation = "write", path = PathOf("a.txt"), content = "y" })));
        await Assert.ThrowsAsync<ArgumentException>(() => RunAsync(node, Context(new { operation = "rename", path = PathOf("a.txt"), destination = "../b.txt" })));
    }

    [Fact]
    public async Task Csv_WriteThenAppend_WritesHeaderOnce_AndQuotesWhenNeeded()
    {
        var node = new CsvNode();
        var path = PathOf("log.csv");

        await RunAsync(node, Context(new { operation = "append", path }, [Item(new { status = 500, note = "a, \"b\"" })]));
        await RunAsync(node, Context(new { operation = "append", path }, [Item(new { status = 200, note = "ok" })]));

        var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal("status,note\n500,\"a, \"\"b\"\"\"\n200,ok\n", text);
    }

    [Fact]
    public async Task Csv_Read_ParsesQuotedFieldsAndCustomDelimiter()
    {
        await File.WriteAllTextAsync(PathOf("in.csv"), "name;note\r\nAna;\"x;y\"\r\nBia;\"multi\nline\"\r\n", TestContext.Current.CancellationToken);

        var result = await RunAsync(new CsvNode(), Context(new { operation = "read", path = PathOf("in.csv"), delimiter = ";" }));
        var items = result.Outputs["main"];

        Assert.Equal(2, items.Count);
        Assert.Equal("x;y", items[0]["note"]!.GetValue<string>());
        Assert.Equal("multi\nline", items[1]["note"]!.GetValue<string>());
    }

    [Fact]
    public async Task Csv_Write_UsesExplicitColumns()
    {
        var path = PathOf("out.csv");

        await RunAsync(new CsvNode(), Context(new { operation = "write", path, columns = new[] { "b", "a" } }, [Item(new { a = 1, b = 2, c = 3 })]));

        Assert.Equal("b,a\n2,1\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
