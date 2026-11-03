namespace PizzaFactory.Stage;

/// <summary>
/// Everything the stage intake needs to know. Bound from the "Stage" section. Every endpoint is
/// key-less: the managed identity (or az login locally) gets a token for each call.
/// </summary>
public sealed class StageOptions
{
    public const string SectionName = "Stage";

    /// <summary>The show orders and photos belong to when the caller does not name one.</summary>
    public string EventKey { get; set; } = Domain.Entities.StageTag.RehearsalEvent;

    /// <summary>Blob endpoint of the stage-media account, e.g. https://stcopilotpizzafactory.blob.core.windows.net. Unset: in memory.</summary>
    public Uri? MediaAccount { get; set; }

    public string MediaContainer { get; set; } = "stage-media";

    /// <summary>AI Services account with a custom subdomain (Speech fast transcription accepts Entra tokens there).</summary>
    public Uri? SpeechEndpoint { get; set; }

    /// <summary>de-DE: the phrase list is ignored for de-AT (fleet test, 2026-10-16).</summary>
    public string SpeechLocale { get; set; } = "de-DE";

    /// <summary>Azure OpenAI endpoint for reading orders and looking at photos.</summary>
    public Uri? ChatEndpoint { get; set; }

    public string ChatDeployment { get; set; } = "gpt-5.2-chat";

    /// <summary>Azure OpenAI endpoint with the image model (the postcard).</summary>
    public Uri? ImageEndpoint { get; set; }

    public string ImageDeployment { get; set; } = "gpt-image-2";

    public string ImageQuality { get; set; } = "medium";

    /// <summary>First names the transcription should expect, on top of the menu.</summary>
    public string[] ExtraPhrases { get; set; } = [];

    /// <summary>The audio the intake accepts: the iPhone records m4a; a minute is plenty for an order.</summary>
    public int MaxAudioBytes { get; set; } = 10 * 1024 * 1024;

    public int MaxPhotoBytes { get; set; } = 10 * 1024 * 1024;

    public int MaxIntakesPerHour { get; set; } = 30;

    /// <summary>The managed identity's client id in Azure; unset locally (az login).</summary>
    public string? ManagedIdentityClientId { get; set; }

    /// <summary>The tenant to take tokens from locally (solviondev), so a wrong az default cannot pick another one.</summary>
    public string? TenantId { get; set; }
}
