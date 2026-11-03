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
