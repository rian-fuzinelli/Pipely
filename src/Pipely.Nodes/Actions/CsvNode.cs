using System.Text;
using System.Text.Json.Nodes;
using Pipely.Sdk;

namespace Pipely.Nodes.Actions;

public enum CsvOperation
{
    Read,
    Write,
    Append,
}

/// <summary>
/// Read: turns a CSV file into one item per row (header row gives field names).
/// Write/Append: writes every input item as a row; Append adds the header only when the file is new or empty.
/// Parameters are read from the first item, so one node call handles one file.
/// </summary>
[PipelyNode("action.csv", Name = "CSV", Category = "Actions", Icon = "table",
    Description = "Read rows from a CSV file or write items to one.",
    ParametersSchema = """
    {"type":"object","required":["operation","path"],"properties":{
      "operation":{"type":"string","enum":["read","write","append"]},
      "path":{"type":"string","title":"Path"},
      "delimiter":{"type":"string","default":",","maxLength":1},
      "columns":{"type":"array","items":{"type":"string"},"title":"Columns (write/append; default: fields of the first item)"}}}
    """)]
public sealed class CsvNode : INodeExecutor
{
    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var p = context.GetParameters(0);
        var path = Path.GetFullPath(p.Required("path"));
        var delimiter = (p.Optional("delimiter") ?? ",") is { Length: 1 } d ? d[0] : throw new ArgumentException("Delimiter must be one character.");

        switch (p.Enum("operation", CsvOperation.Read))
        {
            case CsvOperation.Read:
                var text = await File.ReadAllTextAsync(path, cancellationToken);
                return NodeResult.Main(ToItems(Csv.Parse(text, delimiter)));

            default:
                var append = p.Enum("operation", CsvOperation.Read) == CsvOperation.Append;
                var columns = p.Array("columns").Select(c => c!.GetValue<string>()).ToList();
                if (columns.Count == 0)
                {
                    columns = context.Items.Count > 0 ? [.. context.Items[0].Select(kv => kv.Key)] : [];
                }

                var writeHeader = !append || !File.Exists(path) || new FileInfo(path).Length == 0;
                var csv = new StringBuilder();
                if (writeHeader)
                {
                    csv.Append(Csv.Line(columns, delimiter));
                }

                foreach (var item in context.Items)
                {
                    csv.Append(Csv.Line(columns.Select(c => Cell(item[c])), delimiter));
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (append)
                {
                    await File.AppendAllTextAsync(path, csv.ToString(), Encoding.UTF8, cancellationToken);
                }
                else
                {
                    await File.WriteAllTextAsync(path, csv.ToString(), Encoding.UTF8, cancellationToken);
                }

                return NodeResult.Main([new JsonObject { ["path"] = path, ["rows"] = context.Items.Count }]);
        }
    }

    private static List<JsonObject> ToItems(List<List<string>> rows)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var header = rows[0];
        return [.. rows.Skip(1).Select(row =>
        {
            var item = new JsonObject();
            for (var c = 0; c < header.Count; c++)
            {
                item[header[c]] = c < row.Count ? row[c] : null;
            }

            return item;
        })];
    }

    private static string Cell(JsonNode? value) => value switch
    {
        null => string.Empty,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        var other => other.ToJsonString(),
    };
}

/// <summary>Minimal RFC 4180 reader/writer: quoted fields, escaped quotes, embedded delimiters and newlines.</summary>
internal static class Csv
{
    public static List<List<string>> Parse(string text, char delimiter)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == delimiter)
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                row.Add(field.ToString());
                field.Clear();
                rows.Add(row);
                row = [];
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }

    public static string Line(IEnumerable<string> cells, char delimiter) =>
        string.Join(delimiter, cells.Select(cell => Quote(cell, delimiter))) + "\n";

    private static string Quote(string cell, char delimiter) =>
        cell.IndexOfAny([delimiter, '"', '\n', '\r']) >= 0 ? $"\"{cell.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : cell;
}
