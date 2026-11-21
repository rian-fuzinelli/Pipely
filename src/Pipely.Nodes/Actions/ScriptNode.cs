using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pipely.Sdk;

namespace Pipely.Nodes.Actions;

public enum ScriptLanguage
{
    PowerShell,
    Bash,
    Python,
}

/// <summary>
/// Runs a script as an OS process with the Worker's privileges. Input items arrive on stdin as a JSON array.
/// Stdout that is a JSON array of objects (or one object) becomes the output items; any other text becomes
/// <c>[{ "stdout": "..." }]</c>. Stderr goes to the node log. A non-zero exit code fails the node.
/// Cancellation or timeout kills the whole process tree. Captured output is capped at 1 MB per stream.
/// </summary>
[PipelyNode("action.script", Name = "Script", Category = "Actions", Icon = "terminal",
    Description = "Run a PowerShell, Bash or Python script on the worker host.",
    ParametersSchema = """
    {"type":"object","required":["language","script"],"properties":{
      "language":{"type":"string","enum":["powershell","bash","python"]},
      "script":{"type":"string","title":"Script","format":"code"},
      "workingDirectory":{"type":"string","title":"Working directory"}}}
    """)]
public sealed class ScriptNode : INodeExecutor
{
    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var p = context.GetParameters(0);
        var language = p.Enum("language", ScriptLanguage.PowerShell);
        var scriptPath = Path.Combine(Path.GetTempPath(), $"pipely-{context.ExecutionId:N}-{context.NodeId}{Extension(language)}");
        await File.WriteAllTextAsync(scriptPath, p.Required("script"), new UTF8Encoding(false), cancellationToken);

        try
        {
            using var process = Start(language, scriptPath, p.Optional("workingDirectory"));
            using var kill = cancellationToken.Register(() => TryKill(process));

            var stdout = Capture(process.StandardOutput.BaseStream, cancellationToken);
            var stderr = Capture(process.StandardError.BaseStream, cancellationToken);

            var input = new JsonArray([.. context.Items.Select(i => i.DeepClone())]).ToJsonString();
            try
            {
                await process.StandardInput.WriteAsync(input.AsMemory(), cancellationToken);
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // The script exited without reading stdin; that is allowed.
            }

            await process.WaitForExitAsync(cancellationToken);
            var (outText, outTruncated) = await stdout;
            var (errText, errTruncated) = await stderr;

            if (outTruncated || errTruncated)
            {
                context.Logger.LogWarning($"Script output exceeded {Limits.MaxCapturedOutputBytes} bytes and was truncated.");
            }

            foreach (var line in errText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                context.Logger.LogWarning(line);
            }

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"Script exited with code {process.ExitCode}: {Tail(errText)}");
            }

            return NodeResult.Main(ToItems(outText, outTruncated));
        }
        finally
        {
            File.Delete(scriptPath);
        }
    }

    private static Process Start(ScriptLanguage language, string scriptPath, string? workingDirectory)
    {
        var (fileName, args) = language switch
        {
            ScriptLanguage.PowerShell => (OperatingSystem.IsWindows() ? "powershell" : "pwsh", new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", scriptPath }),
            ScriptLanguage.Bash => ("bash", new[] { scriptPath }),
            _ => (OperatingSystem.IsWindows() ? "python" : "python3", new[] { scriptPath }),
        };

        var info = new ProcessStartInfo(fileName, args)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory ?? Path.GetDirectoryName(scriptPath)!,
        };

        try
        {
            return Process.Start(info) ?? throw new InvalidOperationException($"Could not start {fileName}.");
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException($"Interpreter '{fileName}' was not found on the worker host.", ex);
        }
    }

    /// <summary>Keeps the first bytes up to the limit and drains the rest so the child never blocks on a full pipe.</summary>
    private static async Task<(string Text, bool Truncated)> Capture(Stream stream, CancellationToken ct)
    {
        using var kept = new MemoryStream();
        var buffer = new byte[16 * 1024];
        var truncated = false;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            var room = Limits.MaxCapturedOutputBytes - (int)kept.Length;
            if (room > 0)
            {
                kept.Write(buffer, 0, Math.Min(room, read));
            }

            truncated |= read > room;
        }

        return (Encoding.UTF8.GetString(kept.ToArray()), truncated);
    }

    private static List<JsonObject> ToItems(string stdout, bool truncated)
    {
        var trimmed = stdout.Trim();
        if (trimmed.Length == 0)
        {
            return [];
        }

        if (!truncated && trimmed[0] is '[' or '{')
        {
            try
            {
                switch (JsonNode.Parse(trimmed))
                {
                    case JsonArray array when array.All(n => n is JsonObject):
                        return [.. array.Select(n => n!.DeepClone().AsObject())];
                    case JsonObject obj:
                        return [obj];
                }
            }
            catch (JsonException)
            {
                // Not JSON after all; fall back to raw text.
            }
        }

        return [new JsonObject { ["stdout"] = stdout }];
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited.
        }
    }

    private static string Tail(string text) => text.Length <= 500 ? text.Trim() : text[^500..].Trim();

    private static string Extension(ScriptLanguage language) => language switch
    {
        ScriptLanguage.PowerShell => ".ps1",
        ScriptLanguage.Bash => ".sh",
        _ => ".py",
    };
}
