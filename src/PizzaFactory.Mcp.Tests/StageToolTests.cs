using PizzaFactory.Domain;
using PizzaFactory.Domain.Entities;
using PizzaFactory.Infrastructure.InMemory;
using PizzaFactory.Mcp.Tools;
using PizzaFactory.Stage;

namespace PizzaFactory.Mcp.Tests;

/// <summary>"Giuseppe, wer hat die letzte Demo-Pizza bestellt?" — the answer comes from the stage mark in the store.</summary>
public sealed class StageToolTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 10, 14, 30, 0, TimeSpan.Zero);

    private static Order Delivered(string guest, string pizza, string show, DateTimeOffset at, string? photo = null)
    {
        var tag = new StageTag(show, Guid.NewGuid().ToString("n"), StageSource.Voice, at, $"Die {guest} hätte gern eine {pizza}", "Subito!", photo)
        {
            Timeline = new StageTimeline(at.AddSeconds(5), at.AddSeconds(15), at.AddSeconds(29), at.AddSeconds(40), at.AddSeconds(47)),
        };
        return (Order.CreateForStage(pizza, 1, guest, tag) with { CreatedAt = at.AddSeconds(2) }).MarkDelivered();
    }

    [Fact]
    public async Task the_last_stage_pizza_comes_with_its_name_its_sentence_and_its_seconds()
    {
        var orders = new InMemoryOrderRepository();
        await orders.AddAsync(Delivered("Anna", "Hawaii", "rehearsal", T0));
        await orders.AddAsync(Delivered("Maria", "Diavolo", "frontier-wien-2026-11-10", T0.AddMinutes(30)));
        await orders.AddAsync(Order.Create("Margherita", 2, OrderChannel.Copilot, "Not a stage order"));

        var last = Assert.Single(await new StageTools(orders, new StageOptions { EventKey = "frontier-wien-2026-11-10" }).GetStageOrdersAsync());

        Assert.Equal("Maria", last.Guest);
        Assert.Equal("Diavolo", last.Pizza);
        Assert.Equal("Die Maria hätte gern eine Diavolo", last.SaidOnStage);
        Assert.Equal(40, last.SecondsSentenceToVespa);
        Assert.Equal(15, last.Steps.Oven);
        Assert.Equal("16:00:00", last.ReceivedAtVienna);
    }

    [Fact]
    public async Task rehearsal_pizzas_stay_out_of_the_show()
    {
        var orders = new InMemoryOrderRepository();
        await orders.AddAsync(Delivered("Anna", "Hawaii", "rehearsal", T0.AddHours(1)));

        Assert.Empty(await new StageTools(orders, new StageOptions { EventKey = "frontier-wien-2026-11-10" }).GetStageOrdersAsync());
        Assert.Single(await new StageTools(orders, new StageOptions()).GetStageOrdersAsync());
        Assert.Single(await new StageTools(orders).GetStageOrdersAsync(eventKey: "rehearsal"));
    }

    [Fact]
    public async Task the_room_photo_brings_its_catering_quote()
    {
        var orders = new InMemoryOrderRepository();
        var media = new InMemoryStageMediaStore();
        var photo = new RoomPhoto("p1", "rehearsal", T0, PhotoStatus.Ready, 250, "Ein hungriger Saal.", Catering.For(250), HasPostcard: false);
        await media.SavePhotoAsync(photo, [0xFF, 0xD8]);
        await orders.AddAsync(Delivered("Lena", "Margherita", "rehearsal", T0, "p1"));

        var last = Assert.Single(await new StageTools(orders, new StageOptions(), media).GetStageOrdersAsync());

        Assert.Equal(250, last.Room!.Headcount);
        Assert.Contains("250 Pizzen", last.Room.CateringQuote);
    }
}

/// <summary>The card always has a picture: the postcard when it is painted, otherwise the room photo itself.</summary>
public sealed class StagePhotoTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 10, 14, 30, 0, TimeSpan.Zero);

    private static Order StageOrder(string show, string? photo) =>
        Order.CreateForStage("Hawaii", 2, "Stefan", new StageTag(show, Guid.NewGuid().ToString("n"), StageSource.Voice, T0, "Zwei Pizza Hawaii bitte. Für Stefan.", "Subito!", photo));

    [Fact]
    public async Task the_room_photo_is_linked_even_before_the_postcard_is_painted()
    {
        var orders = new InMemoryOrderRepository();
        var media = new LinkingMediaStore();
        await media.SavePhotoAsync(new RoomPhoto("p1", "rehearsal", T0, PhotoStatus.Processing), [0xFF, 0xD8]);
        await orders.AddAsync(StageOrder("rehearsal", "p1"));

        var room = Assert.Single(await new StageTools(orders, new StageOptions(), media).GetStageOrdersAsync()).Room!;

        Assert.Equal("https://media.test/p1/original.jpg", room.PhotoUrl);
        Assert.Null(room.PostcardUrl);
    }

    [Fact]
    public async Task an_order_without_its_own_photo_shows_the_latest_photo_of_the_show()
    {
        var orders = new InMemoryOrderRepository();
        var media = new LinkingMediaStore();
        await media.SavePhotoAsync(new RoomPhoto("p9", "rehearsal", T0, PhotoStatus.Ready, 0, HasPostcard: true), [0xFF, 0xD8]);
        await orders.AddAsync(StageOrder("rehearsal", photo: null));

        var room = Assert.Single(await new StageTools(orders, new StageOptions(), media).GetStageOrdersAsync()).Room!;

        Assert.Equal("https://media.test/p9/original.jpg", room.PhotoUrl);
        Assert.Equal("https://media.test/p9/postcard.png", room.PostcardUrl);
        Assert.Equal(0, room.Headcount);
    }

    [Fact]
    public async Task the_model_never_sees_the_signed_links()
    {
        var orders = new InMemoryOrderRepository();
        var media = new LinkingMediaStore();
        await media.SavePhotoAsync(new RoomPhoto("p1", "rehearsal", T0, PhotoStatus.Ready, 12, HasPostcard: true), [0xFF, 0xD8]);
        await orders.AddAsync(StageOrder("rehearsal", "p1"));

        var result = await new StageTools(orders, new StageOptions(), media).StageOrdersToolAsync();
        var text = Assert.IsType<ModelContextProtocol.Protocol.TextContentBlock>(Assert.Single(result.Content)).Text;

        Assert.DoesNotContain("media.test", text);
        Assert.Contains("media.test/p1/original.jpg", result.StructuredContent!.Value.GetRawText());
    }

    /// <summary>The in-memory store, but with links, the way the blob store signs them.</summary>
    private sealed class LinkingMediaStore : IStageMediaStore
    {
        private readonly InMemoryStageMediaStore _inner = new();

        public Task<Uri?> PostcardLinkAsync(string photoId, TimeSpan validFor, CancellationToken cancellationToken = default) =>
            Task.FromResult<Uri?>(new Uri($"https://media.test/{photoId}/postcard.png"));

        public Task<Uri?> PhotoLinkAsync(string photoId, TimeSpan validFor, CancellationToken cancellationToken = default) =>
            Task.FromResult<Uri?>(new Uri($"https://media.test/{photoId}/original.jpg"));

        public Task SaveAudioAsync(string eventKey, string runId, byte[] audio, string extension, CancellationToken cancellationToken = default) => _inner.SaveAudioAsync(eventKey, runId, audio, extension, cancellationToken);
        public Task SavePhotoAsync(RoomPhoto photo, byte[] jpeg, CancellationToken cancellationToken = default) => _inner.SavePhotoAsync(photo, jpeg, cancellationToken);
        public Task UpdatePhotoAsync(RoomPhoto photo, CancellationToken cancellationToken = default) => _inner.UpdatePhotoAsync(photo, cancellationToken);
        public Task SavePostcardAsync(string photoId, byte[] png, CancellationToken cancellationToken = default) => _inner.SavePostcardAsync(photoId, png, cancellationToken);
        public Task<RoomPhoto?> GetPhotoAsync(string photoId, CancellationToken cancellationToken = default) => _inner.GetPhotoAsync(photoId, cancellationToken);
        public Task<byte[]?> GetOriginalAsync(string photoId, CancellationToken cancellationToken = default) => _inner.GetOriginalAsync(photoId, cancellationToken);
        public Task<byte[]?> GetPostcardAsync(string photoId, CancellationToken cancellationToken = default) => _inner.GetPostcardAsync(photoId, cancellationToken);
        public Task<RoomPhoto?> LatestPhotoAsync(string eventKey, CancellationToken cancellationToken = default) => _inner.LatestPhotoAsync(eventKey, cancellationToken);
        public Task<IntakeReceipt?> GetReceiptAsync(string runId, CancellationToken cancellationToken = default) => _inner.GetReceiptAsync(runId, cancellationToken);
        public Task SaveReceiptAsync(IntakeReceipt receipt, CancellationToken cancellationToken = default) => _inner.SaveReceiptAsync(receipt, cancellationToken);
    }
}
