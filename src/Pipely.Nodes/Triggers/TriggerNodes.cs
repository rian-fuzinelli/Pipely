using Pipely.Sdk;

namespace Pipely.Nodes.Triggers;

// Trigger nodes only hand the event items to the flow. What fires them (Quartz schedules,
// folder watchers, the webhook endpoint) lives in the Worker and the API; their parameters
// below are read by those services.

[PipelyNode("trigger.cron", Name = "Schedule", Category = "Triggers", Icon = "clock",
    Description = "Run on a cron schedule.",
    ParametersSchema = """
    {"type":"object","required":["cron"],"properties":{
      "cron":{"type":"string","title":"Cron expression","description":"5 fields, e.g. */15 * * * *"},
      "timeZone":{"type":"string","title":"Time zone","default":"UTC"},
      "overlap":{"type":"string","enum":["skip","queue"],"default":"skip","title":"If the previous run is still going"}}}
    """)]
public sealed class CronTrigger : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken) =>
        Task.FromResult(NodeResult.Main(context.Items.Count > 0 ? context.Items : [[]]));
}

[PipelyNode("trigger.folder", Name = "Folder", Category = "Triggers", Icon = "folder",
    Description = "Run when files are created, changed or deleted in a folder.",
    ParametersSchema = """
    {"type":"object","required":["path"],"properties":{
      "path":{"type":"string","title":"Folder"},
      "filter":{"type":"string","title":"Glob filter","default":"*"},
      "events":{"type":"array","items":{"type":"string","enum":["created","changed","deleted"]},"default":["created"]}}}
    """)]
public sealed class FolderTrigger : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken) =>
        Task.FromResult(NodeResult.Main(context.Items));
}

[PipelyNode("trigger.webhook", Name = "Webhook", Category = "Triggers", Icon = "webhook",
    Description = "Run when an HTTP request hits /hooks/{flowId}/{path}.",
    ParametersSchema = """
    {"type":"object","properties":{
      "path":{"type":"string","title":"Path","default":"default"},
      "method":{"type":"string","enum":["POST","GET"],"default":"POST"},
      "token":{"type":"string","title":"Token (optional, sent as X-Pipely-Token)"}}}
    """)]
public sealed class WebhookTrigger : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken) =>
        Task.FromResult(NodeResult.Main(context.Items));
}
