using System.Text.Json;
using System.Text.Json.Serialization;
using PizzaFactory.Domain;
using PizzaFactory.Domain.Entities;

namespace PizzaFactory.Domain.Tests;

/// <summary>The stage mark travels through Cosmos with the same JSON settings the store uses.</summary>
public sealed class StageTagTests
{
    private static readonly JsonSerializerOptions Cosmos = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly DateTimeOffset T0 = new(2026, 11, 10, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void a_stage_tag_with_its_timeline_round_trips()
    {
        var tag = new StageTag("frontier-wien-2026-11-10", "run1", StageSource.Voice, T0, "Maria hätte gern eine Diavolo", "Subito!", "photo1")
        {
            Timeline = new StageTimeline(T0.AddSeconds(3), T0.AddSeconds(13), T0.AddSeconds(27), T0.AddSeconds(38), T0.AddSeconds(45)),
        };

        var json = JsonSerializer.Serialize(tag, Cosmos);
        var back = JsonSerializer.Deserialize<StageTag>(json, Cosmos);

        Assert.Equal(tag, back);
        Assert.Contains("\"source\":\"Voice\"", json);
        Assert.Equal(38, back!.SentenceToVespa!.Value.TotalSeconds);
    }

    [Fact]
    public void stage_orders_are_marked_and_regular_orders_are_not()
    {
        var stage = Order.CreateForStage("Diavolo", 1, "Maria", new StageTag("rehearsal", "r", StageSource.EngineRoom, T0));
        var regular = Order.Create("Diavolo", 1, OrderChannel.Online);

        Assert.True(stage.IsStage);
        Assert.Equal(OrderChannel.Stage, stage.Channel);
        Assert.False(regular.IsStage);
        Assert.Same(regular, regular.Stamp(t => t with { BenchAt = T0 }));
        Assert.Equal(T0, stage.Stamp(t => t with { BenchAt = T0 }).Stage!.Timeline.BenchAt);
        Assert.True(Pizza.FromOrder(stage).IsStage);
        Assert.False(Pizza.FromOrder(regular).IsStage);
    }

    [Fact]
    public void a_timeline_without_steps_has_no_sentence_to_vespa_yet()
    {
        Assert.Null(new StageTag("rehearsal", "r", StageSource.Voice, T0).SentenceToVespa);
    }
}
