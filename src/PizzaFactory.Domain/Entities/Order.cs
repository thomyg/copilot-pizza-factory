namespace PizzaFactory.Domain.Entities;

/// <summary>
/// A customer order for one or more of the same pizza. Immutable: lifecycle changes
/// return a new <see cref="Order"/> rather than mutating in place.
/// </summary>
public sealed record Order
{
    public required string Id { get; init; }
    public required string ItemName { get; init; }
    public required int Amount { get; init; }
    public required OrderChannel Channel { get; init; }
    public OrderState State { get; init; } = OrderState.Created;
    public string? CustomerName { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Set only for <see cref="OrderChannel.Stage"/> orders: which show, what was said, and the clock.</summary>
    public StageTag? Stage { get; init; }

    public static Order Create(
        string itemName,
        int amount,
        OrderChannel channel,
        string? customerName = null,
        TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        return new Order
        {
            Id = Guid.NewGuid().ToString("n"),
            ItemName = itemName,
            Amount = amount,
            Channel = channel,
            CustomerName = customerName,
            CreatedAt = (clock ?? TimeProvider.System).GetUtcNow(),
        };
    }

    /// <summary>A stage order: always one ticket on the showtime lane, tagged with its show.</summary>
    public static Order CreateForStage(
        string itemName,
        int amount,
        string? customerName,
        StageTag stage,
        TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(stage);
        return Create(itemName, amount, OrderChannel.Stage, customerName, clock) with { Stage = stage };
    }

    public bool IsStage => Channel == OrderChannel.Stage;

    /// <summary>Records a showtime step; a no-op for orders that are not on the stage.</summary>
    public Order Stamp(Func<StageTimeline, StageTimeline> step) =>
        Stage is null ? this : this with { Stage = Stage with { Timeline = step(Stage.Timeline) } };

    public Order Start() => this with { State = OrderState.Started };
    public Order MarkReady() => this with { State = OrderState.Ready };
    public Order MarkDelivered() => this with { State = OrderState.Delivered };
}
