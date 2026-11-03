using PizzaFactory.Domain.Entities;

namespace PizzaFactory.Domain.Abstractions;

/// <summary>
/// Storage boundaries for the factory's aggregates. Implementations live outside the domain
/// (e.g. a Cosmos DB adapter or an in-memory test double); the domain depends only on these.
/// </summary>
public interface IOrderRepository
{
    Task<IReadOnlyList<Order>> ListAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Order>> GetByStateAsync(OrderState state, CancellationToken cancellationToken = default);
    Task<Order> AddAsync(Order order, CancellationToken cancellationToken = default);
    Task<Order> UpdateAsync(Order order, CancellationToken cancellationToken = default);

    /// <summary>
    /// Orders of one channel, newest first. Stores override this with a real query; the default
    /// scans <see cref="ListAsync"/>, which is fine in memory and for test doubles.
    /// </summary>
    async Task<IReadOnlyList<Order>> GetByChannelAsync(OrderChannel channel, bool activeOnly = false, int take = 50, CancellationToken cancellationToken = default) =>
        [.. (await ListAsync(cancellationToken))
            .Where(o => o.Channel == channel && (!activeOnly || o.State != OrderState.Delivered))
            .OrderByDescending(o => o.CreatedAt)
            .Take(take)];

    /// <summary>One order by id, or null. Stores override this with a point read.</summary>
    async Task<Order?> FindAsync(string id, CancellationToken cancellationToken = default) =>
        (await ListAsync(cancellationToken)).FirstOrDefault(o => o.Id == id);
}

public interface IPizzaRepository
{
    Task<IReadOnlyList<Pizza>> GetByStateAsync(PizzaState state, int take, CancellationToken cancellationToken = default);
    Task AddRangeAsync(IEnumerable<Pizza> pizzas, CancellationToken cancellationToken = default);
    Task<Pizza> UpdateAsync(Pizza pizza, CancellationToken cancellationToken = default);

    /// <summary>The pizzas of one order still on the line or out. Stores override this with a real query.</summary>
    async Task<IReadOnlyList<Pizza>> GetByOrderAsync(string orderId, CancellationToken cancellationToken = default)
    {
        var found = new List<Pizza>();
        foreach (var state in Enum.GetValues<PizzaState>())
        {
            found.AddRange((await GetByStateAsync(state, int.MaxValue, cancellationToken)).Where(p => p.OrderId == orderId));
        }

        return found;
    }
}

public interface IRestingDoughRepository
{
    Task<IReadOnlyList<RestingDough>> GetByStateAsync(DoughState state, CancellationToken cancellationToken = default);
    Task<RestingDough> AddAsync(RestingDough dough, CancellationToken cancellationToken = default);
    Task<RestingDough> UpdateAsync(RestingDough dough, CancellationToken cancellationToken = default);
}

public interface IStockRepository
{
    Task<Stock> GetAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(Stock stock, CancellationToken cancellationToken = default);
}
