# Writing Pipely plugins

A plugin adds node types to Pipely. It is a .NET 10 class library that references `Pipely.Sdk`
and contains one or more classes implementing `INodeExecutor`, each marked with `[PipelyNode]`.

## 1. Create the project

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <!-- Compile against the SDK, but do not ship it: Pipely provides it at runtime. -->
    <PackageReference Include="Pipely.Sdk" Version="0.1.0" ExcludeAssets="runtime" />
  </ItemGroup>
</Project>
```

## 2. Write a node

```csharp
using Pipely.Sdk;

[PipelyNode("hello.greet", Name = "Greet", Category = "Samples", Icon = "smile",
    Description = "Greets the name given in the parameters.",
    ParametersSchema = """
    {"type":"object","required":["name"],"properties":{"name":{"type":"string","title":"Name"}}}
    """)]
public sealed class HelloNode : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var output = context.Items.Select((item, i) =>
        {
            var copy = item.DeepClone().AsObject();
            copy["greeting"] = $"Hello, {context.GetParameters(i)["name"]}!";
            return copy;
        }).ToList();

        return Task.FromResult(NodeResult.Main(output));
    }
}
```

A complete example lives in [`samples/Pipely.Plugin.Hello`](../samples/Pipely.Plugin.Hello).

### The contract

| Member | What it gives you |
|---|---|
| `context.Items` | Input items (JSON objects) from every incoming connection. |
| `context.GetParameters(i)` | The node's parameters with `{{ }}` expressions resolved against item `i`. |
| `context.GetCredentialAsync()` | The decrypted credential attached to the node, or `null`. Its values are masked in logs. |
| `context.Logger` | Lines shown in the execution history (`LogInfo`, `LogWarning`, `LogError`). |
| `NodeResult.Main(items)` | Emit items on the single `main` port. |
| `NodeResult.Ports(dict)` | Emit on several ports; declare them in `[PipelyNode(Outputs = [...])]`. |
| `cancellationToken` | Cancelled on user cancel and on node/execution timeout. Honor it. |

Rules:

- **Type ids are unique and namespaced** (`vendor.action`). A plugin that reuses an existing type is rejected.
  Ids starting with `trigger.` are treated as triggers.
- **Executors must be stateless.** One instance may be created per run; keep state in items.
- **Throw to fail the node.** The engine records the error and applies the node's retry policy.
- **Constructor injection works** for services the Worker registers, such as `IHttpClientFactory`.
- `ParametersSchema` is a JSON Schema object. The editor builds the node's form from it.

## 3. Install it

```
dotnet publish -c Release -o out
```

Copy the contents of `out/` to `<Plugins:Path>/<PluginName>/`. The default path is `plugins/` next to the API and
the Worker, and both must see the same folder. By default the main assembly is `<PluginName>.dll`. To use another
name, add a `plugin.json` to the folder:

```json
{ "assembly": "MyCompany.Pipely.Nodes.dll" }
```

Restart the API and the Worker. Admins can check the result at `GET /api/v1/plugins`, and the Worker logs one line
per plugin. A plugin that fails to load is skipped and never stops Pipely.

Each plugin loads in its own `AssemblyLoadContext`, so it can ship its own dependency versions. `Pipely.Sdk`, and any
assembly the host already loaded, always come from the host.

## Security

Plugins run inside the Worker process with the Worker's permissions, and so do scripts. Install only plugins you
trust. Loading is all-or-nothing per plugin.

## Removing a plugin

Flows that use a removed node type can no longer be published: publishing returns 400 on that node. Their existing
executions fail right away with `Unknown node type '...' (missing plugin?)`.
