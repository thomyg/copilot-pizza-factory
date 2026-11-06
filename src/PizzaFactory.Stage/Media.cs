using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;

namespace PizzaFactory.Stage;

public enum PhotoStatus
{
    Processing,
    Ready,
    Failed,
}

/// <summary>Giuseppe's offer for feeding the whole room in the photo. Real prices, real oven, nothing placed.</summary>
public sealed record CateringQuote(int Headcount, int Pizzas, int VespaTrips, int OvenMinutes, decimal PriceEur, string Line);

/// <summary>
/// A photo of the room, taken at the start of the slot. Processed in the background; the next
/// stage order of the show picks it up and the stage reveals it when the Vespa leaves.
/// </summary>
public sealed record RoomPhoto(
    string PhotoId,
    string EventKey,
    DateTimeOffset ReceivedAt,
    PhotoStatus Status,
    int? Headcount = null,
    string? Observation = null,
    CateringQuote? Quote = null,
    bool HasPostcard = false,
    string? Problem = null);

/// <summary>What one intake answered, kept so a retry with the same key gets the same answer and bakes nothing twice.</summary>
public sealed record IntakeReceipt(string RunId, string Say, string? OrderId, string? Pizza, string? Guest, string? Transcript, bool Understood);

/// <summary>Where the stage keeps audio, photos, postcards and receipts. Blob in Azure, memory locally.</summary>
public interface IStageMediaStore
{
    Task SaveAudioAsync(string eventKey, string runId, byte[] audio, string extension, CancellationToken cancellationToken = default);

    Task SavePhotoAsync(RoomPhoto photo, byte[] jpeg, CancellationToken cancellationToken = default);

    Task UpdatePhotoAsync(RoomPhoto photo, CancellationToken cancellationToken = default);

    Task SavePostcardAsync(string photoId, byte[] png, CancellationToken cancellationToken = default);

    Task<RoomPhoto?> GetPhotoAsync(string photoId, CancellationToken cancellationToken = default);

    Task<byte[]?> GetOriginalAsync(string photoId, CancellationToken cancellationToken = default);

    Task<byte[]?> GetPostcardAsync(string photoId, CancellationToken cancellationToken = default);

    /// <summary>The newest room photo of a show, or null.</summary>
    Task<RoomPhoto?> LatestPhotoAsync(string eventKey, CancellationToken cancellationToken = default);

    /// <summary>A short-lived read link to the postcard (for Copilot, which cannot sign in to our blob).</summary>
    Task<Uri?> PostcardLinkAsync(string photoId, TimeSpan validFor, CancellationToken cancellationToken = default);

    /// <summary>A short-lived read link to the room photo itself (EXIF already stripped), shown until the postcard is painted.</summary>
    Task<Uri?> PhotoLinkAsync(string photoId, TimeSpan validFor, CancellationToken cancellationToken = default);

    Task<IntakeReceipt?> GetReceiptAsync(string runId, CancellationToken cancellationToken = default);

    Task SaveReceiptAsync(IntakeReceipt receipt, CancellationToken cancellationToken = default);
}

internal static class StageJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };
}

/// <summary>Local runs and tests: nothing leaves the process.</summary>
public sealed class InMemoryStageMediaStore : IStageMediaStore
{
    private readonly ConcurrentDictionary<string, byte[]> _blobs = new();
    private readonly ConcurrentDictionary<string, RoomPhoto> _photos = new();
    private readonly ConcurrentDictionary<string, IntakeReceipt> _receipts = new();

    public Task SaveAudioAsync(string eventKey, string runId, byte[] audio, string extension, CancellationToken cancellationToken = default)
    {
        _blobs[$"audio/{eventKey}/{runId}.{extension}"] = audio;
        return Task.CompletedTask;
    }

    public Task SavePhotoAsync(RoomPhoto photo, byte[] jpeg, CancellationToken cancellationToken = default)
    {
        _blobs[$"photos/{photo.PhotoId}/original.jpg"] = jpeg;
        _photos[photo.PhotoId] = photo;
        return Task.CompletedTask;
    }

    public Task UpdatePhotoAsync(RoomPhoto photo, CancellationToken cancellationToken = default)
    {
        _photos[photo.PhotoId] = photo;
        return Task.CompletedTask;
    }

    public Task SavePostcardAsync(string photoId, byte[] png, CancellationToken cancellationToken = default)
    {
        _blobs[$"photos/{photoId}/postcard.png"] = png;
        return Task.CompletedTask;
    }

    public Task<RoomPhoto?> GetPhotoAsync(string photoId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_photos.GetValueOrDefault(photoId));

    public Task<byte[]?> GetOriginalAsync(string photoId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_blobs.GetValueOrDefault($"photos/{photoId}/original.jpg"));

    public Task<byte[]?> GetPostcardAsync(string photoId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_blobs.GetValueOrDefault($"photos/{photoId}/postcard.png"));

    public Task<RoomPhoto?> LatestPhotoAsync(string eventKey, CancellationToken cancellationToken = default) =>
        Task.FromResult(_photos.Values.Where(p => p.EventKey == eventKey).OrderByDescending(p => p.ReceivedAt).FirstOrDefault());

    public Task<Uri?> PostcardLinkAsync(string photoId, TimeSpan validFor, CancellationToken cancellationToken = default) =>
        Task.FromResult<Uri?>(null);

    public Task<Uri?> PhotoLinkAsync(string photoId, TimeSpan validFor, CancellationToken cancellationToken = default) =>
        Task.FromResult<Uri?>(null);

    public Task<IntakeReceipt?> GetReceiptAsync(string runId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_receipts.GetValueOrDefault(runId));

    public Task SaveReceiptAsync(IntakeReceipt receipt, CancellationToken cancellationToken = default)
    {
        _receipts[receipt.RunId] = receipt;
        return Task.CompletedTask;
    }
}

/// <summary>
/// The stage-media container. Layout: audio/&lt;event&gt;/&lt;run&gt;.m4a, photos/&lt;id&gt;/{original.jpg,
/// postcard.png, meta.json}, events/&lt;event&gt;/latest-photo (the id), receipts/&lt;run&gt;.json.
/// A lifecycle rule on the container deletes everything after seven days.
/// </summary>
public sealed class BlobStageMediaStore(BlobServiceClient service, string containerName) : IStageMediaStore
{
    private readonly BlobContainerClient _container = service.GetBlobContainerClient(containerName);

    public Task SaveAudioAsync(string eventKey, string runId, byte[] audio, string extension, CancellationToken cancellationToken = default) =>
        UploadAsync($"audio/{Safe(eventKey)}/{Safe(runId)}.{extension}", audio, extension == "wav" ? "audio/wav" : "audio/mp4", cancellationToken);

    public async Task SavePhotoAsync(RoomPhoto photo, byte[] jpeg, CancellationToken cancellationToken = default)
    {
        await UploadAsync($"photos/{Safe(photo.PhotoId)}/original.jpg", jpeg, "image/jpeg", cancellationToken);
        await UpdatePhotoAsync(photo, cancellationToken);
        await UploadAsync($"events/{Safe(photo.EventKey)}/latest-photo", System.Text.Encoding.UTF8.GetBytes(photo.PhotoId), "text/plain", cancellationToken);
    }

    public Task UpdatePhotoAsync(RoomPhoto photo, CancellationToken cancellationToken = default) =>
        UploadAsync($"photos/{Safe(photo.PhotoId)}/meta.json", JsonSerializer.SerializeToUtf8Bytes(photo, StageJson.Options), "application/json", cancellationToken);

    public Task SavePostcardAsync(string photoId, byte[] png, CancellationToken cancellationToken = default) =>
        UploadAsync($"photos/{Safe(photoId)}/postcard.png", png, "image/png", cancellationToken);

    public async Task<RoomPhoto?> GetPhotoAsync(string photoId, CancellationToken cancellationToken = default) =>
        await DownloadAsync($"photos/{Safe(photoId)}/meta.json", cancellationToken) is { } bytes
            ? JsonSerializer.Deserialize<RoomPhoto>(bytes, StageJson.Options)
            : null;

    public Task<byte[]?> GetOriginalAsync(string photoId, CancellationToken cancellationToken = default) =>
        DownloadAsync($"photos/{Safe(photoId)}/original.jpg", cancellationToken);

    public Task<byte[]?> GetPostcardAsync(string photoId, CancellationToken cancellationToken = default) =>
        DownloadAsync($"photos/{Safe(photoId)}/postcard.png", cancellationToken);

    public async Task<RoomPhoto?> LatestPhotoAsync(string eventKey, CancellationToken cancellationToken = default) =>
        await DownloadAsync($"events/{Safe(eventKey)}/latest-photo", cancellationToken) is { } id
            ? await GetPhotoAsync(System.Text.Encoding.UTF8.GetString(id), cancellationToken)
            : null;

    public Task<Uri?> PostcardLinkAsync(string photoId, TimeSpan validFor, CancellationToken cancellationToken = default) =>
        SignAsync($"photos/{Safe(photoId)}/postcard.png", validFor, cancellationToken);

    public Task<Uri?> PhotoLinkAsync(string photoId, TimeSpan validFor, CancellationToken cancellationToken = default) =>
        SignAsync($"photos/{Safe(photoId)}/original.jpg", validFor, cancellationToken);

    private async Task<Uri?> SignAsync(string blobName, TimeSpan validFor, CancellationToken cancellationToken)
    {
        var blob = _container.GetBlobClient(blobName);
        if (!await blob.ExistsAsync(cancellationToken))
        {
            return null;
        }

        // a user-delegation key: signed by the managed identity, no account key anywhere
        var starts = DateTimeOffset.UtcNow.AddMinutes(-5);
        var expires = DateTimeOffset.UtcNow.Add(validFor);
        var key = await service.GetUserDelegationKeyAsync(starts, expires, cancellationToken);
        var sas = new BlobSasBuilder(BlobSasPermissions.Read, expires)
        {
            BlobContainerName = _container.Name,
            BlobName = blob.Name,
            Resource = "b",
            StartsOn = starts,
        };
        return new BlobUriBuilder(blob.Uri) { Sas = sas.ToSasQueryParameters(key.Value, service.AccountName) }.ToUri();
    }

    public async Task<IntakeReceipt?> GetReceiptAsync(string runId, CancellationToken cancellationToken = default) =>
        await DownloadAsync($"receipts/{Safe(runId)}.json", cancellationToken) is { } bytes
            ? JsonSerializer.Deserialize<IntakeReceipt>(bytes, StageJson.Options)
            : null;

    public Task SaveReceiptAsync(IntakeReceipt receipt, CancellationToken cancellationToken = default) =>
        UploadAsync($"receipts/{Safe(receipt.RunId)}.json", JsonSerializer.SerializeToUtf8Bytes(receipt, StageJson.Options), "application/json", cancellationToken);

    private async Task UploadAsync(string name, byte[] bytes, string contentType, CancellationToken cancellationToken)
    {
        var blob = _container.GetBlobClient(name);
        await blob.UploadAsync(new BinaryData(bytes), new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } }, cancellationToken);
    }

    private async Task<byte[]?> DownloadAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _container.GetBlobClient(name).DownloadContentAsync(cancellationToken);
            return result.Value.Content.ToArray();
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            return null;
        }
    }

    /// <summary>Ids come from our own code, but a path is a path: letters, digits and dashes only.</summary>
    private static string Safe(string part) =>
        new([.. part.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_').Take(80)]);
}
