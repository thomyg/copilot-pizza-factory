using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PizzaFactory.Domain;
using PizzaFactory.Domain.Abstractions;
using PizzaFactory.Domain.Entities;

namespace PizzaFactory.Trattoria;

/// <summary>
/// The beat sheet of a stage order. The defaults add up to 44 s from the order landing to the
/// courier riding off; with the two or three seconds the intake needs to hear and read the
/// order, the audience sees roughly 47 s from the sentence to the Vespa — then the Vespa
/// takes a few more to leave the street.
/// </summary>
public sealed class ShowtimeOptions
{
    public const string SectionName = "Showtime";

    /// <summary>Giuseppe reads the ticket out loud.</summary>
    public TimeSpan TicketRead { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>Dough stretched, toppings on.</summary>
    public TimeSpan Bench { get; set; } = TimeSpan.FromSeconds(12);

    /// <summary>In the wood-fired oven. In Napoli ninety seconds; on a stage, stage time.</summary>
    public TimeSpan Oven { get; set; } = TimeSpan.FromSeconds(16);

    /// <summary>Boxed and labelled at the Asporto counter.</summary>
    public TimeSpan Box { get; set; } = TimeSpan.FromSeconds(6);

    /// <summary>The courier takes the box and kicks the Vespa into life.</summary>
    public TimeSpan Handover { get; set; } = TimeSpan.FromSeconds(6);

    /// <summary>The Vespa rides out of the street (the stage animates this part).</summary>
    public TimeSpan Drive { get; set; } = TimeSpan.FromSeconds(7);

    /// <summary>How often the lane is stepped. Half a second keeps every beat within ±0.5 s.</summary>
    public TimeSpan Tick { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>How often the store is re-read for stage orders placed by another process.</summary>
    public TimeSpan Rescan { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>The most pizzas one stage order may carry.</summary>
    public int MaxAmount { get; set; } = 3;

    /// <summary>From the order landing to the courier riding off: the number the room is told.</summary>
    public TimeSpan ToVespa => TicketRead + Bench + Oven + Box + Handover;

    public TimeSpan Total => ToVespa + Drive;
}

/// <summary>A stage order on the lane, with its pizzas, as the stage needs to draw it.</summary>
public sealed record StageRun(Order Order, IReadOnlyList<Pizza> Pizzas, string Guest);

/// <summary>
/// The showtime lane. A stage order skips the queue and runs a fixed choreography on its own
/// half-second clock — ticket, bench, oven, box, courier — through the same states and the same
/// repositories as every other pizza, so the stage draws it with the same machinery. The rest of
/// the house keeps running around it: a rush hour or an empty pineapple silo cannot hold up the
/// pizza someone in the audience just ordered.
///
/// It runs whether or not a service is open: the presenter may order before pressing Open.
/// Stock is deliberately not consumed for stage pizzas (the dough is) — a sabotaged silo must
/// not be able to fail the one pizza the room is watching.
/// </summary>
public sealed class ShowtimeConductor(
    IOrderRepository orders,
    IPizzaRepository pizzas,
    IRestingDoughRepository doughs,
    OnlineOrderDesk desk,
    TrattoriaFeed feed,
    ShowtimeOptions options,
    ILogger<ShowtimeConductor> logger)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, StageRun> _active = [];
    private readonly SemaphoreSlim _stepping = new(1, 1);
    private DateTimeOffset _lastScan = DateTimeOffset.MinValue;
    private StageRun? _last;

    public ShowtimeOptions Options => options;

    /// <summary>The stage orders currently on the lane.</summary>
    public IReadOnlyList<StageRun> Active
    {
        get { lock (_gate) { return [.. _active.Values.OrderBy(r => r.Order.CreatedAt)]; } }
    }

    /// <summary>The most recent stage order that left on the Vespa, for the finale and the Engine Room.</summary>
    public StageRun? Last
    {
        get { lock (_gate) { return _last; } }
    }

    /// <summary>
    /// Puts a stage order on the lane and a ticket on the Asporto counter. Called by whoever
    /// learns of the order first: the floor signal from the intake, or the Engine Room.
    /// </summary>
    public void Watch(Order order, string guest, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (!order.IsStage || order.State == OrderState.Delivered)
        {
            return;
        }

        lock (_gate)
        {
            if (!_active.ContainsKey(order.Id))
            {
                _active[order.Id] = new StageRun(order, [], guest);
            }
        }

        desk.Track(order, FulfilmentMode.Delivery, guest, now);
    }

    public async Task StepAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (!await _stepping.WaitAsync(0, cancellationToken))
        {
            return;   // the previous step is still writing; the next tick catches up
        }

        try
        {
            if (now - _lastScan >= options.Rescan)
            {
                _lastScan = now;
                await RescanAsync(now, cancellationToken);
            }

            foreach (var run in Active)
            {
                try
                {
                    await AdvanceAsync(run, now, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // one bad write must not stall the show: the next tick tries again
                    logger.LogWarning(ex, "Stage order {Id} could not advance", run.Order.Id);
                }
            }
        }
        finally
        {
            _stepping.Release();
        }
    }

    /// <summary>Stage orders another process put in the shared store (or that survived a restart).</summary>
    private async Task RescanAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        IReadOnlyList<Order> found;
        try
        {
            found = await orders.GetByChannelAsync(OrderChannel.Stage, activeOnly: true, take: 20, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Stage rescan failed");
            return;
        }

        foreach (var order in found)
        {
            bool known;
            lock (_gate)
            {
                known = _active.ContainsKey(order.Id);
            }

            if (!known)
            {
                Watch(order, GuestOf(order), now);
            }
        }
    }

    private async Task AdvanceAsync(StageRun run, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var order = run.Order;
        var t = order.Stage?.Timeline ?? new StageTimeline();

        switch (order.State)
        {
            case OrderState.Created when now - order.CreatedAt >= options.TicketRead:
            {
                // a restart between writing the pizzas and the order must not bake twice
                var existing = await pizzas.GetByOrderAsync(order.Id, cancellationToken);
                var pies = existing.Count > 0
                    ? existing
                    : [.. Enumerable.Range(0, order.Amount).Select(_ => Pizza.FromOrder(order).BeginPreparing(now))];
                if (existing.Count == 0)
                {
                    await pizzas.AddRangeAsync(pies, cancellationToken);
                    await TakeADoughAsync(cancellationToken);
                }

                var started = await orders.UpdateAsync(order.Start().Stamp(x => x with { BenchAt = now }), cancellationToken);
                Update(run with { Order = started, Pizzas = pies });
                feed.Post(now, $"🎤 Stage order on the bench: {order.Amount}× {order.ItemName} for {run.Guest}.");
                break;
            }

            case OrderState.Started when t.OvenAt is null && t.BenchAt is { } bench && now - bench >= options.Bench:
            {
                var pies = await MoveAsync(run, p => p.BeginBaking(now), cancellationToken);
                var baking = await orders.UpdateAsync(order.Stamp(x => x with { OvenAt = now }), cancellationToken);
                Update(run with { Order = baking, Pizzas = pies });
                break;
            }

            case OrderState.Started when t.OvenAt is { } oven && now - oven >= options.Oven:
            {
                var pies = await MoveAsync(run, p => p.MarkReady(now), cancellationToken);
                var boxed = await orders.UpdateAsync(order.MarkReady().Stamp(x => x with { BoxedAt = now }), cancellationToken);
                Update(run with { Order = boxed, Pizzas = pies });
                break;
            }

            case OrderState.Ready when t.BoxedAt is { } boxedAt && now - boxedAt >= options.Box + options.Handover:
            {
                var pies = await MoveAsync(run, p => p.SendOut(), cancellationToken);
                var gone = await orders.UpdateAsync(
                    order.MarkDelivered().Stamp(x => x with { CourierAt = now, DepartedAt = now + options.Drive }),
                    cancellationToken);
                desk.CompleteStage(order.Id, now);
                var finished = run with { Order = gone, Pizzas = pies };
                lock (_gate)
                {
                    _active.Remove(order.Id);
                    _last = finished;
                }

                break;
            }

            case OrderState.Delivered:
                lock (_gate)
                {
                    _active.Remove(order.Id);
                }

                break;
        }
    }

    private async Task<IReadOnlyList<Pizza>> MoveAsync(StageRun run, Func<Pizza, Pizza> step, CancellationToken cancellationToken)
    {
        var pies = run.Pizzas.Count > 0 ? run.Pizzas : await pizzas.GetByOrderAsync(run.Order.Id, cancellationToken);
        var moved = new List<Pizza>(pies.Count);
        foreach (var pie in pies)
        {
            moved.Add(await pizzas.UpdateAsync(step(pie), cancellationToken));
        }

        return moved;
    }

    /// <summary>The stage pizza takes a rested dough if there is one; if not, it takes the one under the counter.</summary>
    private async Task TakeADoughAsync(CancellationToken cancellationToken)
    {
        try
        {
            if ((await doughs.GetByStateAsync(DoughState.Ready, cancellationToken)).FirstOrDefault() is { } dough)
            {
                await doughs.UpdateAsync(dough.MarkProcessed(), cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "No dough taken for the stage pizza");
        }
    }

    private void Update(StageRun run)
    {
        lock (_gate)
        {
            if (_active.ContainsKey(run.Order.Id))
            {
                _active[run.Order.Id] = run;
            }
        }
    }

    /// <summary>The name for the big screen. The intake has already let it past the bouncer.</summary>
    public static string GuestOf(Order order) =>
        string.IsNullOrWhiteSpace(order.CustomerName) ? "our guest" : order.CustomerName!;
}

/// <summary>Steps the showtime lane on its own clock, independent of the service window.</summary>
public sealed class ShowtimeWorker(ShowtimeConductor conductor, ShowtimeOptions options, TimeProvider clock, ILogger<ShowtimeWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Showtime lane ready ({Seconds} s from order to Vespa).", options.ToVespa.TotalSeconds);
        using var timer = new PeriodicTimer(options.Tick, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await conductor.StepAsync(clock.GetUtcNow(), stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Showtime tick failed");
            }
        }
    }
}
