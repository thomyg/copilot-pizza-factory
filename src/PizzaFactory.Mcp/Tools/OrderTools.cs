using System.ComponentModel;
using ModelContextProtocol.Server;
using PizzaFactory.Domain;
using PizzaFactory.Domain.Abstractions;
using PizzaFactory.Domain.Entities;
using PizzaFactory.Domain.Floor;
using PizzaFactory.Mcp.Floor;
using PizzaFactory.Domain.Recipes;

namespace PizzaFactory.Mcp.Tools;

/// <summary>
/// MCP tools for placing and tracking orders. Any MCP client — M365 Copilot, Copilot Studio,
/// an Agent Framework agent, or a dev tool — can drive the factory through these.
/// </summary>
[McpServerToolType]
public sealed class OrderTools(IOrderRepository orders, IFloorSignalSender? signals = null, CallerChannel? caller = null)
{
    /// <summary>The most pizzas one order may carry — Giuseppe's prank ceiling.</summary>
    public const int MaxAmountPerOrder = 24;

    [McpServerTool(Name = "create_order")]
    [Description("Place a new order for a pizza from the menu. Returns the created order with its id and state. Orders above 24 of one pizza are refused — split large events into multiple orders with a real headcount.")]
    public async Task<OrderSummary> CreateOrderAsync(
        [Description("Pizza name from the menu, e.g. 'Hawaii' or 'Diavolo'.")] string pizza,
        [Description("How many of this pizza to make (1 to 24).")] int amount,
        [Description("The first name the guest asked to show on the factory's live stage screen. Ask them; never use their account name or email. Use 'a guest' if they prefer not to say.")] string customerName = "",
        CancellationToken cancellationToken = default)
    {
        // plain string, not string?: Copilot's tool validation drops tools whose schema says ["string","null"]
        var guest = string.IsNullOrWhiteSpace(customerName) ? null : customerName.Trim();
        if (amount > MaxAmountPerOrder)
        {
            throw new ArgumentException(
                $"{amount} pizzas in one order? Giuseppe raises an eyebrow — that's not an order, that's " +
                $"a prank (or a wedding, in which case congratulazioni). The oven takes at most " +
                $"{MaxAmountPerOrder} per order; tell me the real headcount and we'll do the math.",
                nameof(amount));
        }

        var recipe = RecipeCatalog.FindPizza(pizza)
            ?? throw new ArgumentException(
                $"'{pizza}' is not on the menu. Available: {string.Join(", ", RecipeCatalog.Menu)}.",
                nameof(pizza));

        var channel = caller?.Current;
        var order = await orders.AddAsync(
            Order.Create(recipe.Name, amount, channel == "copilot" ? OrderChannel.Copilot : OrderChannel.Bot, guest),
            cancellationToken);

        if (signals is not null)
        {
            await signals.SendAsync(
                new FloorSignal(FloorEventKinds.OrderPlaced, order.Id, order.ItemName, order.Amount, guest, channel),
                cancellationToken);
        }

        return OrderSummary.From(order);
    }

    [McpServerTool(Name = "get_order_status")]
    [Description("Get the current status of a single order by its id.")]
    public async Task<OrderSummary?> GetOrderStatusAsync(
        [Description("The order id returned by create_order.")] string orderId,
        CancellationToken cancellationToken = default)
    {
        var all = await orders.ListAsync(cancellationToken);
        var match = all.FirstOrDefault(o => o.Id == orderId);
        return match is null ? null : OrderSummary.From(match);
    }

    [McpServerTool(Name = "list_orders")]
    [Description("List orders, optionally filtered by state (created, started, ready, delivered).")]
    public async Task<IReadOnlyList<OrderSummary>> ListOrdersAsync(
        [Description("Optional state filter. Omit to list all orders.")] string state = "",
        CancellationToken cancellationToken = default)
    {
        var list = state is { Length: > 0 } && Enum.TryParse<OrderState>(state, ignoreCase: true, out var parsed)
            ? await orders.GetByStateAsync(parsed, cancellationToken)
            : await orders.ListAsync(cancellationToken);

        return [.. list.Select(OrderSummary.From)];
    }
}
