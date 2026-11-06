using Azure.AI.ContentSafety;
using Azure.Core;

namespace PizzaFactory.Stage;

/// <summary>Whether a painted postcard may go on the big screen.</summary>
public sealed record PostcardVerdict(bool Allowed, string? Reason)
{
    public static readonly PostcardVerdict Fine = new(true, null);

    public static PostcardVerdict Blocked(string reason) => new(false, reason);

    /// <summary>Content Safety analyses images up to 4 MB; anything larger cannot be checked and is not shown.</summary>
    public static bool CheckableSize(byte[] image) => image.Length is > 0 and <= ContentSafetyPostcardCheck.MaxBytes;
}

/// <summary>
/// Looks at the painted postcard before the room does. The image model has its own filters;
/// this is the second pair of eyes on the output, the same Content Safety resource that guards the words.
/// </summary>
public interface IPostcardCheck
{
    Task<PostcardVerdict> CheckAsync(byte[] image, CancellationToken cancellationToken = default);
}

/// <summary>Locally, with no Content Safety configured: every postcard passes.</summary>
public sealed class UncheckedPostcards : IPostcardCheck
{
    public Task<PostcardVerdict> CheckAsync(byte[] image, CancellationToken cancellationToken = default) =>
        Task.FromResult(PostcardVerdict.Fine);
}

/// <summary>Azure AI Content Safety image analysis, key-less. Blocks at the configured severity.</summary>
public sealed class ContentSafetyPostcardCheck(Uri endpoint, TokenCredential credential, int severityThreshold = 2) : IPostcardCheck
{
    public const int MaxBytes = 4 * 1024 * 1024;

    private readonly ContentSafetyClient _client = new(endpoint, credential);

    public async Task<PostcardVerdict> CheckAsync(byte[] image, CancellationToken cancellationToken = default)
    {
        if (!PostcardVerdict.CheckableSize(image))
        {
            return PostcardVerdict.Blocked($"postcard of {image.Length} bytes is beyond what Content Safety can check");
        }

        var result = await _client.AnalyzeImageAsync(new AnalyzeImageOptions(new ContentSafetyImageData(BinaryData.FromBytes(image))), cancellationToken);
        var worst = result.Value.CategoriesAnalysis.MaxBy(c => c.Severity ?? 0);
        return worst is not null && (worst.Severity ?? 0) >= severityThreshold
            ? PostcardVerdict.Blocked($"{worst.Category} severity {worst.Severity}")
            : PostcardVerdict.Fine;
    }
}
