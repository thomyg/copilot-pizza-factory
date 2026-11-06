using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Channels;
using Azure.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PizzaFactory.Domain.Recipes;
using PizzaFactory.Trattoria;

namespace PizzaFactory.Stage;

/// <summary>Feeding the whole room, the way the house would really do it.</summary>
public static class Catering
{
    /// <summary>Boxes a Vespa carries per trip.</summary>
    public const int BoxesPerVespa = 8;

    /// <summary>The real oven: eight at a time, ninety seconds each, as the disciplinare demands.</summary>
    public const int OvenSlots = 8;
    public const double SecondsPerBake = 90;

    public static CateringQuote For(int headcount)
    {
        var heads = Math.Clamp(headcount, 1, 2000);
        var pizzas = heads;   // an Italian lunch: a whole pizza each
        var trips = (int)Math.Ceiling(pizzas / (double)BoxesPerVespa);
        var minutes = (int)Math.Ceiling(Math.Ceiling(pizzas / (double)OvenSlots) * SecondsPerBake / 60);
        var average = RecipeCatalog.Menu.Average(PriceList.Of);
        var price = Math.Round(pizzas * average, 0);
        var de = System.Globalization.CultureInfo.GetCultureInfo("de-DE");   // 10.115 €, not 10 115 €
        var line = string.Create(de, $"Für diesen Saal: {pizzas:N0} Pizzen, {trips} Vespa-Fahrten, {minutes} Minuten Ofenzeit, {price:N0} €. Nonna will vorher unterschreiben.");
        return new CateringQuote(heads, pizzas, trips, minutes, price, line);
    }
}

/// <summary>What Giuseppe sees in the room photo. Counts and mood, never who.</summary>
public sealed record RoomLook(int ApproxHeadcount, string Observation);

public interface IRoomLooker
{
    Task<RoomLook?> LookAsync(byte[] jpeg, CancellationToken cancellationToken = default);
}

public sealed class ModelRoomLooker(IChatClient chat) : IRoomLooker
{
    private const string Instructions = """
        Du bist Giuseppe, Pizzaiolo der Trattoria Giuseppe. Du siehst ein Foto, das ein Moderator von der Bühne
        in den Saal gemacht hat. Schätze nüchtern, wie viele Menschen auf dem Foto zu sehen sind (approxHeadcount, ganze Zahl): zähle Reihen mal Plätze pro Reihe und runde nicht großzügig auf.
        observation: ein freundlicher, kurzer Satz auf Deutsch über den Saal als Ganzes (Stimmung, Licht, Hunger),
        höchstens 110 Zeichen, mit einem Augenzwinkern. Beschreibe niemals einzelne Personen, ihr Aussehen,
        Kleidung, Alter oder Geschlecht, und versuche nie, jemanden zu erkennen. Nur JSON.
        """;

    public async Task<RoomLook?> LookAsync(byte[] jpeg, CancellationToken cancellationToken = default)
    {
        var response = await chat.GetResponseAsync<RoomLook>(
            [
                new ChatMessage(ChatRole.System, Instructions),
                new ChatMessage(ChatRole.User, [new TextContent("Das Foto vom Saal:"), new DataContent(jpeg, "image/jpeg")]),
            ],
            cancellationToken: cancellationToken);
        return response.TryGetResult(out var look) && look is not null
            ? look with { ApproxHeadcount = Math.Clamp(look.ApproxHeadcount, 0, 2000), Observation = StageText.Clean(look.Observation, 140) ?? "Ein voller Saal." }
            : null;
    }
}

public interface IPostcardPainter
{
    Task<byte[]?> PaintAsync(byte[] image, CancellationToken cancellationToken = default);
}

/// <summary>
/// gpt-image-2 sends a pizza Vespa flying over the real room, with a souvenir-postcard title.
/// The prompt keeps every face as it was and keeps the joke on the Vespa, not on the people.
/// </summary>
public sealed class ImageModelPostcardPainter(HttpClient http, TokenCredential credential, StageOptions options) : IPostcardPainter
{
    private static readonly string[] Scope = ["https://cognitiveservices.azure.com/.default"];

    public const string Prompt =
        "Keep this photo of a conference audience photorealistic and recognisable as exactly the same hall and crowd, with " +
        "no face changed or made more detailed. Most important: add a big, clearly visible red vintage Vespa scooter flying " +
        "cheerfully through the air above the audience in the upper middle of the picture, ridden by a smiling pizza courier " +
        "in a red helmet and scarf, a tall stack of pizza boxes marked \"PIZZA\" strapped to the rear rack, with a little " +
        "trail of pizza steam and motion lines. In the top left corner add a small hand-lettered vintage postcard title " +
        "\"Saluti dalla Stadthalle\" in warm red script. Kind, funny, flattering, no other text.";

    private async Task<byte[]?> PaintOnceAsync(byte[] image, CancellationToken cancellationToken)
    {
        var endpoint = options.ImageEndpoint ?? throw new InvalidOperationException("Stage:ImageEndpoint is not set.");
        var token = await credential.GetTokenAsync(new TokenRequestContext(Scope), cancellationToken);

        var picture = new ByteArrayContent(image);
        picture.Headers.ContentType = new MediaTypeHeaderValue(Png.IsPng(image) ? "image/png" : "image/jpeg");
        using var form = new MultipartFormDataContent
        {
            { new StringContent(options.ImageDeployment), "model" },
            { picture, "image[]", Png.IsPng(image) ? "room.png" : "room.jpg" },
            { new StringContent(Prompt), "prompt" },
            { new StringContent("1536x1024"), "size" },
            { new StringContent(options.ImageQuality), "quality" },
            { new StringContent("1"), "n" },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "openai/v1/images/edits")) { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

        using var response = await http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"image HTTP {(int)response.StatusCode}: {body[..Math.Min(body.Length, 300)]}");
        }

        using var doc = JsonDocument.Parse(body);
        var b64 = doc.RootElement.GetProperty("data")[0].GetProperty("b64_json").GetString();
        return b64 is null ? null : Convert.FromBase64String(b64);
    }

    /// <summary>One more go when the first comes back empty or broken (seen once in five spike runs).</summary>
    public async Task<byte[]?> PaintAsync(byte[] image, CancellationToken cancellationToken = default)
    {
        try
        {
            return await PaintOnceAsync(image, cancellationToken) ?? await PaintOnceAsync(image, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return await PaintOnceAsync(image, cancellationToken);
        }
    }
}

/// <summary>Room photos waiting to be looked at and painted. The upload returns at once; this does the slow part.</summary>
public sealed class PhotoQueue
{
    private readonly Channel<string> _ids = Channel.CreateBounded<string>(new BoundedChannelOptions(16) { FullMode = BoundedChannelFullMode.DropOldest });

    public void Enqueue(string photoId) => _ids.Writer.TryWrite(photoId);

    public IAsyncEnumerable<string> ReadAllAsync(CancellationToken cancellationToken) => _ids.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>Looks at the room, writes the catering quote, paints the postcard. Each step may fail alone.</summary>
public sealed class RoomPhotoProcessor(IStageMediaStore media, IRoomLooker looker, IPostcardPainter painter, IPostcardCheck check, ILogger<RoomPhotoProcessor> logger)
{
    public async Task ProcessAsync(string photoId, CancellationToken cancellationToken = default)
    {
        var photo = await media.GetPhotoAsync(photoId, cancellationToken);
        var original = await media.GetOriginalAsync(photoId, cancellationToken);
        if (photo is null || original is null)
        {
            return;
        }

        var look = Task.Run(async () =>
        {
            try { return await looker.LookAsync(original, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Giuseppe could not look at photo {Id}", photoId); return null; }
        }, cancellationToken);
        var paint = Task.Run(async () =>
        {
            try { return await painter.PaintAsync(original, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Postcard for photo {Id} not painted", photoId); return null; }
        }, cancellationToken);

        var seen = await look;
        if (seen is not null)
        {
            photo = photo with
            {
                Headcount = seen.ApproxHeadcount,
                Observation = seen.Observation,
                Quote = seen.ApproxHeadcount > 0 ? Catering.For(seen.ApproxHeadcount) : null,
            };
            await media.UpdatePhotoAsync(photo, cancellationToken);
        }

        var card = await paint;
        string? withheld = null;
        if (card is not null)
        {
            withheld = await WithheldAsync(photoId, card, cancellationToken);
            if (withheld is null)
            {
                await media.SavePostcardAsync(photoId, card, cancellationToken);
            }
            else
            {
                card = null;
            }
        }

        photo = photo with
        {
            Status = seen is null && card is null ? PhotoStatus.Failed : PhotoStatus.Ready,
            HasPostcard = card is not null,
            Problem = withheld ?? (seen is null && card is null ? "neither the look nor the postcard worked" : null),
        };
        await media.UpdatePhotoAsync(photo, cancellationToken);
        logger.LogInformation("Room photo {Id}: {Heads} heads, postcard {Card}", photoId, photo.Headcount, photo.HasPostcard);
    }

    /// <summary>Why the postcard stays off the screen, or null when it may go up. A check that cannot answer withholds it.</summary>
    private async Task<string?> WithheldAsync(string photoId, byte[] card, CancellationToken cancellationToken)
    {
        try
        {
            var verdict = await check.CheckAsync(card, cancellationToken);
            if (!verdict.Allowed)
            {
                logger.LogWarning("Postcard for photo {Id} withheld by moderation: {Reason}", photoId, verdict.Reason);
                return $"postcard withheld: {verdict.Reason}";
            }

            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Postcard for photo {Id} could not be checked; not shown", photoId);
            return "postcard withheld: moderation unavailable";
        }
    }
}

public sealed class PhotoWorker(PhotoQueue queue, RoomPhotoProcessor processor, ILogger<PhotoWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var id in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                cts.CancelAfter(TimeSpan.FromMinutes(4));
                await processor.ProcessAsync(id, cts.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Room photo {Id} failed", id);
            }
        }
    }
}
