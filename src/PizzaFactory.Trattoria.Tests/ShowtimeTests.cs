using Microsoft.Extensions.Logging.Abstractions;
using PizzaFactory.Domain;
using PizzaFactory.Domain.Entities;
using PizzaFactory.Factory;
using PizzaFactory.Infrastructure.InMemory;
using PizzaFactory.Trattoria;

namespace PizzaFactory.Trattoria.Tests;

/// <summary>The showtime lane: a stage order runs its beat sheet whatever the rest of the house is doing.</summary>
public sealed class ShowtimeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 10, 15, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(500);

    private sealed record House(
        ShowtimeConductor Conductor,
        OnlineOrderDesk Desk,
        InMemoryOrderRepository Orders,
        InMemoryPizzaRepository Pizzas,
        InMemoryStockRepository Stock,
        InMemoryRestingDoughRepository Doughs,
        ShowtimeOptions Options);

    private static House Build(ShowtimeOptions? options = null)
    {
        options ??= new ShowtimeOptions();
        var orders = new InMemoryOrderRepository();
        var pizzas = new InMemoryPizzaRepository();
        var doughs = new InMemoryRestingDoughRepository();
        var stock = new InMemoryStockRepository();
        var feed = new TrattoriaFeed();
        var desk = new OnlineOrderDesk(orders, pizzas, new TrattoriaOptions { RandomSeed = 7 }, feed);
        var conductor = new ShowtimeConductor(orders, pizzas, doughs, desk, feed, options, NullLogger<ShowtimeConductor>.Instance);
        return new House(conductor, desk, orders, pizzas, stock, doughs, options);
    }

    private static Order StageOrder(string pizza = "Diavolo", string guest = "Maria", DateTimeOffset? at = null) =>
        Order.CreateForStage(pizza, 1, guest, new StageTag("rehearsal", Guid.NewGuid().ToString("n"), StageSource.Voice, at ?? T0, "Maria hätte gern eine Diavolo"))
            with { CreatedAt = at ?? T0 };

    /// <summary>Steps the lane (and optionally the regular kitchen) until <paramref name="until"/>.</summary>
    private static async Task RunAsync(House h, DateTimeOffset from, DateTimeOffset until, Pizzaiolo? kitchen = null)
    {
        for (var now = from; now <= until; now += Step)
        {
            if (kitchen is not null)
            {
                await kitchen.StepAsync(now);
            }

            await h.Conductor.StepAsync(now);
        }
    }

    [Fact]
    public async Task a_stage_order_reaches_the_courier_on_the_beat()
    {
        var h = Build();
        var order = await h.Orders.AddAsync(StageOrder());
        h.Conductor.Watch(order, "Maria", T0);

        await RunAsync(h, T0, T0 + h.Options.Total + TimeSpan.FromSeconds(2));

        var done = await h.Orders.FindAsync(order.Id);
        Assert.NotNull(done);
        Assert.Equal(OrderState.Delivered, done.State);
        var t = done.Stage!.Timeline;
        var o = h.Options;
        AssertNear(T0 + o.TicketRead, t.BenchAt);
        AssertNear(T0 + o.TicketRead + o.Bench, t.OvenAt);
        AssertNear(T0 + o.TicketRead + o.Bench + o.Oven, t.BoxedAt);
        AssertNear(T0 + o.TicketRead + o.Bench + o.Oven + o.Box + o.Handover, t.CourierAt);
        AssertNear(T0 + o.Total, t.DepartedAt);
        Assert.InRange(done.Stage.SentenceToVespa!.Value.TotalSeconds, 44, 45);
        Assert.Empty(h.Conductor.Active);
        Assert.Equal(order.Id, h.Conductor.Last?.Order.Id);
        Assert.Contains(h.Desk.Tickets, x => x.OrderId == order.Id && x.State == TicketState.Done);
        Assert.All(await h.Pizzas.GetByOrderAsync(order.Id), p => Assert.Equal(PizzaState.Out, p.State));
    }

    [Fact]
    public async Task a_rush_hour_and_an_empty_pineapple_silo_cannot_hold_up_the_stage_pizza()
    {
        var h = Build();
        var kitchen = new Pizzaiolo(h.Orders, h.Pizzas, h.Doughs, h.Stock, new FactoryOptions(), NullLogger<Pizzaiolo>.Instance);

        // drain the pineapple and queue a hundred orders ahead of the audience's
        var stock = await h.Stock.GetAsync();
        Assert.True(stock.TryConsume([new(Ingredient.Pineapple, stock.GramsOf(Ingredient.Pineapple))], out var drained, out _));
        await h.Stock.SaveAsync(drained);
        for (var i = 0; i < 100; i++)
        {
            await h.Orders.AddAsync(Order.Create("Margherita", 2, OrderChannel.Online) with { CreatedAt = T0 - TimeSpan.FromMinutes(1) });
        }

        var order = await h.Orders.AddAsync(StageOrder("Hawaii"));
        h.Conductor.Watch(order, "Maria", T0);

        await RunAsync(h, T0, T0 + h.Options.Total + TimeSpan.FromSeconds(1), kitchen);

        var done = await h.Orders.FindAsync(order.Id);
        Assert.Equal(OrderState.Delivered, done!.State);
        AssertNear(T0 + h.Options.Total, done.Stage!.Timeline.DepartedAt);

        // the regular kitchen kept working, and never laid a hand on the stage pizza
        var started = await h.Orders.GetByStateAsync(OrderState.Started);
        Assert.Contains(started, o => !o.IsStage);
        Assert.DoesNotContain(started, o => o.IsStage);
    }

    [Fact]
    public async Task two_stage_orders_back_to_back_each_keep_their_own_beat()
    {
        var h = Build();
        var first = await h.Orders.AddAsync(StageOrder("Diavolo", "Maria", T0));
        var second = await h.Orders.AddAsync(StageOrder("Margherita", "Stefan", T0 + TimeSpan.FromSeconds(8)));
        h.Conductor.Watch(first, "Maria", T0);

        await RunAsync(h, T0, T0 + TimeSpan.FromSeconds(7.5));
        h.Conductor.Watch(second, "Stefan", T0 + TimeSpan.FromSeconds(8));
        await RunAsync(h, T0 + TimeSpan.FromSeconds(8), T0 + TimeSpan.FromSeconds(70));

        AssertNear(T0 + h.Options.Total, (await h.Orders.FindAsync(first.Id))!.Stage!.Timeline.DepartedAt);
        AssertNear(T0 + TimeSpan.FromSeconds(8) + h.Options.Total, (await h.Orders.FindAsync(second.Id))!.Stage!.Timeline.DepartedAt);
    }

    [Fact]
    public async Task a_stage_order_another_process_stored_is_picked_up_by_the_rescan()
    {
        var h = Build();
        var order = await h.Orders.AddAsync(StageOrder());

        await RunAsync(h, T0, T0 + h.Options.Total + TimeSpan.FromSeconds(1));

        Assert.Equal(OrderState.Delivered, (await h.Orders.FindAsync(order.Id))!.State);
        Assert.Contains(h.Desk.Tickets, x => x.OrderId == order.Id && x.Customer == "Maria");
    }

    [Fact]
    public async Task the_beat_sheet_is_configurable_between_45_and_60_seconds()
    {
        var h = Build(new ShowtimeOptions { Bench = TimeSpan.FromSeconds(15), Oven = TimeSpan.FromSeconds(20) });
        Assert.Equal(51, h.Options.ToVespa.TotalSeconds);
        Assert.Equal(58, h.Options.Total.TotalSeconds);
        var order = await h.Orders.AddAsync(StageOrder());
        h.Conductor.Watch(order, "Maria", T0);

        await RunAsync(h, T0, T0 + TimeSpan.FromSeconds(60));

        AssertNear(T0 + TimeSpan.FromSeconds(58), (await h.Orders.FindAsync(order.Id))!.Stage!.Timeline.DepartedAt);
    }

    [Fact]
    public void the_default_beat_sheet_leaves_room_for_the_intake_inside_a_minute()
    {
        // plus two or three seconds of intake, the room sees 45-50 s from the sentence to the Vespa
        Assert.InRange(new ShowtimeOptions().ToVespa.TotalSeconds, 42, 47);
    }

    private static void AssertNear(DateTimeOffset expected, DateTimeOffset? actual)
    {
        Assert.NotNull(actual);
        Assert.InRange((actual.Value - expected).TotalSeconds, -0.01, 0.51);
    }
}
