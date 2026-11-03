namespace PizzaFactory.Domain.Floor;

/// <summary>
/// What another process tells the stage. The MCP server sends one after Giuseppe places an
/// order on behalf of Copilot or Teams: the order itself already sits in the shared store,
/// this only says "it just happened, and through which channel" so the stage needn't poll.
/// </summary>
/// <param name="Kind"><see cref="FloorEventKinds.OrderPlaced"/>, or for the stage also <see cref="FloorEventKinds.StageIncoming"/> and <see cref="FloorEventKinds.StageMissed"/> (no order yet: OrderId carries the run id).</param>
/// <param name="Channel">"copilot", "teams", "sharepoint" or "web"; anything else counts as the agents' own work.</param>
public sealed record FloorSignal(
    string Kind,
    string OrderId,
    string Pizza,
    int Amount,
    string? Customer = null,
    string? Channel = null,
    string? EventKey = null,
    string? RunId = null)
{
    public const string Path = "/api/floor/signal";
}
