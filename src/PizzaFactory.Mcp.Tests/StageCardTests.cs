using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using PizzaFactory.Mcp.Tools;
using PizzaFactory.Stage;

namespace PizzaFactory.Mcp.Tests;

/// <summary>
/// The stage pizza as an MCP App: get_stage_orders points at a ui:// card that M365 Copilot renders
/// inline (postcard, name, pizza, the sentence, the seconds), with a plain-text answer underneath for
/// hosts that do not render apps.
/// </summary>
public sealed class StageCardTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private async Task<McpClient> ConnectAsync()
    {
        var http = factory.CreateClient();
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "mcp"), TransportMode = HttpTransportMode.StreamableHttp, Name = "card-test" },
            http);
        return await McpClient.CreateAsync(transport);
    }

    [Fact]
    public async Task get_stage_orders_points_at_the_stage_card()
    {
        await using var client = await ConnectAsync();

        var tool = (await client.ListToolsAsync()).Single(t => t.Name == "get_stage_orders");

        Assert.Equal(StageCard.Uri, tool.ProtocolTool.Meta!["ui"]!["resourceUri"]!.GetValue<string>());
        Assert.Equal(StageCard.Uri, tool.ProtocolTool.Meta!["openai/outputTemplate"]!.GetValue<string>());
    }

    [Fact]
    public async Task the_card_is_an_mcp_app_allowed_to_show_the_postcard()
    {
        await using var client = await ConnectAsync();

        Assert.Contains((await client.ListResourcesAsync()), r => r.Uri == StageCard.Uri && r.MimeType == StageCard.MimeType);
        var read = await client.ReadResourceAsync(StageCard.Uri);
        var html = Assert.IsType<TextResourceContents>(Assert.Single(read.Contents));

        Assert.Equal(StageCard.MimeType, html.MimeType);
        Assert.Contains("ui/initialize", html.Text);
        Assert.Contains("ui/notifications/tool-result", html.Text);
        var domains = html.Meta!["ui"]!["csp"]!["resourceDomains"]!.AsArray().Select(d => d!.GetValue<string>());
        Assert.Contains("https://stcopilotpizzafactory.blob.core.windows.net", domains);
    }

    [Theory]
    [InlineData("ui://pizza-factory/stage-pizza.html")]
    [InlineData("ui://pizza-factory/stage-pizza-stelle.html")]
    public async Task every_uri_copilot_may_have_cached_still_serves_the_card(string uri)
    {
        await using var client = await ConnectAsync();

        var read = await client.ReadResourceAsync(uri);
        var html = Assert.IsType<TextResourceContents>(Assert.Single(read.Contents));

        Assert.Equal(uri, html.Uri);
        Assert.Contains("Mille grazie", html.Text);
    }

    [Fact]
    public async Task the_tool_result_carries_the_card_data_and_a_text_answer()
    {
        await using var client = await ConnectAsync();

        var result = await client.CallToolAsync("get_stage_orders", new Dictionary<string, object?> { ["eventKey"] = "rehearsal" });

        Assert.NotEqual(true, result.IsError);
        Assert.Equal(JsonValueKind.Array, result.StructuredContent!.Value.GetProperty("orders").ValueKind);
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content));
        Assert.Equal(StageCard.Uri, result.Meta!["ui"]!["resourceUri"]!.GetValue<string>());
    }

    [Fact]
    public void the_csp_follows_the_configured_media_account()
    {
        var csp = StageCard.ContentMeta(new StageOptions { MediaAccount = new Uri("https://stother.blob.core.windows.net/") });

        var domains = csp["ui"]!["csp"]!["resourceDomains"]!.AsArray().Select(d => d!.GetValue<string>());
        Assert.Contains("https://stother.blob.core.windows.net", domains);
    }
}
