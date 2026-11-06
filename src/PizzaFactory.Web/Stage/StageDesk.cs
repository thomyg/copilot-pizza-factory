using System.Net.Http.Json;
using PizzaFactory.Domain;
using PizzaFactory.Domain.Abstractions;
using PizzaFactory.Domain.Entities;
using PizzaFactory.Domain.Floor;
using PizzaFactory.Domain.Recipes;
using PizzaFactory.Stage;
using PizzaFactory.Trattoria;
using PizzaFactory.Web.Floor;

namespace PizzaFactory.Web.Stage;

/// <summary>Where the stage door and the MCP server answer, for the Engine Room's health lights.</summary>
public sealed class StageHealthOptions
{
    public const string SectionName = "StageHealth";

    /// <summary>e.g. https://func-stage-copilotpizzafactory.azurewebsites.net/api/stage/health</summary>
    public Uri? DoorUrl { get; set; }

    /// <summary>e.g. https://func-mcp-copilotpizzafactory.azurewebsites.net/health</summary>
    public Uri? McpUrl { get; set; }
}

public sealed record StageLight(string Name, bool Ok, string Detail);

/// <summary>
/// The Engine Room's end of the showtime lane: a typed stage order when the phone or the network
/// gives up (the stage choreography is the same, the room does not notice), a replay of the last
/// one, and a broom for rehearsal leftovers. Never touches the show's own orders.
/// </summary>
public sealed class StageDesk(
    IOrderRepository orders,
    ShowtimeConductor showtime,
    FloorSignalLedger heard,
    StageNames names,
    IStageMediaStore media,
    StageOptions stage,
    StageHealthOptions health,
    IHttpClientFactory http,
    TimeProvider clock)
{
    public string EventKey => stage.EventKey;

    public async Task<(Order? Order, string? Error)> PlaceAsync(string? guest, string pizza, int amount = 1, string? transcript = null, CancellationToken cancellationToken = default)
    {
        if (RecipeCatalog.FindPizza(pizza) is not { } recipe)
        {
            return (null, $"'{pizza}' is not on the menu.");
        }

        var name = string.IsNullOrWhiteSpace(guest) ? GuestNames.Fallback : await names.ForStageAsync(guest, cancellationToken);
        var photo = await media.LatestPhotoAsync(stage.EventKey, cancellationToken);
        var now = clock.GetUtcNow();
        var tag = new StageTag(stage.EventKey, Guid.NewGuid().ToString("n"), StageSource.EngineRoom, now, transcript, null, photo?.PhotoId);
        var order = Order.CreateForStage(recipe.Name, Math.Clamp(amount, 1, showtime.Options.MaxAmount), name, tag, clock);

        // announce it like the stage door would: through the stage channel, with the name for the big screen
        heard.FirstTime(order.Id, FloorChannel.Stage, name);
        using (FloorChannelScope.Enter(FloorChannel.Stage))
        {
            order = await orders.AddAsync(order, cancellationToken);
        }

        showtime.Watch(order, name, now);
        return (order, null);
    }

    /// <summary>The last stage order once more, for a second camera angle or a late room.</summary>
    public async Task<(Order? Order, string? Error)> ReplayLastAsync(CancellationToken cancellationToken = default)
    {
        var last = showtime.Last?.Order
            ?? (await orders.GetByChannelAsync(OrderChannel.Stage, take: 1, cancellationToken: cancellationToken)).FirstOrDefault();
        return last is null
            ? (null, "No stage order to replay yet.")
            : await PlaceAsync(last.CustomerName, last.ItemName, last.Amount, last.Stage?.Transcript, cancellationToken);
    }

    /// <summary>Closes rehearsal stage orders still on the lane. The show's orders are never touched.</summary>
    public async Task<int> ClearRehearsalAsync(CancellationToken cancellationToken = default)
    {
        var cleared = 0;
        foreach (var order in await orders.GetByChannelAsync(OrderChannel.Stage, activeOnly: true, take: 100, cancellationToken: cancellationToken))
        {
            if (order.Stage?.EventKey == StageTag.RehearsalEvent)
            {
                await orders.UpdateAsync(order.MarkDelivered(), cancellationToken);
                cleared++;
            }
        }

        return cleared;
    }

    public async Task<IReadOnlyList<StageLight>> LightsAsync(CancellationToken cancellationToken = default)
    {
        var lights = new List<StageLight>
        {
            new("Show", stage.EventKey != StageTag.RehearsalEvent, stage.EventKey),
            new("Showtime lane", true, $"{showtime.Options.Total.TotalSeconds:0} s order to Vespa · {showtime.Active.Count} on the lane"),
        };
        lights.Add(await PingAsync("Stage door", health.DoorUrl, cancellationToken));
        lights.Add(await PingAsync("MCP server", health.McpUrl, cancellationToken));
        var photo = await media.LatestPhotoAsync(stage.EventKey, cancellationToken);
        lights.Add(new("Room photo", photo is { Status: PhotoStatus.Ready },
            photo is null ? "none yet" : $"{photo.Status} · {photo.Headcount?.ToString() ?? "?"} heads · postcard {(photo.HasPostcard ? "yes" : "no")}"));
        return lights;
    }

    private async Task<StageLight> PingAsync(string name, Uri? url, CancellationToken cancellationToken)
    {
        if (url is null)
        {
            return new(name, false, "not configured");
        }

        var started = clock.GetTimestamp();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(8));
            using var response = await http.CreateClient(nameof(StageDesk)).GetAsync(url, cts.Token);
            var ms = clock.GetElapsedTime(started).TotalMilliseconds;
            // an answer is what we want to know: 401 from Easy Auth means the host is up and warm
            var up = (int)response.StatusCode is < 500 and not 404;
            return new(name, up, $"{(int)response.StatusCode} in {ms:0} ms{(ms > 2500 ? " (cold?)" : "")}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new(name, false, ex is OperationCanceledException ? "no answer in 8 s" : ex.GetType().Name);
        }
    }
}

public static class StageApi
{
    public static IServiceCollection AddStageDesk(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddStageMedia(configuration);
        services.AddSingleton(configuration.GetSection(StageHealthOptions.SectionName).Get<StageHealthOptions>() ?? new StageHealthOptions());
        services.AddHttpClient(nameof(StageDesk));
        services.AddSingleton<StageDesk>();
        return services;
    }

    public sealed record ManualOrder(string? Guest, string Pizza, int Amount = 1);

    public static void MapStageApi(this WebApplication app)
    {
        var group = app.MapGroup("/api/stage");

        // the fallback from a laptop terminal: curl -X POST …/api/stage/orders -d '{"guest":"Maria","pizza":"Diavolo"}'
        group.MapPost("/orders", async (ManualOrder body, StageDesk desk, CancellationToken cancellationToken) =>
        {
            var (order, error) = await desk.PlaceAsync(body.Guest, body.Pizza, body.Amount, null, cancellationToken);
            return order is null ? Results.BadRequest(new { error }) : Results.Accepted(value: new { order.Id, order.ItemName, order.CustomerName });
        });

        group.MapGet("/status", async (StageDesk desk, ShowtimeConductor showtime, CancellationToken cancellationToken) => Results.Ok(new
        {
            eventKey = desk.EventKey,
            lights = await desk.LightsAsync(cancellationToken),
            active = showtime.Active.Select(r => new { r.Order.Id, r.Guest, r.Order.ItemName, State = r.Order.State.ToString() }),
            last = showtime.Last is { } l ? new { l.Order.Id, l.Guest, l.Order.ItemName, Seconds = l.Order.Stage?.SentenceToVespa?.TotalSeconds } : null,
        }));

        // what the finale says under the postcard: the quote for the whole room, never who is in it
        group.MapGet("/photos/{id}", async (string id, IStageMediaStore media, CancellationToken cancellationToken) =>
            await media.GetPhotoAsync(id, cancellationToken) is { } photo
                ? Results.Ok(new { status = photo.Status.ToString(), photo.HasPostcard, quote = photo.Quote?.Line, photo.Headcount })
                : Results.NotFound());

        group.MapGet("/photos/{id}/postcard", async (string id, IStageMediaStore media, CancellationToken cancellationToken) =>
            await media.GetPostcardAsync(id, cancellationToken) is { } png
                ? Results.File(png, "image/png")
                : Results.NotFound());
    }
}
