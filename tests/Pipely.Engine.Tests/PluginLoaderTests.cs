using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Pipely.Domain.Executions;
using Pipely.Engine.Plugins;
using Pipely.Engine.Tests.Runner;
using Pipely.Sdk;

namespace Pipely.Engine.Tests;

public sealed class PluginLoaderTests : IDisposable
{
    private readonly string _plugins = Directory.CreateTempSubdirectory("pipely-plugins-").FullName;

    private static string HelloBuildDir => typeof(PluginLoaderTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "HelloPluginDir").Value!;

    private void InstallHello(string folder = "Pipely.Plugin.Hello")
    {
        var target = Directory.CreateDirectory(Path.Combine(_plugins, folder)).FullName;
        foreach (var file in Directory.EnumerateFiles(HelloBuildDir))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        if (folder != "Pipely.Plugin.Hello")
        {
            File.WriteAllText(Path.Combine(target, "plugin.json"), """{"assembly":"Pipely.Plugin.Hello.dll"}""");
        }
    }

    [Fact]
    public async Task SamplePlugin_IsRegistered_AndRunsWithTheHostSdkTypes()
    {
        InstallHello();
        var registry = new NodeRegistry();

        var info = Assert.Single(PluginLoader.LoadAll(_plugins, registry));
        var descriptor = registry.Get("hello.greet");
        var executor = (INodeExecutor)ActivatorUtilities.CreateInstance(new ServiceCollection().BuildServiceProvider(), descriptor.ExecutorType);
        var context = new NodeContext(
            Guid.NewGuid(), "n", "Greet", [new JsonObject { ["id"] = 1 }],
            _ => new JsonObject { ["name"] = "Pipely" }, _ => Task.FromResult<JsonObject?>(null), new NullLogger());
        var result = await executor.ExecuteAsync(context, TestContext.Current.CancellationToken);

        Assert.True(info.Loaded);
        Assert.Equal(["hello.greet"], info.NodeTypes);
        Assert.Equal("Samples", descriptor.Metadata.Category);
        Assert.Equal("Hello, Pipely!", result.Outputs["main"][0]["greeting"]!.GetValue<string>());
    }

    [Fact]
    public void BrokenOrEmptyPlugins_AreReported_WithoutAffectingOthers()
    {
        InstallHello();
        var broken = Directory.CreateDirectory(Path.Combine(_plugins, "Broken")).FullName;
        File.WriteAllText(Path.Combine(broken, "Broken.dll"), "not an assembly");
        Directory.CreateDirectory(Path.Combine(_plugins, "Empty"));
        var registry = new NodeRegistry();

        var results = PluginLoader.LoadAll(_plugins, registry).ToDictionary(p => p.Name);

        Assert.False(results["Broken"].Loaded);
        Assert.NotNull(results["Broken"].Error);
        Assert.False(results["Empty"].Loaded);
        Assert.Contains("not found", results["Empty"].Error, StringComparison.Ordinal);
        Assert.True(results["Pipely.Plugin.Hello"].Loaded);
        Assert.True(registry.Contains("hello.greet"));
    }

    [Fact]
    public void PluginReusingAnExistingNodeType_IsRejected()
    {
        InstallHello("A-Hello");
        InstallHello("B-HelloAgain");
        var registry = new NodeRegistry();

        var results = PluginLoader.LoadAll(_plugins, registry);

        Assert.True(results[0].Loaded);
        Assert.False(results[1].Loaded);
        Assert.Contains("already registered", results[1].Error, StringComparison.Ordinal);
    }

    [Fact]
    public void RelativePluginsPath_IsResolvedAgainstTheWorkingDirectory()
    {
        InstallHello();
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, _plugins);

        var info = Assert.Single(PluginLoader.LoadAll(relative, new NodeRegistry()));

        Assert.True(info.Loaded, info.Error);
    }

    [Fact]
    public void MissingPluginsFolder_LoadsNothing()
    {
        Assert.Empty(PluginLoader.LoadAll(Path.Combine(_plugins, "nope"), new NodeRegistry()));
    }

    [Fact]
    public async Task Execution_WithUnknownNodeType_FailsClearly_WithoutRunningAnything()
    {
        await using var h = new RunnerHarness();
        var id = await h.QueueAsync(
            [RunnerHarness.Node("t", "trigger.test"), RunnerHarness.Node("gone", "plugin.gone")],
            [RunnerHarness.Edge("t", "gone")]);

        await h.RunAsync(id);
        var (execution, runs, _) = await h.LoadAsync(id);

        Assert.Equal(ExecutionStatus.Failed, execution.Status);
        Assert.Contains("Unknown node type 'plugin.gone'", execution.Error, StringComparison.Ordinal);
        Assert.Empty(runs);
    }

    private sealed class NullLogger : INodeLogger
    {
        public void LogInfo(string message) { }

        public void LogWarning(string message) { }

        public void LogError(string message) { }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_plugins, recursive: true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Windows keeps loaded plugin DLLs locked until the process exits; the temp folder is left behind.
        }
    }
}
