namespace PizzaFactory.Domain.Entities;

/// <summary>How a stage order reached the house.</summary>
public enum StageSource
{
    /// <summary>The presenter's phone: audio, transcribed and read by Giuseppe.</summary>
    Voice,

    /// <summary>The stage PWA on the presenter's phone.</summary>
    Pwa,

    /// <summary>Typed into the Engine Room — the fallback when the network or the phone gives up.</summary>
    EngineRoom,
}

/// <summary>
/// The mark that makes an order a stage order and lets Copilot find "the last demo pizza":
/// which show it belongs to, what was said, and when each step happened.
/// </summary>
/// <param name="EventKey">The show, e.g. "frontier-wien-2026-11-10", or "rehearsal".</param>
/// <param name="RunId">One per intake; also the idempotency handle and the media folder name.</param>
/// <param name="ReceivedAt">When the audio (or the typed order) arrived — the stopwatch starts here.</param>
/// <param name="Transcript">The sentence as heard, trimmed. Null for typed orders.</param>
/// <param name="GiuseppeLine">One warm sentence Giuseppe said about the order, for the banner.</param>
/// <param name="PhotoId">The room photo of the show this order is linked to, if one was sent.</param>
public sealed record StageTag(
    string EventKey,
    string RunId,
    StageSource Source,
    DateTimeOffset ReceivedAt,
    string? Transcript = null,
    string? GiuseppeLine = null,
    string? PhotoId = null)
{
    public const string RehearsalEvent = "rehearsal";
    public const int MaxTranscriptLength = 400;

    public StageTimeline Timeline { get; init; } = new();

    /// <summary>From the sentence to the courier riding off with the box, once he has.</summary>
    public TimeSpan? SentenceToVespa => Timeline.CourierAt is { } gone ? gone - ReceivedAt : null;
}

/// <summary>When the stage pizza reached each step. Ordered is the order's CreatedAt.</summary>
public sealed record StageTimeline(
    DateTimeOffset? BenchAt = null,
    DateTimeOffset? OvenAt = null,
    DateTimeOffset? BoxedAt = null,
    DateTimeOffset? CourierAt = null,
    DateTimeOffset? DepartedAt = null);
