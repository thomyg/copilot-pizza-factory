using System.ComponentModel;
using System.Reflection;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PizzaFactory.Stage;

namespace PizzaFactory.Mcp.Tools;

/// <summary>
/// The stage pizza as an MCP App (MCP Apps extension, rendered inline by M365 Copilot): one card with
/// the room postcard, the first name, the pizza, the sentence from the stage and the seconds to the
/// Vespa. get_stage_orders points at it through <c>_meta.ui.resourceUri</c>.
/// </summary>
[McpServerResourceType]
public sealed class StageCard(StageOptions? stage = null)
{
    // Never rename: Copilot caches the tool list (with this URI) per agent, but reads the HTML fresh
    // on every call, so a new URI breaks the card while a new HTML under the old URI just works.
    public const string Uri = "ui://pizza-factory/stage-pizza.html";

    /// <summary>A URI the card briefly had on 2026-11-07; kept so a tool list Copilot cached then still resolves.</summary>
    public const string AliasUri = "ui://pizza-factory/stage-pizza-stelle.html";
    public const string MimeType = "text/html;profile=mcp-app";
    public const string ToolMetaJson = """{"resourceUri":"ui://pizza-factory/stage-pizza.html"}""";

    /// <summary>The blob account the postcards come from when nothing is configured (the live demo).</summary>
    private const string DefaultMediaOrigin = "https://stcopilotpizzafactory.blob.core.windows.net";

    private static readonly Lazy<string> Html = new(() =>
    {
        using var stream = typeof(StageCard).Assembly.GetManifestResourceStream("PizzaFactory.Mcp.Widgets.stage-pizza.html")
            ?? throw new InvalidOperationException("The stage card HTML is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    [McpServerResource(UriTemplate = Uri, Name = "stage-pizza-card", Title = "The stage pizza", MimeType = MimeType)]
    [Description("Card for get_stage_orders: postcard of the room, who ordered which pizza from the stage, and how fast it reached the Vespa.")]
    public TextResourceContents Read() => new()
    {
        Uri = Uri,
        MimeType = MimeType,
        Text = Html.Value,
        Meta = ContentMeta(stage),
    };

    [McpServerResource(UriTemplate = AliasUri, Name = "stage-pizza-card-alias", Title = "The stage pizza", MimeType = MimeType)]
    [Description("Same card as stage-pizza-card, under a URI a cached tool list may still point at.")]
    public TextResourceContents ReadAlias() => new()
    {
        Uri = AliasUri,
        MimeType = MimeType,
        Text = Html.Value,
        Meta = ContentMeta(stage),
    };

    /// <summary>
    /// <c>_meta.ui.csp</c> for the card: the postcard is a short-lived SAS link on the stage-media
    /// account, so that origin (and only that one) may serve images to the widget.
    /// </summary>
    public static JsonObject ContentMeta(StageOptions? stage)
    {
        var origin = stage?.MediaAccount is { } account ? account.GetLeftPart(UriPartial.Authority) : DefaultMediaOrigin;
        return new JsonObject
        {
            ["ui"] = new JsonObject
            {
                ["csp"] = new JsonObject
                {
                    ["resourceDomains"] = new JsonArray(origin),
                    ["connectDomains"] = new JsonArray(),
                },
            },
        };
    }

    /// <summary>The same pointer on the tool result, for hosts that read it there.</summary>
    public static JsonObject ResultMeta() => new() { ["ui"] = JsonNode.Parse(ToolMetaJson), ["openai/outputTemplate"] = Uri };
}
