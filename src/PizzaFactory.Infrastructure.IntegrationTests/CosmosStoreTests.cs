using PizzaFactory.Domain;
using PizzaFactory.Domain.Entities;
using PizzaFactory.Infrastructure;
using PizzaFactory.Infrastructure.Cosmos;

namespace PizzaFactory.Infrastructure.IntegrationTests;

/// <summary>
/// Live Cosmos round-trips via key-less auth (DefaultAzureCredential / az login).
/// Gated on the COSMOS_ENDPOINT env var so the default test run stays offline-safe:
///   COSMOS_ENDPOINT=https://<your-cosmos-account>.documents.azure.com dotnet test
/// </summary>
public class CosmosStoreTests
{
    private static CosmosOptions? OptionsFromEnv()
    {
        var endpoint = Environment.GetEnvironmentVariable("COSMOS_ENDPOINT");
        return string.IsNullOrWhiteSpace(endpoint) ? null : new CosmosOptions { Endpoint = endpoint };
    }

    [Fact]
    public async Task order_round_trips_through_cosmos()
    {
        var options = OptionsFromEnv();
        if (options is null)
        {
            return; // skipped — set COSMOS_ENDPOINT to run
        }

        using var client = DependencyInjection.CreateCosmosClient(options);
        var repo = new CosmosOrderRepository(client, options);

        var order = Order.Create("Hawaii", 2, OrderChannel.Guest, "Anchovy Anonymous");
        await repo.AddAsync(order);
        await repo.UpdateAsync(order.Start());

        var all = await repo.ListAsync();
        Assert.Contains(all, o => o.Id == order.Id);

        var started = await repo.GetByStateAsync(OrderState.Started);
        Assert.Contains(started, o =>
            o.Id == order.Id && o.ItemName == "Hawaii" && o.CustomerName == "Anchovy Anonymous");
    }

    [Fact]
    public async Task a_stage_order_round_trips_and_is_found_by_channel()
    {
        var options = OptionsFromEnv();
        if (options is null)
        {
            return; // skipped — set COSMOS_ENDPOINT to run
        }

        using var client = DependencyInjection.CreateCosmosClient(options);
        var repo = new CosmosOrderRepository(client, options);
        var now = DateTimeOffset.UtcNow;
        var tag = new StageTag("integration-test", Guid.NewGuid().ToString("n"), StageSource.Voice, now, "Maria hätte gern eine Diavolo")
        {
            Timeline = new StageTimeline(BenchAt: now.AddSeconds(3)),
        };

        // written delivered, so a live showtime lane reading the same store leaves it alone
        var order = (Order.CreateForStage("Diavolo", 1, "Maria", tag) with { CreatedAt = now }).MarkDelivered();
        await repo.AddAsync(order);

        var found = await repo.FindAsync(order.Id);
        Assert.Equal(tag, found!.Stage);
        Assert.Equal(OrderChannel.Stage, found.Channel);

        var latest = await repo.GetByChannelAsync(OrderChannel.Stage, take: 5);
        Assert.Equal(order.Id, latest[0].Id);
        Assert.DoesNotContain(await repo.GetByChannelAsync(OrderChannel.Stage, activeOnly: true), o => o.Id == order.Id);
        Assert.Null(await repo.FindAsync("no-such-order"));
    }

    [Fact]
    public async Task stock_round_trips_through_cosmos()
    {
        var options = OptionsFromEnv();
        if (options is null)
        {
            return; // skipped — set COSMOS_ENDPOINT to run
        }

        using var client = DependencyInjection.CreateCosmosClient(options);
        var repo = new CosmosStockRepository(client, options);

        var before = (await repo.GetAsync()).GramsOf(Ingredient.Pineapple);   // seeds Initial() on first run
        await repo.SaveAsync((await repo.GetAsync()).Refill([IngredientQuantity.Of(Ingredient.Pineapple, 100)]));
        var after = (await repo.GetAsync()).GramsOf(Ingredient.Pineapple);

        Assert.Equal(before + 100, after);
    }
}
