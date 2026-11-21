using System.Diagnostics;
using Pipely.Nodes.Actions;
using static Pipely.Nodes.Tests.NodeHarness;

namespace Pipely.Nodes.Tests;

/// <summary>Uses the shell every CI/dev machine has: PowerShell on Windows, Bash elsewhere.</summary>
public sealed class ScriptNodeTests
{
    private static readonly bool Windows = OperatingSystem.IsWindows();

    private static object Script(string powershell, string bash) =>
        new { language = Windows ? "powershell" : "bash", script = Windows ? powershell : bash };

    [Fact]
    public async Task JsonStdout_BecomesItems_AndStdinCarriesInput()
    {
        var parameters = Script(
            powershell: "$items = [Console]::In.ReadToEnd() | ConvertFrom-Json; ConvertTo-Json -Compress -InputObject @($items | ForEach-Object { @{ n = $_.n * 10 } })",
            bash: "read -r input; echo \"$input\" | sed 's/\"n\":\\([0-9]*\\)/\"n\":\\10/g'");

        var result = await RunAsync(new ScriptNode(), Context(parameters, [Item(new { n = 1 }), Item(new { n = 2 })]));

        Assert.Equal([10, 20], result.Outputs["main"].Select(i => i["n"]!.GetValue<int>()));
    }

    [Fact]
    public async Task PlainStdout_BecomesStdoutItem_AndStderrIsLogged()
    {
        var logger = new TestLogger();
        var parameters = Script(powershell: "[Console]::Error.WriteLine('careful'); 'hello'", bash: "echo careful >&2; echo hello");

        var result = await RunAsync(new ScriptNode(), Context(parameters, logger: logger));

        Assert.Equal("hello", result.Outputs["main"][0]["stdout"]!.GetValue<string>().Trim());
        Assert.Contains(logger.Lines, l => l.Contains("careful", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NonZeroExit_FailsWithStderr()
    {
        var parameters = Script(powershell: "[Console]::Error.WriteLine('bad input'); exit 3", bash: "echo 'bad input' >&2; exit 3");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(new ScriptNode(), Context(parameters)));

        Assert.Contains("code 3", ex.Message, StringComparison.Ordinal);
        Assert.Contains("bad input", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancellation_KillsTheProcessQuickly()
    {
        var parameters = Script(powershell: "Start-Sleep -Seconds 60", bash: "sleep 60");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var watch = Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ScriptNode().ExecuteAsync(Context(parameters), cts.Token));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"took {watch.Elapsed}");
    }

    [Fact]
    public async Task HugeOutput_IsTruncatedWithWarning()
    {
        var logger = new TestLogger();
        var parameters = Script(powershell: "[Console]::Out.Write('x' * 2000000)", bash: "head -c 2000000 /dev/zero | tr '\\0' x");

        var result = await RunAsync(new ScriptNode(), Context(parameters, logger: logger));

        Assert.Equal(1024 * 1024, result.Outputs["main"][0]["stdout"]!.GetValue<string>().Length);
        Assert.Contains(logger.Lines, l => l.Contains("truncated", StringComparison.Ordinal));
    }
}
