using PizzaFactory.Web.Stage;
using PizzaFactory.BackOffice;
using PizzaFactory.Domain;
using PizzaFactory.Factory;
using PizzaFactory.FrontOfHouse;
using PizzaFactory.Giuseppe;
using PizzaFactory.Infrastructure;
using PizzaFactory.Safety;
using PizzaFactory.Trattoria;
using PizzaFactory.Web;
using PizzaFactory.Web.Components;
using PizzaFactory.Web.Floor;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// The floor's event bus: what just happened, by whom, via which channel. The stage listens.
builder.Services.AddFloorEvents(builder.Configuration);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Store: real Cosmos when configured (key-less), else in-memory.
if (!string.IsNullOrWhiteSpace(builder.Configuration["Cosmos:Endpoint"]))
{
    builder.Services.AddCosmosPizzaFactoryStore(builder.Configuration);
}
else
{
    builder.Services.AddInMemoryPizzaFactoryStore();

    // In local development the MCP server keeps its own in-memory store, so an order Giuseppe
    // places there only reaches this kitchen through its floor signal.
    if (builder.Environment.IsDevelopment())
    {
        builder.Services.AdoptSignalledOrders(builder.Configuration);
    }
}

builder.Services.ReportOrdersToTheFloor();

// The Window hosts the running factory: content guard, public intake, the floor, and the live feed.
builder.Services.AddHeuristicContentGuard();
builder.Services.AddFrontOfHouse();
// How long a service runs before it closes itself. Registered BEFORE the floor and the
// dining room, whose TryAdd would otherwise pin the default — a window nobody closes is
// how this house once reported a day's takings of seventy-eight thousand euros.
builder.Services.AddSingleton(
    builder.Configuration.GetSection(ServiceWindowOptions.SectionName).Get<ServiceWindowOptions>()
    ?? new ServiceWindowOptions());

// Both sections bind from configuration, so a hosted always-on demo can be paced
// differently from a ten-minute laptop demo without a rebuild: the factory's tick
// has to keep up with the dining room's, or the queue grows all day and the reviews
// collapse honestly. Defaults are unchanged for local runs and tests.
builder.Services.AddPizzaFactoryFloor(builder.Configuration.GetSection(FactoryOptions.SectionName).Bind);

// The dining room: 17 tables, online orders, pre-orders. It trades only while a service
// window is open; the Play button and the SharePoint hero both open one.
builder.Services.AddStageDesk(builder.Configuration);
builder.Services.AddTrattoria(
    builder.Configuration.GetSection(TrattoriaOptions.SectionName).Bind,
    builder.Configuration.GetSection(ShowtimeOptions.SectionName).Bind);

// TrattoriaSoft ERP 3000: rota, absences, purchase orders with an approval gate on big
// spending, invoices (incl. the A2A supplier's paper trail), and the delivery-dock worker.
builder.Services.AddBackOffice(builder.Configuration.GetSection(BackOfficeOptions.SectionName).Bind);

// Nonna: the back office made flesh. Her belt holds rota + purchase tools and NOTHING of the
// kitchen — Giuseppe cannot touch the ledger, Nonna cannot touch the oven. She surfaces only
// in Microsoft 365 (Copilot, Teams, SharePoint) via /api/nonna; there is no Nonna UI here.
builder.Services.AddSingleton<NonnaToolSource>();
builder.Services.AddSingleton(sp =>
{
    var chat = sp.GetService<Microsoft.Extensions.AI.IChatClient>();
    return new Nonna(chat is null ? null : new GiuseppeAgent(
        chat,
        sp.GetRequiredService<IContentGuard>(),
        [sp.GetRequiredService<NonnaToolSource>()],
        logger: sp.GetService<ILogger<GiuseppeAgent>>(),
        personaOverride: Nonna.Persona(sp.GetRequiredService<TimeProvider>())));
});

// The front desk hands Giuseppe the reservations book + dining room status as chat tools.
builder.Services.AddSingleton<PizzaFactory.Giuseppe.Tools.IGiuseppeToolSource, FrontDeskToolSource>();

// The storefront concierge: SAME agent machinery, customer hat — composed with the customer
// tool belt ONLY (menu, order, reserve, status). It cannot leak the business report or touch
// the factory because those tools are not in its hands. Personas are voice; tool belts are
// authorization.
builder.Services.AddSingleton<StorefrontToolSource>();
builder.Services.AddSingleton(sp =>
{
    var chat = sp.GetService<Microsoft.Extensions.AI.IChatClient>();
    return new StorefrontConcierge(chat is null ? null : new GiuseppeAgent(
        chat,
        sp.GetRequiredService<IContentGuard>(),
        [sp.GetRequiredService<StorefrontToolSource>()],
        logger: sp.GetService<ILogger<GiuseppeAgent>>(),
        personaOverride: StorefrontConcierge.Persona(sp.GetRequiredService<TimeProvider>())));
});
builder.Services.AddSingleton<FactorySnapshotProvider>();

// The Engine Room's steering levers (sabotage, rush hour, restock) — same repos as the floor.
builder.Services.AddSingleton<DemoDirector>();

// Trust & Safety feed for the Window (Bouncer counter + escalation ticker).
builder.Services.AddSingleton<WindowEventLog>();
builder.Services.AddSingleton<WindowEscalationSink>();
builder.Services.AddSingleton<LoggingEscalationSink>();

// Self-healing supply chain when the external Supplier agent is configured (A2A, key-less).
var supplierEndpoint = builder.Configuration["Supplier:Endpoint"];
if (!string.IsNullOrWhiteSpace(supplierEndpoint))
{
    builder.Services.AddSupplierGateway(new Uri(supplierEndpoint));
    builder.Services.AddSingleton<SupplierEscalationSink>();
}

// Compose the escalation sink: log + Window ticker (+ supplier self-heal when configured).
builder.Services.AddSingleton<IEscalationSink>(sp =>
{
    var sinks = new List<IEscalationSink>
    {
        sp.GetRequiredService<LoggingEscalationSink>(),
        sp.GetRequiredService<WindowEscalationSink>(),
        sp.GetRequiredService<FloorEscalationSink>(),
    };
    if (sp.GetService<SupplierEscalationSink>() is { } supplierSink)
    {
        sinks.Add(supplierSink);
    }

    return new CompositeEscalationSink(sinks);
});

// Giuseppe (the AI concierge) when an Azure OpenAI deployment is configured (key-less).
// Config-driven: Giuseppe:FactoryMcpUrl adds ordering/stock tools, WorkIq:Mode selects
// workplace context (Rehearsal default; Live = Work IQ MCP with rehearsal fallback).
builder.Services.AddGiuseppe(builder.Configuration);

// The pro-code route: Giuseppe as a JSON API for the SPFx chat web part (guarded, rate-limited, CORS).
builder.AddGiuseppeChatApi();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.MapDefaultEndpoints();
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseAntiforgery();
app.UseFloorChannel();

app.MapGiuseppeChatApi();
app.MapNonnaApi();
app.MapTrattoriaApi();
app.MapFloorApi();
app.MapStageApi();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

/// <summary>Exposed for WebApplicationFactory in the Web tests.</summary>
public partial class Program;
