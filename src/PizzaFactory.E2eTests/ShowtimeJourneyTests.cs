using Microsoft.Playwright;

namespace PizzaFactory.E2eTests;

/// <summary>
/// Ordine dal palco: an order spoken on a conference stage is announced the moment the audio
/// arrives, then followed with a name card and a stopwatch from the bench to the Vespa — and the
/// tracker walks every step (the stuck-on-"Ordered" tracker was bead 044).
/// </summary>
[Collection("web-app")]
public sealed class ShowtimeJourneyTests(WebAppFixture app) : IAsyncLifetime
{
    private readonly List<IPage> _pages = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var page in _pages)
        {
            await page.CloseAsync();
        }
    }

    private async Task<IPage> StageAsync()
    {
        var page = await app.Browser.NewPageAsync(new BrowserNewPageOptions { ViewportSize = new ViewportSize { Width = 1600, Height = 900 } });
        _pages.Add(page);
        await page.GotoAsync(app.BaseUrl + "/?quality=low&theme=dark");
        await Assertions.Expect(page.Locator("[data-testid=stage][data-ready=true]"))
            .ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 60_000 });
        return page;
    }

    private static string? Shots => Environment.GetEnvironmentVariable("SHOWTIME_SHOTS");

    private static async Task ShootAsync(IPage page, string name)
    {
        if (Shots is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            await page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(dir, $"showtime-{name}.png") });
        }
    }

    [Fact]
    public async Task an_order_from_the_floor_is_cued_followed_and_sent_off_on_the_vespa()
    {
        var page = await StageAsync();
        var stage = page.Locator("[data-testid=stage]");
        var runId = Guid.NewGuid().ToString("n");

        // the phone has delivered the audio: the room sees it coming before the order is read
        var cue = await page.APIRequest.PostAsync(app.BaseUrl + "/api/floor/signal", new APIRequestContextOptions
        {
            DataObject = new { kind = "stage.incoming", orderId = runId, pizza = "", amount = 1, channel = "stage", runId },
        });
        Assert.True(cue.Ok, await cue.TextAsync());
        await Assertions.Expect(page.Locator(".st-showtime[data-mode=listening]")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 3_000 });
        await Assertions.Expect(page.Locator("[data-sw-name]")).ToContainTextAsync("Incoming order");
        await ShootAsync(page, "1-listening");

        // the order: a stage door in another process signals it; the local house adopts it
        var orderId = Guid.NewGuid().ToString("n");
        var placed = await page.APIRequest.PostAsync(app.BaseUrl + "/api/floor/signal", new APIRequestContextOptions
        {
            DataObject = new { kind = "order.placed", orderId, pizza = "Diavolo", amount = 1, customer = "Maria", channel = "stage", eventKey = "rehearsal", runId },
        });
        Assert.True(placed.Ok, await placed.TextAsync());

        await Assertions.Expect(stage).ToHaveAttributeAsync("data-follow", orderId, new LocatorAssertionsToHaveAttributeOptions { Timeout = 5_000 });
        await Assertions.Expect(page.Locator(".st-showtime[data-mode=run] [data-sw-name]")).ToHaveTextAsync("Maria", new LocatorAssertionsToHaveTextOptions { Timeout = 5_000 });
        await Assertions.Expect(page.Locator(".st-tracker.following [data-tr-title]")).ToContainTextAsync("from the floor");

        // every step, in order, on the beat: bench (3 s), oven (+10 s), boxed (+14 s), Vespa (+11 s)
        foreach (var (step, name, within) in new[] { ("1", "bench", 8_000), ("2", "oven", 17_000), ("3", "boxed", 21_000), ("4", "vespa", 16_000) })
        {
            await Assertions.Expect(stage).ToHaveAttributeAsync("data-follow-step", step, new LocatorAssertionsToHaveAttributeOptions { Timeout = within });
            await Assertions.Expect(page.Locator(".st-tracker.following .st-step.done")).ToHaveCountAsync(int.Parse(step) + (step == "4" ? 1 : 0), new LocatorAssertionsToHaveCountOptions { Timeout = 3_000 });
            await ShootAsync(page, $"{int.Parse(step) + 1}-{name}");
        }

        // the finale: name, pizza and the seconds from the sentence to the Vespa
        await Assertions.Expect(page.Locator(".st-showtime[data-mode=finale] [data-sw-name]")).ToContainTextAsync("Maria's Diavolo is on its way", new LocatorAssertionsToContainTextOptions { Timeout = 10_000 });
        await Assertions.Expect(page.Locator("[data-sw-what]")).ToContainTextAsync("s from the sentence to the Vespa");
        var seconds = int.Parse(await stage.GetAttributeAsync("data-showtime-seconds") ?? "0");
        Assert.InRange(seconds, 40, 60);
        await ShootAsync(page, "6-finale");
    }

    [Fact]
    public async Task the_engine_room_fallback_runs_the_same_show()
    {
        var page = await StageAsync();

        var placed = await page.APIRequest.PostAsync(app.BaseUrl + "/api/stage/orders", new APIRequestContextOptions
        {
            DataObject = new { guest = "Stefan", pizza = "Hawaii", amount = 1 },
        });
        Assert.True(placed.Ok, await placed.TextAsync());

        await Assertions.Expect(page.Locator(".st-showtime[data-mode=run] [data-sw-name]")).ToHaveTextAsync("Stefan", new LocatorAssertionsToHaveTextOptions { Timeout = 5_000 });
        await Assertions.Expect(page.Locator("[data-sw-what]")).ToContainTextAsync("Hawaii");
        await Assertions.Expect(page.Locator("[data-banner-who]")).ToContainTextAsync("from the floor", new LocatorAssertionsToContainTextOptions { Timeout = 5_000 });
    }
}
