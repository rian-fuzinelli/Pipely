using System.Text;
using System.Text.Json.Nodes;
using Pipely.Sdk;

namespace Pipely.Nodes.Actions;

public enum FileOperation
{
    Read,
    Write,
    Append,
    Rename,
    Move,
    Delete,
}

/// <summary>
/// File operations on the Worker's file system, once per item. Emits <c>{ path, name, directory, size }</c>
/// plus <c>content</c> for reads. Rename takes a new file name; Move takes a destination directory or path.
/// </summary>
[PipelyNode("action.file", Name = "File", Category = "Actions", Icon = "file",
    Description = "Read, write, rename, move or delete files.",
    ParametersSchema = """
    {"type":"object","required":["operation","path"],"properties":{
      "operation":{"type":"string","enum":["read","write","append","rename","move","delete"]},
      "path":{"type":"string","title":"Path"},
      "content":{"type":"string","title":"Content (write/append)"},
      "destination":{"type":"string","title":"New name (rename) or destination (move)"},
      "overwrite":{"type":"boolean","default":false}}}
    """)]
public sealed class FileNode : INodeExecutor
{
    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var output = new List<JsonObject>(context.Items.Count);
        for (var i = 0; i < context.Items.Count; i++)
        {
            var p = context.GetParameters(i);
            var path = Path.GetFullPath(p.Required("path"));
            var overwrite = p.Bool("overwrite");

            switch (p.Enum("operation", FileOperation.Read))
            {
                case FileOperation.Read:
                    var info = new FileInfo(path);
                    if (info.Length > Limits.MaxItemBytes)
                    {
                        throw new InvalidOperationException($"{path} is larger than {Limits.MaxItemBytes} bytes.");
                    }

                    var result = Describe(path);
                    result["content"] = await File.ReadAllTextAsync(path, cancellationToken);
                    output.Add(result);
                    break;

                case FileOperation.Write:
                    if (File.Exists(path) && !overwrite)
                    {
                        throw new IOException($"{path} already exists and overwrite is off.");
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await File.WriteAllTextAsync(path, p.Optional("content") ?? string.Empty, Encoding.UTF8, cancellationToken);
                    output.Add(Describe(path));
                    break;

                case FileOperation.Append:
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await File.AppendAllTextAsync(path, p.Optional("content") ?? string.Empty, Encoding.UTF8, cancellationToken);
                    output.Add(Describe(path));
                    break;

                case FileOperation.Rename:
                    var newName = p.Required("destination");
                    if (newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    {
                        throw new ArgumentException($"'{newName}' is not a valid file name; use Move to change directories.");
                    }

                    var renamed = Path.Combine(Path.GetDirectoryName(path)!, newName);
                    File.Move(path, renamed, overwrite);
                    output.Add(Describe(renamed));
                    break;

                case FileOperation.Move:
                    var destination = Path.GetFullPath(p.Required("destination"));
                    if (Directory.Exists(destination))
                    {
                        destination = Path.Combine(destination, Path.GetFileName(path));
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Move(path, destination, overwrite);
                    output.Add(Describe(destination));
                    break;

                case FileOperation.Delete:
                    var deleted = Describe(path);
                    File.Delete(path);
                    output.Add(deleted);
                    break;
            }
        }

        return NodeResult.Main(output);
    }

    private static JsonObject Describe(string path)
    {
        var info = new FileInfo(path);
        return new JsonObject
        {
            ["path"] = info.FullName,
            ["name"] = info.Name,
            ["directory"] = info.DirectoryName,
            ["size"] = info.Exists ? info.Length : null,
        };
    }
}
