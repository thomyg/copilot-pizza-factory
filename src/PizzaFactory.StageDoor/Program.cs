using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using PizzaFactory.Infrastructure;
using PizzaFactory.Safety;
using PizzaFactory.Stage;

// The stage door: the presenter's phone posts an audience member's order (audio) or a photo of
// the room; the order lands on the factory floor as a Stage order and the stage hears of it.
// In Azure this runs as a Functions custom handler on Flex Consumption: the Functions host
// checks the per-device function key (x-functions-key) before a request ever gets here.

var builder = WebApplication.CreateBuilder(args);
// endpoints and tenant for a local run live outside the (public) repo: appsettings.Development.Local.json
builder.Configuration.AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.Local.json", optional: true, reloadOnChange: false);
builder.AddServiceDefaults();

// Same port dance as the MCP server: on Azure the Functions host forwards to host.json's port.
var customHandlerPort = Environment.GetEnvironmentVariable("FUNCTIONS_CUSTOMHANDLER_PORT");
if (string.IsNullOrEmpty(customHandlerPort) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME")))
{
    customHandlerPort = "8080";
}

if (!string.IsNullOrEmpty(customHandlerPort))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{customHandlerPort}");
}

builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 12 * 1024 * 1024);
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = 12 * 1024 * 1024);

if (!string.IsNullOrWhiteSpace(builder.Configuration["Cosmos:Endpoint"]))
{
    builder.Services.AddCosmosPizzaFactoryStore(builder.Configuration);
}
else
{
    builder.Services.AddInMemoryPizzaFactoryStore();
}

if (!string.IsNullOrWhiteSpace(builder.Configuration["ContentSafety:Endpoint"]))
{
    builder.Services.AddAzureContentSafetyGuard(builder.Configuration);
}
else
{
    builder.Services.AddHeuristicContentGuard();
}

builder.Services.AddStageIntake(builder.Configuration);

// The image model takes 35-60 s; the service defaults' 30 s resilience pipeline would cut every
// postcard off (and retry it). The painter keeps its own 3-minute timeout and one retry.
#pragma warning disable EXTEXP0001 // evaluation API; the alternative is no postcard at all
builder.Services.AddHttpClient(nameof(ImageModelPostcardPainter)).RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

var stage = builder.Configuration.GetSection(StageOptions.SectionName).Get<StageOptions>() ?? new StageOptions();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("intake", _ => RateLimitPartition.GetFixedWindowLimiter("door",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = stage.MaxIntakesPerHour, Window = TimeSpan.FromHours(1) }));
});

var app = builder.Build();
app.MapDefaultEndpoints();
app.UseRateLimiter();

var api = app.MapGroup("/api/stage");

api.MapPost("/voice", async (HttpRequest request, StageIntake intake, ILogger<Program> log, CancellationToken cancellationToken) =>
{
    try
    {
        var audio = await ReadBodyAsync(request, stage.MaxAudioBytes + 1, cancellationToken);
        var receipt = await intake.AcceptVoiceAsync(audio, request.Headers["X-Idempotency-Key"], request.Headers["X-Stage-Event"], cancellationToken);
        return Results.Ok(receipt);
    }
    catch (IntakeRejected rejected)
    {
        return Results.Json(new { say = rejected.Message, understood = false }, statusCode: rejected.Status);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        log.LogError(ex, "Stage voice intake failed");
        return Results.Json(new { say = "Giuseppe hört gerade nichts. Ich tippe es ein.", understood = false }, statusCode: StatusCodes.Status502BadGateway);
    }
}).RequireRateLimiting("intake");

api.MapPost("/photo", async (HttpRequest request, StageIntake intake, PhotoQueue queue, ILogger<Program> log, CancellationToken cancellationToken) =>
{
    try
    {
        var image = await ReadBodyAsync(request, stage.MaxPhotoBytes + 1, cancellationToken);
        var photo = await intake.AcceptPhotoAsync(image, request.Headers["X-Stage-Event"], cancellationToken);
        queue.Enqueue(photo.PhotoId);
        return Results.Ok(new { say = "Grazie!", photoId = photo.PhotoId, eventKey = photo.EventKey });
    }
    catch (IntakeRejected rejected)
    {
        return Results.Json(new { say = rejected.Message }, statusCode: rejected.Status);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        log.LogError(ex, "Stage photo intake failed");
        return Results.Json(new { say = "Das Foto ist nicht angekommen." }, statusCode: StatusCodes.Status502BadGateway);
    }
}).RequireRateLimiting("intake");

api.MapGet("/photos/{id}", async (string id, IStageMediaStore media, CancellationToken cancellationToken) =>
    await media.GetPhotoAsync(id, cancellationToken) is { } photo ? Results.Ok(photo) : Results.NotFound());

api.MapGet("/photos/{id}/postcard", async (string id, IStageMediaStore media, CancellationToken cancellationToken) =>
    await media.GetPostcardAsync(id, cancellationToken) is { } png ? Results.File(png, "image/png") : Results.NotFound());

api.MapGet("/health", () => Results.Ok(new
{
    ok = true,
    eventKey = stage.EventKey,
    speech = stage.SpeechEndpoint is not null,
    model = stage.ChatEndpoint is not null,
    images = stage.ImageEndpoint is not null,
    media = stage.MediaAccount is not null,
    store = string.IsNullOrWhiteSpace(app.Configuration["Cosmos:Endpoint"]) ? "memory" : "cosmos",
    signal = !string.IsNullOrWhiteSpace(app.Configuration["Floor:SignalUrl"]),
}));

app.Run();

// The body, raw (the Shortcut posts the file itself) or as the first file of a form.
static async Task<byte[]> ReadBodyAsync(HttpRequest request, int limit, CancellationToken cancellationToken)
{
    Stream source = request.Body;
    // only a multipart form is a form; curl and the Shortcut's "File" body come raw, whatever they call themselves
    if (request.ContentType?.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase) == true)
    {
        var form = await request.ReadFormAsync(cancellationToken);
        source = form.Files.FirstOrDefault()?.OpenReadStream() ?? throw new IntakeRejected(400, "Keine Datei angekommen.");
    }

    using var buffer = new MemoryStream();
    var chunk = new byte[81920];
    int read;
    while ((read = await source.ReadAsync(chunk, cancellationToken)) > 0)
    {
        buffer.Write(chunk, 0, read);
        if (buffer.Length > limit)
        {
            throw new IntakeRejected(413, "Die Datei ist zu groß.");
        }
    }

    return buffer.ToArray();
}

public partial class Program;
