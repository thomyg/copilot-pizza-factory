using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PizzaFactory.Domain;
using PizzaFactory.Domain.Abstractions;
using PizzaFactory.Domain.Entities;
using PizzaFactory.Stage;

namespace PizzaFactory.Mcp.Tools;

/// <summary>A step of the stage pizza, in seconds after the sentence was spoken.</summary>
public sealed record StageStepSeconds(double? Ordered, double? Bench, double? Oven, double? Boxed, double? Courier, double? VespaGone);

/// <summary>The room photo of the show, as Giuseppe saw it.</summary>
public sealed record StageRoomSummary(int? Headcount, string? Observation, string? CateringQuote, string? PostcardUrl, string Status, string? PhotoUrl = null);

/// <summary>One pizza ordered live from the conference stage.</summary>
public sealed record StageOrderSummary(
    string OrderId,
    string Guest,
    string Pizza,
    int Amount,
    string State,
    string EventKey,
    string Source,
    string? SaidOnStage,
    string? GiuseppeLine,
    string ReceivedAtVienna,
    double? SecondsSentenceToVespa,
    StageStepSeconds Steps,
    StageRoomSummary? Room);

/// <summary>
/// The stage pizzas: ordered live by the presenter for someone in the audience, marked in the
/// store (channel Stage + tag), so Copilot can tell the room afterwards who it was and how fast.
/// </summary>
[McpServerToolType]
public sealed class StageTools(IOrderRepository orders, StageOptions? stage = null, IStageMediaStore? media = null)
{
    private static readonly TimeZoneInfo Vienna = TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [McpServerTool(Name = "get_stage_orders", ReadOnly = true, Idempotent = true)]
    [McpMeta("ui", JsonValue = StageCard.ToolMetaJson)]
    [McpMeta("openai/outputTemplate", StageCard.Uri)]
    [Description("The pizzas ordered LIVE FROM THE CONFERENCE STAGE (the 'demo pizza', 'Bühnenpizza', 'die Pizza von vorhin'): who in the audience ordered it (first name), which pizza, the sentence that was spoken on stage, and how many seconds it took from that sentence to the delivery Vespa leaving. Newest first. Also returns the room photo's headcount and Giuseppe's catering quote for the whole hall, when a photo was taken. The result renders as a card with the postcard of the room, so never paste the postcard link. Use this for questions like 'who ordered the last demo pizza?', 'wer hat die letzte Demo-Pizza bestellt?', 'wie schnell war die Pizza?'.")]
    public async Task<CallToolResult> StageOrdersToolAsync(
        [Description("How many stage orders to return, newest first (1 to 5). Default 1: the last one.")] int take = 1,
        [Description("Optional show key, e.g. 'frontier-wien-2026-11-10'. Omit to use the show that is on now.")] string? eventKey = null,
        CancellationToken cancellationToken = default)
    {
        var found = await GetStageOrdersAsync(take, eventKey, cancellationToken);

        // The model reads the facts without the SAS link (the card shows the postcard); the card gets everything.
        var forModel = found.Select(o => o.Room is null ? o : o with { Room = o.Room with { PostcardUrl = null, PhotoUrl = null } }).ToList();
        var text = found.Count == 0
            ? "No pizza has been ordered from the stage yet."
            : JsonSerializer.Serialize(forModel, Json) + (found.Any(o => o.Room?.PhotoUrl is not null || o.Room?.PostcardUrl is not null) ? "\nThe card shows the photo of the room with the order on it; do not repeat the link." : "");

        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = text }],
            StructuredContent = JsonSerializer.SerializeToElement(new { orders = found }, Json),
            Meta = StageCard.ResultMeta(),
        };
    }

    /// <summary>The stage orders, newest first (the query behind get_stage_orders).</summary>
    public async Task<IReadOnlyList<StageOrderSummary>> GetStageOrdersAsync(
        [Description("How many stage orders to return, newest first (1 to 5). Default 1: the last one.")] int take = 1,
        [Description("Optional show key, e.g. 'frontier-wien-2026-11-10'. Omit to use the show that is on now.")] string? eventKey = null,
        CancellationToken cancellationToken = default)
    {
        var show = string.IsNullOrWhiteSpace(eventKey)
            ? stage?.EventKey is { Length: > 0 } armed && armed != StageTag.RehearsalEvent ? armed : null
            : eventKey.Trim().ToLowerInvariant();

        var found = (await orders.GetByChannelAsync(OrderChannel.Stage, take: 50, cancellationToken: cancellationToken))
            .Where(o => o.Stage is not null && (show is null || o.Stage.EventKey == show))
            .Take(Math.Clamp(take, 1, 5))
            .ToList();

        var result = new List<StageOrderSummary>(found.Count);
        foreach (var order in found)
        {
            result.Add(await SummariseAsync(order, cancellationToken));
        }

        return result;
    }

    private async Task<StageOrderSummary> SummariseAsync(Order order, CancellationToken cancellationToken)
    {
        var tag = order.Stage!;
        var t = tag.Timeline;
        double? After(DateTimeOffset? at) => at is { } x ? Math.Round((x - tag.ReceivedAt).TotalSeconds, 1) : null;

        StageRoomSummary? room = null;
        if (media is not null)
        {
            // the order's own photo, or else whatever the show photographed last: there is always a picture if one was taken
            var photo = tag.PhotoId is { } photoId ? await media.GetPhotoAsync(photoId, cancellationToken) : null;
            photo ??= await media.LatestPhotoAsync(tag.EventKey, cancellationToken);
            if (photo is not null)
            {
                var validFor = TimeSpan.FromHours(2);
                var postcard = photo.HasPostcard ? await media.PostcardLinkAsync(photo.PhotoId, validFor, cancellationToken) : null;
                var original = await media.PhotoLinkAsync(photo.PhotoId, validFor, cancellationToken);
                room = new StageRoomSummary(photo.Headcount, photo.Observation, photo.Quote?.Line, postcard?.ToString(), photo.Status.ToString(), original?.ToString());
            }
        }

        return new StageOrderSummary(
            order.Id,
            string.IsNullOrWhiteSpace(order.CustomerName) ? "our guest" : order.CustomerName!,
            order.ItemName,
            order.Amount,
            order.State == OrderState.Delivered ? "On the Vespa, delivered" : order.State.ToString(),
            tag.EventKey,
            tag.Source.ToString(),
            tag.Transcript,
            tag.GiuseppeLine,
            TimeZoneInfo.ConvertTime(tag.ReceivedAt, Vienna).ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            tag.SentenceToVespa is { } total ? Math.Round(total.TotalSeconds, 1) : null,
            new StageStepSeconds(After(order.CreatedAt), After(t.BenchAt), After(t.OvenAt), After(t.BoxedAt), After(t.CourierAt), After(t.DepartedAt)),
            room);
    }
}
