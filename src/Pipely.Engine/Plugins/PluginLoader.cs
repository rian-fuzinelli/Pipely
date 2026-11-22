using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;

namespace Pipely.Engine.Plugins;

/// <summary>Outcome of loading one plugin folder; failures are recorded, never thrown.</summary>
public sealed record PluginInfo(string Name, string Directory, bool Loaded, string? Error, IReadOnlyList<string> NodeTypes);

public sealed class PluginOptions
{
    public const string Section = "Plugins";

    /// <summary>Each subfolder is one plugin: <c>plugins/&lt;name&gt;/&lt;name&gt;.dll</c>, or the assembly named in <c>plugin.json</c>.</summary>
    public string Path { get; set; } = "plugins";
}

/// <summary>
/// Loads node plugins at startup, each in its own <see cref="AssemblyLoadContext"/> so plugins can carry their own
/// dependency versions. The SDK and framework assemblies always come from the host, so <c>INodeExecutor</c> and
/// <c>NodeContext</c> are the same types on both sides. A plugin that fails to load, declares an invalid node or
/// reuses an existing node type is skipped as a whole and reported; it never takes the host down.
/// </summary>
public static class PluginLoader
{
    public static IReadOnlyList<PluginInfo> LoadAll(string pluginsPath, NodeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        // AssemblyLoadContext only accepts absolute paths; a relative Plugins:Path resolves against the working directory.
        pluginsPath = System.IO.Path.GetFullPath(pluginsPath);
        if (!System.IO.Directory.Exists(pluginsPath))
        {
            return [];
        }

        return [.. System.IO.Directory.EnumerateDirectories(pluginsPath).Order(StringComparer.Ordinal).Select(dir => Load(dir, registry))];
    }

    private static PluginInfo Load(string directory, NodeRegistry registry)
    {
        var name = System.IO.Path.GetFileName(directory);
        try
        {
            var assemblyPath = System.IO.Path.Combine(directory, MainAssemblyName(directory, name));
            if (!File.Exists(assemblyPath))
            {
                return new PluginInfo(name, directory, false, $"{System.IO.Path.GetFileName(assemblyPath)} not found.", []);
            }

            var context = new PluginLoadContext(name, assemblyPath);
            var assembly = context.LoadFromAssemblyPath(assemblyPath);

            // Validate the whole plugin on its own before touching the shared registry: all or nothing.
            var candidate = new NodeRegistry();
            candidate.RegisterAssembly(assembly);
            if (candidate.All.Count == 0)
            {
                return new PluginInfo(name, directory, false, "No [PipelyNode] executors found.", []);
            }

            var clash = candidate.All.Select(d => d.Metadata.Type).FirstOrDefault(registry.Contains);
            if (clash is not null)
            {
                return new PluginInfo(name, directory, false, $"Node type '{clash}' is already registered.", []);
            }

            foreach (var descriptor in candidate.All)
            {
                registry.Register(descriptor.ExecutorType);
            }

            return new PluginInfo(name, directory, true, null, [.. candidate.All.Select(d => d.Metadata.Type).Order(StringComparer.Ordinal)]);
        }
        catch (Exception ex) when (ex is BadImageFormatException or FileLoadException or FileNotFoundException
            or ReflectionTypeLoadException or ArgumentException or InvalidOperationException or JsonException or IOException)
        {
            return new PluginInfo(name, directory, false, ex.Message, []);
        }
    }

    private static string MainAssemblyName(string directory, string folderName)
    {
        var manifest = System.IO.Path.Combine(directory, "plugin.json");
        if (File.Exists(manifest)
            && JsonDocument.Parse(File.ReadAllText(manifest)).RootElement.TryGetProperty("assembly", out var assembly)
            && assembly.GetString() is { Length: > 0 } fileName)
        {
            return System.IO.Path.GetFileName(fileName); // never escape the plugin folder
        }

        return $"{folderName}.dll";
    }

    private sealed class PluginLoadContext(string name, string mainAssemblyPath) : AssemblyLoadContext($"pipely-plugin:{name}")
    {
        private readonly AssemblyDependencyResolver _resolver = new(mainAssemblyPath);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // Shared contract and anything the host already provides: use the host's copy.
            if (IsShared(assemblyName))
            {
                return null;
            }

            return _resolver.ResolveAssemblyToPath(assemblyName) is { } path ? LoadFromAssemblyPath(path) : null;
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) =>
            _resolver.ResolveUnmanagedDllToPath(unmanagedDllName) is { } path ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;

        private static bool IsShared(AssemblyName assemblyName) =>
            assemblyName.Name is { } n
            && (n == "Pipely.Sdk"
                || Default.Assemblies.Any(a => string.Equals(a.GetName().Name, n, StringComparison.Ordinal)));
    }
}
