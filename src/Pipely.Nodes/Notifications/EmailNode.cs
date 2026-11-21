using System.Net;
using System.Net.Mail;
using System.Text.Json.Nodes;
using Pipely.Sdk;

namespace Pipely.Nodes.Notifications;

public sealed record SmtpSettings(string Host, int Port, bool EnableSsl, string? Username, string? Password, string From);

public sealed record EmailMessage(string From, IReadOnlyList<string> To, string Subject, string Body, bool IsHtml);

/// <summary>Seam over SMTP so the node can be tested without a mail server.</summary>
public interface IMailSender
{
    Task SendAsync(SmtpSettings settings, EmailMessage message, CancellationToken cancellationToken);
}

public sealed class SmtpMailSender : IMailSender
{
    public async Task SendAsync(SmtpSettings settings, EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(message);

        using var client = new SmtpClient(settings.Host, settings.Port) { EnableSsl = settings.EnableSsl };
        if (settings.Username is not null)
        {
            client.Credentials = new NetworkCredential(settings.Username, settings.Password);
        }

        using var mail = new MailMessage { From = new MailAddress(message.From), Subject = message.Subject, Body = message.Body, IsBodyHtml = message.IsHtml };
        foreach (var to in message.To)
        {
            mail.To.Add(to);
        }

        await client.SendMailAsync(mail, cancellationToken);
    }
}

/// <summary>
/// Sends one e-mail per item. SMTP settings come from the attached credential:
/// <c>{ host, port, enableSsl, username, password, from }</c>.
/// </summary>
[PipelyNode("notify.email", Name = "Email", Category = "Notifications", Icon = "mail",
    Description = "Send an e-mail through your SMTP server.",
    ParametersSchema = """
    {"type":"object","required":["to","subject"],"properties":{
      "to":{"type":"string","title":"To (comma separated)"},
      "subject":{"type":"string","title":"Subject"},
      "body":{"type":"string","title":"Body","format":"textarea"},
      "html":{"type":"boolean","title":"Body is HTML","default":false}}}
    """)]
public sealed class EmailNode(IMailSender sender) : INodeExecutor
{
    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var credential = await context.GetCredentialAsync(cancellationToken)
            ?? throw new InvalidOperationException("Attach an SMTP credential to the Email node.");
        var smtp = new SmtpSettings(
            credential.Required("host"),
            credential.Int("port", 587),
            credential.Bool("enableSsl", fallback: true),
            credential.Optional("username"),
            credential.Optional("password"),
            credential.Required("from"));

        for (var i = 0; i < context.Items.Count; i++)
        {
            var p = context.GetParameters(i);
            var to = p.Required("to").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var message = new EmailMessage(smtp.From, to, p.Required("subject"), p.Optional("body") ?? string.Empty, p.Bool("html"));
            await sender.SendAsync(smtp, message, cancellationToken);
            context.Logger.LogInfo($"E-mail sent to {string.Join(", ", to)}.");
        }

        return NodeResult.Main(context.Items);
    }
}
