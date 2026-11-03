using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Azure.Core;
using Microsoft.Extensions.Logging;
using PizzaFactory.Domain.Abstractions;
using PizzaFactory.Domain.Entities;
using PizzaFactory.Domain.Floor;
using PizzaFactory.Safety;

namespace PizzaFactory.Stage;

/// <summary>Where the stage listens (the web app's floor signal) and how to prove who is calling.</summary>
public sealed class StageSignalOptions
{
    public const string SectionName = "Floor";

    public Uri? SignalUrl { get; set; }

    public string? SignalScope { get; set; }
}

/// <summary>Tells the stage what the intake is doing. Best effort, short fuse: the stage must never cost an order.</summary>
public interface IStageSignals
{
    Task SendAsync(FloorSignal signal, CancellationToken cancellationToken = default);
}

public sealed class NullStageSignals : IStageSignals
{
    public Task SendAsync(FloorSignal signal, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class HttpStageSignals(HttpClient http, StageSignalOptions options, ILogger<HttpStageSignals> logger, TokenCredential? credential = null) : IStageSignals
{
    public async Task SendAsync(FloorSignal signal, CancellationToken cancellationToken = default)
    {
        if (options.SignalUrl is null)
        {
            return;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.SignalUrl) { Content = JsonContent.Create(signal) };
            if (!string.IsNullOrWhiteSpace(options.SignalScope) && credential is not null)
            {
                var token = await credential.GetTokenAsync(new TokenRequestContext([options.SignalScope]), cancellationToken);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            using var response = await http.SendAsync(request, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Stage signal {Kind} answered {Status}", signal.Kind, (int)response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Stage signal {Kind} failed; the stage will find the order on its next read", signal.Kind);
        }
    }
}

/// <summary>Why an intake did not get as far as an order.</summary>
public sealed class IntakeRejected(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>
/// The stage door: audio in, an order on the floor out. Steps, each timed:
/// cue the stage → keep the audio → hear it → let the bouncer read it → read the order →
/// bake (a Stage order with its tag) → tell the stage → answer the phone in one spoken sentence.
/// A repeated call with the same idempotency key returns the first answer and bakes nothing.
/// </summary>
public sealed class StageIntake(
    IStageTranscriber transcriber,
    IStageOrderReader reader,
    IContentGuard guard,
    IOrderRepository orders,
    IStageMediaStore media,
    IStageSignals signals,
    StageOptions options,
    TimeProvider clock,
    ILogger<StageIntake> logger)
{
    public static string RunIdFor(string? idempotencyKey) =>
        string.IsNullOrWhiteSpace(idempotencyKey)
            ? Guid.NewGuid().ToString("n")
            : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey.Trim())))[..24];

    public async Task<IntakeReceipt> AcceptVoiceAsync(byte[] audio, string? idempotencyKey, string? eventKey, CancellationToken cancellationToken = default)
    {
        var extension = AudioKind(audio);
        if (audio.Length < 1024 || extension is null)
        {
            throw new IntakeRejected(415, "Das ist keine Audioaufnahme (m4a, wav, mp3).");
        }

        if (audio.Length > options.MaxAudioBytes)
        {
            throw new IntakeRejected(413, "Die Aufnahme ist zu groß.");
        }

        var runId = RunIdFor(idempotencyKey);
        if (await media.GetReceiptAsync(runId, cancellationToken) is { } earlier)
        {
            return earlier;   // a retry: same answer, nothing baked twice
        }

        var show = EventOf(eventKey);
        var received = clock.GetUtcNow();
        var watch = Stopwatch.StartNew();

        // the room sees it coming before Giuseppe has heard a word
        var cue = signals.SendAsync(new FloorSignal(FloorEventKinds.StageIncoming, runId, "", 1, null, "stage", show, runId), cancellationToken);
        var keep = KeepAsync(show, runId, audio, extension, cancellationToken);

        var heard = await transcriber.TranscribeAsync(audio, cancellationToken);
        var tHeard = watch.ElapsedMilliseconds;
        var sentence = heard.Text.Length > StageTag.MaxTranscriptLength ? heard.Text[..StageTag.MaxTranscriptLength] : heard.Text;

        var verdict = string.IsNullOrWhiteSpace(sentence) ? GuardResult.Allow() : await guard.InspectAsync(sentence, cancellationToken);
        var read = verdict.Allowed
            ? await reader.ReadAsync(sentence, cancellationToken)
            : HeuristicOrderReader.Read(sentence) with { GuestFirstName = null, GiuseppeLine = null };
        var tRead = watch.ElapsedMilliseconds;

        IntakeReceipt receipt;
        if (read.Pizza is null)
        {
            await signals.SendAsync(new FloorSignal(FloorEventKinds.StageMissed, runId, "", 1, null, "stage", show, runId), cancellationToken);
            receipt = new IntakeReceipt(runId, "Giuseppe hat keine Pizza gehört. Bitte nochmal.", null, null, null, sentence, false);
        }
        else
        {
            var guest = !verdict.Allowed ? GuestNames.Mystery : GuestNames.Clean(read.GuestFirstName) ?? GuestNames.Fallback;
            var line = verdict.Allowed ? read.GiuseppeLine : "Giuseppe hat nicht alles verstanden, aber eine Pizza gibt es trotzdem.";
            var photo = await media.LatestPhotoAsync(show, cancellationToken);
            var tag = new StageTag(show, runId, StageSource.Voice, received, sentence, line, photo?.PhotoId);
            var order = await orders.AddAsync(Order.CreateForStage(read.Pizza, Math.Clamp(read.Amount, 1, 3), guest, tag, clock), cancellationToken);

            await signals.SendAsync(new FloorSignal(FloorEventKinds.OrderPlaced, order.Id, order.ItemName, order.Amount, guest, "stage", show, runId), cancellationToken);
            receipt = new IntakeReceipt(runId, Say(order.Amount, order.ItemName, guest), order.Id, order.ItemName, guest, sentence, true);
        }

        await cue;
        await keep;
        await media.SaveReceiptAsync(receipt, cancellationToken);
        logger.LogInformation(
            "Stage intake {RunId} ({Show}): heard in {Heard} ms, read in {Read} ms, on the floor after {Total} ms — {Pizza} for {Guest}",
            runId, show, tHeard, tRead - tHeard, watch.ElapsedMilliseconds, receipt.Pizza ?? "nothing", receipt.Guest ?? "-");
        return receipt;
    }

    /// <summary>The room photo: kept without its metadata, then looked at and painted in the background.</summary>
    public async Task<RoomPhoto> AcceptPhotoAsync(byte[] image, string? eventKey, CancellationToken cancellationToken = default)
    {
        if (image.Length > options.MaxPhotoBytes)
        {
            throw new IntakeRejected(413, "Das Foto ist zu groß.");
        }

        if (!Jpeg.IsJpeg(image) && !Png.IsPng(image))
        {
            throw new IntakeRejected(415, "Bitte als JPEG oder PNG schicken.");
        }

        var photo = new RoomPhoto(Guid.NewGuid().ToString("n"), EventOf(eventKey), clock.GetUtcNow(), PhotoStatus.Processing);
        await media.SavePhotoAsync(photo, Jpeg.IsJpeg(image) ? Jpeg.StripMetadata(image) : image, cancellationToken);
        return photo;
    }

    private string EventOf(string? eventKey)
    {
        var key = new string([.. (eventKey ?? "").Trim().ToLowerInvariant().Where(c => char.IsAsciiLetterOrDigit(c) || c == '-').Take(60)]);
        return key.Length > 0 ? key : options.EventKey;
    }

    private async Task KeepAsync(string show, string runId, byte[] audio, string extension, CancellationToken cancellationToken)
    {
        try
        {
            await media.SaveAudioAsync(show, runId, audio, extension, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Stage audio {RunId} not kept; the order goes on", runId);
        }
    }

    /// <summary>What Siri says back on stage. Short: the room is listening.</summary>
    public static string Say(int amount, string pizza, string guest) =>
        $"Angekommen: {(amount == 1 ? "eine" : amount == 2 ? "zwei" : "drei")} {pizza} für {(guest == GuestNames.Fallback ? "unseren Gast" : guest == GuestNames.Mystery ? "einen geheimnisvollen Gast" : guest)}. Giuseppe heizt schon ein.";

    /// <summary>m4a, wav or mp3 from the first bytes; null for anything else.</summary>
    public static string? AudioKind(byte[] audio)
    {
        if (audio.Length >= 12 && Encoding.Latin1.GetString(audio, 4, 4) == "ftyp")
        {
            return "m4a";
        }

        if (audio.Length >= 12 && Encoding.Latin1.GetString(audio, 0, 4) == "RIFF" && Encoding.Latin1.GetString(audio, 8, 4) == "WAVE")
        {
            return "wav";
        }

        if (audio.Length >= 3 && (Encoding.Latin1.GetString(audio, 0, 3) == "ID3" || (audio[0] == 0xff && (audio[1] & 0xe0) == 0xe0)))
        {
            return "mp3";
        }

        return null;
    }
}

public static class Png
{
    public static bool IsPng(byte[] b) => b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47;
}

/// <summary>Just enough JPEG to drop what a phone writes about where and when: EXIF, XMP, comments.</summary>
public static class Jpeg
{
    public static bool IsJpeg(byte[] b) => b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8;

    /// <summary>Removes APP1..APP15 and COM segments (EXIF/GPS/XMP live there); keeps APP0 (JFIF) and the image.</summary>
    public static byte[] StripMetadata(byte[] jpeg)
    {
        if (!IsJpeg(jpeg))
        {
            return jpeg;
        }

        using var output = new MemoryStream(jpeg.Length);
        output.Write(jpeg, 0, 2);
        var i = 2;
        while (i + 4 <= jpeg.Length && jpeg[i] == 0xFF)
        {
            var marker = jpeg[i + 1];
            if (marker == 0xDA)
            {
                break;   // start of scan: the rest is image data
            }

            var length = (jpeg[i + 2] << 8) | jpeg[i + 3];
            if (length < 2 || i + 2 + length > jpeg.Length)
            {
                return jpeg;   // not a JPEG we understand: keep it as it came
            }

            var drop = marker is >= 0xE1 and <= 0xEF or 0xFE;
            if (!drop)
            {
                output.Write(jpeg, i, 2 + length);
            }

            i += 2 + length;
        }

        output.Write(jpeg, i, jpeg.Length - i);
        return output.ToArray();
    }
}
