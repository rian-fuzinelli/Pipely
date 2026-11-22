using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Pipely.Domain.Users;

namespace Pipely.Api.Tests;

public sealed class PluginApiTests : IDisposable
{
    private readonly string _plugins = Directory.CreateTempSubdirectory("pipely-api-plugins-").FullName;
    private readonly PipelyApiFactory _factory;

    public PluginApiTests()
    {
        var helloBuild = typeof(PluginApiTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "HelloPluginDir").Value!;
        var target = Directory.CreateDirectory(Path.Combine(_plugins, "Pipely.Plugin.Hello")).FullName;
        foreach (var file in Directory.EnumerateFiles(helloBuild))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        Directory.CreateDirectory(Path.Combine(_plugins, "Empty"));
        _factory = new PipelyApiFactory(pluginsPath: _plugins);
    }

    [Fact]
    public async Task PluginNodes_AppearInCatalog_AndPluginStatusIsAdminOnly()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await _factory.AdminAsync();
        using var editor = await _factory.UserAsync(Role.Editor);

        var catalog = (await editor.GetFromJsonAsync<JsonElement[]>("/api/v1/nodes/catalog", ct))!;
        var plugins = (await admin.GetFromJsonAsync<JsonElement[]>("/api/v1/plugins", ct))!.ToDictionary(p => p.GetProperty("name").GetString()!);
        var forbidden = await editor.GetAsync("/api/v1/plugins", ct);

        Assert.Contains(catalog, n => n.GetProperty("type").GetString() == "hello.greet");
        Assert.True(plugins["Pipely.Plugin.Hello"].GetProperty("loaded").GetBoolean());
        Assert.False(plugins["Empty"].GetProperty("loaded").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    public void Dispose()
    {
        _factory.Dispose();
        try
        {
            Directory.Delete(_plugins, recursive: true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Loaded plugin DLLs stay locked on Windows until the test process exits.
        }
    }
}
