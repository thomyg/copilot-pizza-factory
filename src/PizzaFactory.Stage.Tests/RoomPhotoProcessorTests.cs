using Microsoft.Extensions.Logging.Abstractions;
using PizzaFactory.Stage;

namespace PizzaFactory.Stage.Tests;

public sealed class RoomPhotoProcessorTests
{
    private static readonly byte[] Card = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4, 5];

    private sealed class Looks(int heads) : IRoomLooker
    {
        public Task<RoomLook?> LookAsync(byte[] jpeg, CancellationToken cancellationToken = default) =>
            Task.FromResult<RoomLook?>(new RoomLook(heads, "Ein hungriger Saal."));
    }

    private sealed class Paints(byte[]? card) : IPostcardPainter
    {
        public Task<byte[]?> PaintAsync(byte[] image, CancellationToken cancellationToken = default) => Task.FromResult(card);
    }

    private sealed class Check(PostcardVerdict verdict) : IPostcardCheck
    {
        public int Calls { get; private set; }

        public Task<PostcardVerdict> CheckAsync(byte[] image, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(verdict);
        }
    }

    private sealed class Throws : IPostcardCheck
    {
        public Task<PostcardVerdict> CheckAsync(byte[] image, CancellationToken cancellationToken = default) =>
            throw new HttpRequestException("content safety down");
    }

    private static async Task<(InMemoryStageMediaStore Media, string Id)> PhotoAsync()
    {
        var media = new InMemoryStageMediaStore();
        var photo = new RoomPhoto("p1", "rehearsal", DateTimeOffset.UnixEpoch, PhotoStatus.Processing);
        await media.SavePhotoAsync(photo, [0xFF, 0xD8, 0xFF, 0xD9]);
        return (media, photo.PhotoId);
    }

    [Fact]
    public async Task a_clean_postcard_is_kept_with_the_quote()
    {
        var (media, id) = await PhotoAsync();
        var check = new Check(PostcardVerdict.Fine);

        await new RoomPhotoProcessor(media, new Looks(120), new Paints(Card), check, NullLogger<RoomPhotoProcessor>.Instance).ProcessAsync(id);

        var photo = (await media.GetPhotoAsync(id))!;
        Assert.Equal(PhotoStatus.Ready, photo.Status);
        Assert.True(photo.HasPostcard);
        Assert.Equal(120, photo.Quote!.Pizzas);
        Assert.Equal(1, check.Calls);
        Assert.NotNull(await media.GetPostcardAsync(id));
    }

    [Fact]
    public async Task a_blocked_postcard_never_reaches_the_screen_but_the_quote_stays()
    {
        var (media, id) = await PhotoAsync();

        await new RoomPhotoProcessor(media, new Looks(80), new Paints(Card), new Check(PostcardVerdict.Blocked("Violence severity 4")), NullLogger<RoomPhotoProcessor>.Instance).ProcessAsync(id);

        var photo = (await media.GetPhotoAsync(id))!;
        Assert.Equal(PhotoStatus.Ready, photo.Status);
        Assert.False(photo.HasPostcard);
        Assert.NotNull(photo.Quote);
        Assert.Contains("Violence", photo.Problem);
        Assert.Null(await media.GetPostcardAsync(id));
    }

    [Fact]
    public async Task when_the_check_itself_fails_there_is_no_postcard()
    {
        var (media, id) = await PhotoAsync();

        await new RoomPhotoProcessor(media, new Looks(80), new Paints(Card), new Throws(), NullLogger<RoomPhotoProcessor>.Instance).ProcessAsync(id);

        var photo = (await media.GetPhotoAsync(id))!;
        Assert.False(photo.HasPostcard);
        Assert.Null(await media.GetPostcardAsync(id));
        Assert.Equal(PhotoStatus.Ready, photo.Status);
    }

    [Fact]
    public void an_image_too_big_to_check_is_not_shown() =>
        Assert.False(PostcardVerdict.CheckableSize(new byte[ContentSafetyPostcardCheck.MaxBytes + 1]));
}
