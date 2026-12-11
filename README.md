# 🍕 Copilot Pizza Factory

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![.NET Aspire](https://img.shields.io/badge/.NET_Aspire-orchestrated-6f42c1?style=flat-square)
![MCP](https://img.shields.io/badge/MCP-Model_Context_Protocol-46b3a8?style=flat-square)
![A2A](https://img.shields.io/badge/A2A-Agent_to_Agent-d8703f?style=flat-square)
![Key-less](https://img.shields.io/badge/auth-key--less_(managed_identity)-46b36a?style=flat-square)
![Tests](https://img.shields.io/badge/tests-279_incl._29_E2E-46b36a?style=flat-square)
![License: MIT](https://img.shields.io/badge/license-MIT-e0a92e?style=flat-square)

An **AI-first demo** of a pizza factory that runs itself — a "perpetuum mobile" where autonomous
agents take orders, rest dough, bake pizzas, watch stock, and reorder from an external supplier when
they run low. Humans drop in only when judgment is needed.

It's built to work on **two flight levels at once**: a *business* story (a self-running operation that
heals its own supply chain and pulls people in only when it matters) and a *technical* story (MCP tool
servers, an Agent-to-Agent supplier, Responsible-AI guardrails, a chat agent, Cosmos DB, and .NET
Aspire orchestration — all key-less). Smart, a little playful, genuinely runnable.

Built on **.NET 10**.

![The stage — a Copilot order for Anna crosses the live floor while the dining room is full](docs/images/stage.jpg)

## Run it locally (zero Azure required)

The whole factory runs in-memory with no cloud dependencies — perfect for a first look:

```bash
# The Aspire "control tower" (dashboard + all services)
dotnet run --project src/PizzaFactory.AppHost

# …or just the web app on its own
dotnet run --project src/PizzaFactory.Web
```

The home page is **the stage**: the whole house as a live isometric diorama — storeroom, kitchen,
**Asporto** (takeaway & delivery), dining room, break room and Nonna's office — drawn from the real
factory, not a simulation of it. Press **Open service** and watch it run. Then do something through
Microsoft 365 — approve Nonna's purchase order in Teams, ask Giuseppe in Copilot for pizza for
Friday's retro, file a day off in SharePoint — and the stage shows it: a banner says *who, via which
channel*, the spot where it landed lights up, and with **Director** on the camera flies there. Click
anything to inspect it.

An order placed through Microsoft 365 is **followed from the chat to the door**: the tracker pins it
(*Ordered → On the bench → In the oven → Boxed → With the courier*), the banner narrates each step,
and the order wears purple all the way — the slip on the Asporto board, a ring on the pizza, a
ribbon on the box, a pennant on the courier's Vespa. Giuseppe asks for a first name "for the big
screen", so the person in the audience who ordered sees *their* pizza move.

Stage switches: `?theme=dark|light|auto` (dark is the warm projector look; the choice is remembered),
`?quality=low` for weak laptops without a GPU.

Open **`/window`** — the full business dashboard — and press **▶ Open the floor**: a 17-table
trattoria comes to life. Parties arrive, get seated on the live floor map, order (real orders on the
real factory), wait, eat, pay, and leave star reviews in the ticker — while online orders ping in
over four channels (🌐 web · 💬 chat · 🤖 Copilot · 📞 phone) for takeaway and delivery, and
pre-orders ("10× Diavolo, Saturday 18:00, Nonna's Bingo Club") wait in the book and fire on
schedule. You can still order a pizza yourself, chat with Giuseppe (when a model is configured),
and watch the "Bouncer" block bad input. With no Azure configured it falls back gracefully —
in-memory store, Giuseppe "off the clock", no external supplier.

Then visit **`/storefront`** — the restaurant's "public" website, Trattoria Giuseppe: browse the
menu with real prices, order takeaway/delivery, reserve pizzas ahead, and chat with the storefront
concierge. Everything a customer does there lands on the house's real boards and books. (The page
plays "public": deployed, it sits behind Microsoft Entra like every other surface of this demo —
only our tenant can open it.)

Then dim the lights and open **`/cinema`** — Cinema mode, the perpetuum mobile made visible: a
projector-friendly stage where every moving dot is real work happening. Best enjoyed with the
Engine Room open on a second screen, causing trouble.

Then open **`/engine-room`** — the presenter's cockpit. A live watch-along of the whole line, a
pantry you can sabotage, a **Chaos Console** (drain the pineapple, unleash a 100-order rush hour,
reset everything), a ticker of escalations, and a **👔 Suits / 🤓 Nerds toggle** that switches every
panel's talk-track annotation between the business story and the engineering story. Break the factory
on cue; watch it heal itself.

Run the tests — including the **E2E suite**, which boots the real app and clicks through both
pages in a headless browser (ordering, chat degradation, every chaos button):

```bash
dotnet test src/PizzaFactory.sln          # unit + integration + E2E (first E2E run downloads Chromium)
dotnet test src/PizzaFactory.E2eTests     # just the browser journeys
```

---

## 🎬 The demo flow

The current golden path, about ten minutes, everything live:

1. **Open the house.** The stage is on the projector, the trattoria is between services. Press
   **Open service** — the floor wakes up, guests arrive, the oven glows, Nonna's agents start
   working. The service closes itself after fifteen minutes, so nobody has to remember.
2. **Someone in the room orders through Copilot.** Giuseppe asks for a first name for the big
   screen, places the order through the MCP server, and the stage announces it — *"2× Diavolo for
   Anna · via Copilot"*. With **Director** on, the camera flies to Asporto and the tracker follows
   the pizza to the courier.
3. **Break something.** In the **Engine Room** (second screen) drain the pineapple or unleash a rush
   hour. Procurement reorders on its own within budget; a bigger order lands on **Nonna's Desk** in
   SharePoint and *waits for a signature*. Approve it — the stage shows *via SharePoint* and the
   storeroom refills.
4. **Ask the manager's question.** "How is tonight looking at the trattoria?" in Microsoft 365
   Copilot answers with **Trattoria Command** — an app, not a wall of text.
5. **Change the room.** Flip the **Vocabulary** switch: the pineapple order becomes a requisition,
   the rota a shift roster. Same process, now it's a back office.
6. **Close service.** The takings are written to the ledger; tomorrow's report has a real subject.

## 📸 The tour

**The stage** (`/`) — the whole house, live. A Copilot order arrives: the banner says who and via
which channel, the order's spot lights up in purple, and the tracker starts following it.

![The stage — a Copilot order lands in Asporto](docs/images/stage-copilot-order.jpg)

The whole house in one view — storeroom, kitchen, Asporto, the 17-table dining room, break room and
Nonna's office along the street — and the same stage in the light theme for bright rooms
(`?theme=light`).

| Warm-dark (projector) | Light |
|---|---|
| ![The whole house, dark theme](docs/images/stage-whole-house.jpg) | ![The whole house, light theme](docs/images/stage-light.jpg) |

**Trattoria Command inside Microsoft 365 Copilot** — ask *"how is tonight looking at the trattoria?"*
and Copilot answers with an **app**: the fullscreen war room, rendered live in the chat by an SPFx
Copilot component (preview). Giuseppe's note in the header? The model wrote it on the fly.

![Trattoria Command rendered inside Microsoft 365 Copilot](docs/images/copilot-trattoria-command.png)

**Cinema mode** (`/cinema`) — the perpetuum mobile, *visible*. A wall-projectable stage where every
moving dot is real work: pizzas travel the line into a glowing oven, guests drift to their tables,
and when stock runs low you literally watch the A2A supplier's delivery arc across the room into
the refilling silo. Zero words needed — the one screen you slam in front of someone so they
instantly get what's running. *(Danke für den Wunsch, Kollege. 🎬)*

![Cinema mode — restock arcs mid-flight from the A2A supplier](docs/images/cinema.jpg)

**Nonna's Desk** — the back office, live on SharePoint: the 4 kg emergency pineapple order waiting
for a signature (the factory filed it itself and is *waiting*), the rota with tonight's cover, and
the invoice ledger where every A2A restock leaves a paper trail. Approve the order and the real
pantry refills two seconds later.

![Nonna's Desk — live approvals, rota and invoices](docs/images/nonna-desk.png)

**The Window** — the live business dashboard: the kitchen line, a 17-table dining room living its
own life, tonight's ticker, and online orders arriving over four channels.

![The Window — live business dashboard](docs/images/the-window.png)

**The War Room** — one toggle reserves the stage: every event streaming on the left, the floor
untouched in the middle, and Giuseppe reporting for duty on the right (he is summoned automatically —
a war room without the pizzaiolo is just a room).

![War Room view with the live rail and Giuseppe docked](docs/images/war-room.png)

**The Engine Room** — the presenter's cockpit: a watch-along of the whole line, a pantry you can
sabotage, and the 👔 Suits / 🤓 Nerds toggle that switches every annotation between the business
story and the engineering story.

![The Engine Room — chaos console](docs/images/engine-room.png)

**The Storefront** — Trattoria Giuseppe's "public" website: the FORNO ROSSO menu (90 seconds in
the fire, as the disciplinare demands), online ordering, reservations, and the concierge chat.

![Trattoria Giuseppe storefront](docs/images/storefront.png)

---

## 🛫 Two flight levels

The same running system tells two stories. Pick the altitude for the room in front of you — the
machinery underneath doesn't change.

| | Altitude | You'll find |
|---|---|---|
| 🛫 | **[Business](#-business-flight-level--what-the-audience-sees)** | Five demo beats and why each one lands with non-technical stakeholders |
| 🛬 | **[Technical](#-technical-flight-level--how-its-built)** | Architecture, the "see ↔ hood" bridge, and the engineering patterns worth showing |

### 🛫 Business flight level — what the audience sees

Five moments that land with non-technical stakeholders. Each is a real, live behaviour of the running
system — not a slide.

| # | Use case | What the audience sees | Why it lands |
|---|---|---|---|
| **01** | **Order & watch** | Order a pizza from a public page and watch it cross the floor in real time — your order, your name on the big screen. | The room is part of the demo. |
| **02** | **Self-healing supply chain** | A run on Hawaii pizzas drains the pineapple; the factory notices, reorders from an external supplier on its own, and keeps the line moving. | Operations that recover from disruption without a human firefight. |
| **03** | **Ask Giuseppe** | A warm AI pizzaiolo takes orders and answers questions in plain language — the friendly face over a real operation. | Natural-language access to live operations and customer service. |
| **04** | **The perpetuum mobile** | Leave it running. Dough rests, pizzas bake, stock replenishes — with nobody at the controls. | A business process that simply runs itself, around the clock. |
| **05** | **The Bouncer** | Open a public input box at a conference and trolls will come. A Responsible-AI guard blocks abuse and prompt-injection before it ever reaches the screen. | Trustworthy, compliant AI — brand-safe by design. |
| **06** | **Cater my meeting** | "Giuseppe, order pizza for Friday's retro" — he finds the meeting, counts heads, remembers the vegetarian, and places real orders. | AI that knows *your* world, not just its own menu. |
| **07** | **The prank radar** | Someone asks for 100 pizzas "lol". Giuseppe raises an eyebrow and asks for a real headcount — and the factory's ordering tool has a hard cap of its own. | AI with common sense *and* guardrails underneath it. |
| **08** | **The Engine Room** | The presenter opens a second view, drains the pineapple live, floods the floor with a lunch rush — and the factory recovers on its own, on stage. | A demo you can steer beats a demo you can only survive. |
| **09** | **The storefront** | Customers browse the menu, order delivery, and reserve on the "public" website — by form or by chatting with Giuseppe — and every action appears live on the house's boards. Ask the storefront chat for the business report: charming refusal. | One brand, two hats: the public agent physically cannot reach the back office. |
| **10** | **Dinner service** | Press ▶ Play: a 17-table floor map fills with live parties who order, dine, and leave reviews; online orders arrive over web, chat, Copilot, and phone; pre-orders fire on schedule. Reviews sour honestly when the kitchen falls behind. | The whole business on one screen — demand, operations, and customer satisfaction, causally connected. |
| **11** | **Trattoria Command in Copilot** | Ask Microsoft 365 Copilot "how is tonight looking at the trattoria?" — and instead of a wall of text, a living cockpit renders inside the chat: tables, kitchen line, revenue pace, the crystal ball. One click expands it to a fullscreen war room. *(SPFx Copilot Apps, preview)* | Nobody expects Copilot to answer with an app. The manager's whole world, without leaving the chat. |
| **12** | **Cinema mode** | A dark, wall-projectable stage where the running factory is pure motion: pizzas flow station to station, the oven glows with load, guests arrive, silos drain — and a supply drop arcs in from the external supplier agent the moment stock runs low. | Autonomy you can *see*. No slide, no narration — the process explains itself. |
| **13** | **Nonna & the back office** | The trattoria has the same "boring" processes as any corporation — and a second agent runs them. A sabotaged silo files a purchase order that WAITS for a human signature on Nonna's SharePoint desk; approve it and the real pantry refills, invoice booked. Tell her "Maria is sick tonight" and she finds qualified cover and updates the rota. | The serious layer: HR, procurement, bookkeeping — human-in-the-loop where money moves, autonomous everywhere else. |
| **14** | **From the chat to the door** | Someone in the audience orders through Copilot; their first name appears on the big screen, and the camera follows *their* pizza from the bench through the oven into a box and onto a courier's Vespa. | The proof that the chat really moved the business — visible to the back row. |

### 🛬 Technical flight level — how it's built

.NET 10, orchestrated by Aspire. Agents collaborate over open protocols (MCP & A2A); the cloud is
config-driven and key-less, so the whole thing also runs fully in-memory with zero Azure.

```mermaid
graph TD
  classDef biz fill:#e0a92e22,stroke:#e0a92e,stroke-width:2px;
  classDef tech fill:#46b3a822,stroke:#46b3a8,stroke-width:2px;
  classDef warm fill:#d8703f22,stroke:#d8703f,stroke-width:2px;
  classDef data fill:#97a8bc22,stroke:#97a8bc,stroke-width:1.5px;

  STAGE["The Stage — live 3D floor (three.js) + floor event bus"]:::biz
  WIN["The Window — Blazor live dashboard"]:::biz
  TRAT["Trattoria — 17-table dining sim + online orders + pre-orders"]:::biz
  ENG["The Engine Room — presenter cockpit + chaos console"]:::biz
  subgraph FLOOR["Autonomous Floor — perpetuum mobile"]
    DM["Dough Master"]:::tech
    PZ["Pizzaiolo"]:::tech
    PR["Procurement"]:::tech
    CW["Crisis Watch"]:::tech
  end
  GIU["Giuseppe — AI concierge"]:::warm
  GUARD["Content Guard — Content Safety + Prompt Shields"]:::warm
  MCP["MCP Server — 9 tools"]:::tech
  SUP["External Supplier — A2A agent"]:::warm
  DB[("Cosmos DB / in-memory")]:::data
  ASP["Aspire — orchestration + OpenTelemetry"]:::data

  WIQ["Microsoft Work IQ — M365 context (MCP)"]:::warm

  WIN --> FLOOR
  FLOOR -->|"floor events: who · channel · what · where"| STAGE
  MCP -->|"/api/floor/signal"| STAGE
  TRAT -->|"real orders (dine-in, takeaway, delivery, planned)"| FLOOR
  ENG -->|"sabotage / rush hour / bus tour"| FLOOR
  WIN -->|"guarded chat"| GIU
  WIN -->|"moderate input"| GUARD
  GIU -->|"tool calls"| MCP
  GIU -->|"meetings + calendar"| WIQ
  GIU --> GUARD
  FLOOR --> DB
  MCP --> DB
  CW -->|"low stock - A2A"| SUP
  SUP -->|"restock"| FLOOR
  ASP -.-> WIN
  ASP -.-> MCP
  ASP -.-> SUP
```

**What you see ↔ what's actually happening** — the bridge a presenter walks during the demo:

| What the audience sees | What's actually happening |
|---|---|
| A Copilot order is announced on the stage and followed to the courier | The MCP server signals `/api/floor/signal`; the channel comes from the caller's token (Copilot) or the `X-PizzaFactory-Channel` header; the stage gets typed floor events plus a snapshot twice a second over its Blazor circuit |
| A pizza is ordered and crosses the floor live | Blazor Server circuit re-renders a `FactorySnapshotProvider` polled over the repositories |
| The factory runs with nobody touching it | Autonomous `BackgroundService` loops (Dough Master / Pizzaiolo / Procurement) ticked on a `TimeProvider` |
| "We're low on pineapple" → reordered automatically | `CrisisWatch` raises an escalation → `ISupplierGateway` calls the external **A2A** agent → stock refilled |
| You chat with Giuseppe | Custom-engine agent on Azure OpenAI `gpt-5.2-chat`, every message content-guarded first |
| Trolls get blocked, a counter ticks | Azure AI Content Safety + Prompt Shields behind one `IContentGuard` seam |
| "How's the line doing?" | `station_status` tool answered over the **Model Context Protocol** (Streamable HTTP) |
| It's all in the cloud, yet no passwords anywhere | Managed identity / `DefaultAzureCredential` — zero keys in source |
| "Order pizza for Friday's retro" just… works | A `Microsoft.Extensions.AI` function-calling loop over **two MCP servers at once** — our factory tools and Microsoft's **Work IQ** (live M365 calendar) — with a deterministic rehearsal fallback so the demo can't die on stage |
| 100-pizza prank gets an eyebrow, not an invoice | Persona-level prank radar **plus** a hard `create_order` cap at the MCP boundary — defense in depth, with jokes |
| The presenter breaks the factory and it heals | Engine Room chaos buttons drive `DemoDirector` against the **same repositories** the autonomous floor runs on — real sabotage, real recovery |
| Tables fill, guests dine, reviews roll in | `MaitreD`/`OnlineOrderDesk`/`PreOrderBook` step on a `TimeProvider` and place **real orders**; the new `Expeditor` station completes tickets when every pizza is out of the oven |
| A slow kitchen earns one-star reviews | Feedback stars derive from actual food wait time — sabotage the pantry and watch satisfaction drop, causally |
| "Giuseppe, book 10 Diavolo for Saturday 18:00" | The trattoria's front desk hands the agent its reservations book as tools (`list_pre_orders`, `book_pre_order`, `dining_room_status`) — the booking lands in the same `PreOrderBook` the UI shows |
| "Status report — how are we doing tonight?" | The `Bookkeeper` aggregates the REAL order stream (revenue via a price list, channels, top seller, guests, stars) plus an honest pace projection and a seeded 7-day ledger for "versus a typical Tuesday" — Giuseppe narrates it like a proud owner |
| "What will go wrong soon?" | `forecast_risks` cross-references stock against committed demand (open orders + reservations firing within 3h), the dough buffer, and seating pressure — severity-ranked risks with the arithmetic behind each, and Giuseppe adds a mitigation per risk |
| The storefront chat can't leak the ledger | **One brain, two hats**: the same `GiuseppeAgent` machinery runs twice — the house instance with the full tool belt, the storefront instance with customer tools only (`browse_menu`, `place_online_order`, `book_reservation`, `check_order_status`). Personas are voice; **tool belts are authorization** — prompt injection can't call a tool that isn't there |

**Engineering patterns worth showing:**

- **Key-less everywhere** — no secrets in source; managed identity / `DefaultAzureCredential` for Cosmos, Content Safety, and Azure OpenAI alike.
- **MCP tool server (GA)** — 9 tools over Streamable HTTP, verified end-to-end with a real MCP client; driveable by Copilot, agents, or dev tools.
- **Agent-to-Agent supplier (preview)** — a separate service publishes an A2A agent card; the factory negotiates restock behind an `ISupplierGateway` seam.
- **Guardrail as a seam** — one `IContentGuard`; swap the offline heuristic for cloud Content Safety + Prompt Shields by config. Fails closed.
- **Autonomous loops on `TimeProvider`** — `StepAsync(now)` instead of wall-clock timers, so the factory's behaviour is deterministic in tests.
- **Swappable persistence** — repository interfaces with in-memory *and* Cosmos implementations; flip one DI line, runs cloud-free for local dev.
- **One brain, two hats** — per-surface agent instances share the machinery but get least-privilege tool belts; authorization lives in the tool layer, never in the prompt. Auth (Entra at the front door) decides who reaches which surface; composition decides what each surface can ever do.
- **One agent, two MCP servers** — Giuseppe's `Microsoft.Extensions.AI` tool loop mixes our factory MCP tools with Microsoft's Work IQ MCP tools in a single conversation turn; `McpClientTool` *is* an `AIFunction`, so there's zero glue code. Every tool source degrades gracefully on failure.
- **Steerable demo, honest data** — the Engine Room's `DemoDirector` sabotages and floods through the same repositories the floor runs on. No mock switches: what the audience watches recover is the real system recovering.
- **Tested & live-verified** — 279 tests incl. 29 Playwright E2E browser journeys (the stage among them: banners, following an order, Open service); Cosmos, Content Safety, Giuseppe, and the full Friday-retro flow each have env-gated integration tests that prove the real services.

## What's inside

| Project | What it shows |
|---|---|
| `PizzaFactory.Domain` | The pizza domain — recipes, ingredients, immutable `Order`/`Pizza`/`Stock`/`Dough` + state machines. Persistence-agnostic. |
| `PizzaFactory.Infrastructure` | Repositories: in-memory **and** Cosmos DB (key-less, `DefaultAzureCredential`). |
| `PizzaFactory.Factory` | The **perpetuum mobile** — Dough Master / Pizzaiolo / Procurement background loops, `CrisisWatch`, and the self-healing supplier path. |
| `PizzaFactory.Mcp` | A **Model Context Protocol** server (Streamable HTTP) exposing 9 tools over the factory (orders, inventory, recipes, live telemetry). |
| `PizzaFactory.Safety` | **Responsible-AI guardrail** — offline heuristic + Azure AI Content Safety & Prompt Shields, behind one interface. |
| `PizzaFactory.FrontOfHouse` | Public guest intake — auto pseudonyms (zero-PII), moderation, an ordering **kill-switch**. |
| `PizzaFactory.BackOffice` | **TrattoriaSoft ERP 3000** — the mimicked legacy vendor: staff roster + certifications, shift rota, absences and rule-based cover, purchase orders with an approval gate on big spending, invoices (incl. the A2A supplier's paper trail). Run by **Nonna**, who lives only in M365. |
| `PizzaFactory.Trattoria` | The **dining room simulation** — 17-table floor plan, maître d' (arrivals → seating → orders → reviews), online order desk (web/chat/Copilot/phone, takeaway/delivery), and the pre-order book. |
| `PizzaFactory.Giuseppe` | The **AI concierge** — a guarded, tool-calling agent (`Microsoft.Extensions.AI`) that consumes the factory MCP server *and* Microsoft's **Work IQ** MCP server, caters meetings, and doesn't fall for pizza pranks. |
| `PizzaFactory.GiuseppeBot` | Giuseppe in **Microsoft Teams** — a Microsoft 365 Agents SDK host over the Bot Framework, key-less (managed identity). |
| `GiuseppeCopilotAgent` | **Giuseppe Catering (Lab)** — a wiqd-scaffolded declarative agent + MCP connector experiment for M365 Copilot (Friday-retro catering). |
| `NonnaCopilotApp` | **Nonna — Back Office** in M365 Copilot (SPFx 1.24 **preview**): her desk rendered live in the chat — rota with open seats, approvals, the books. One declarative agent per sppkg, so the second persona gets her own package. |
| `GiuseppeCopilotApp` | **Trattoria Command** — a SharePoint Copilot App (SPFx 1.24 **preview**): one `.sppkg`, four surfaces — the Copilot agent cockpit, the same cockpit + menu + reserve-ahead as SharePoint web parts, and a Viva Connections card. One UX, everywhere. |
| `PizzaFactory.Supplier` | An **external Agent-to-Agent (A2A)** supplier — publishes an agent card and fulfils restock requests. |
| `PizzaFactory.Web` | The **stage** (`/`, live 3D floor fed by a floor event bus + snapshot, with channel attribution for Copilot/Teams/SharePoint actions), the **"Window"** (`/window`, live dashboard) + the **"Engine Room"** (presenter cockpit: watch-along, chaos console, Suits/Nerds talk track). Hosts the running factory. |
| `PizzaFactory.Stage` | **Voice from the stage** — speech-to-text (Azure AI Speech fast transcription), an order reader (model first, heuristic fallback), the content guard, and the room photo turned into a headcount and a postcard. |
| `PizzaFactory.StageDoor` | The **stage door** — an Azure Function (a minimal ASP.NET API as custom handler, key-protected, rate-limited) that an iOS Shortcut posts the recording or the room photo to. Answers with the sentence Siri speaks back. |
| `PizzaFactory.E2eTests` | **Playwright browser journeys** — boots the real app and walks the demo workflows: order, chat (incl. graceful failure), every chaos lever. |
| `PizzaFactory.AppHost` / `ServiceDefaults` | **.NET Aspire** orchestration + OpenTelemetry. |

## 🎭 The stage: what happens in Microsoft 365 shows up on the floor

Every change on the floor is a typed **floor event** — *who* (an agent or a role, never a
person's name), *via which channel* (Copilot, Teams, SharePoint, Web, the presenter, or the agents
on their own), *what*, and *where*. The stage gets a snapshot twice a second and every event the
moment it happens, over its Blazor circuit.

How a channel is known:

| Surface | How it says so |
|---|---|
| SharePoint web parts / Teams tabs / the Copilot component | `X-PizzaFactory-Channel` header from `FactoryHttp` (`sharepoint`, `teams` when hosted as a tab, `copilot`) |
| Giuseppe in M365 Copilot (MCP) | recognised by its token: Copilot plugins get theirs from the Microsoft Enterprise token store (`ab3be6b7-…`), which Easy Auth passes on in `X-MS-CLIENT-PRINCIPAL`. The plugin cannot add headers, and its SSO registration pins the URL to `/mcp`, so a separate route is not an option |
| Giuseppe in Teams (bot) | `Giuseppe:Channel = teams`, forwarded as the header to the MCP server |
| Giuseppe in the SharePoint chat | the live request's channel is passed on to the MCP server per call |

The header is a label for the stage, not a credential: only the outward-facing surfaces are
accepted, and nobody can claim to be the presenter. When Giuseppe orders through the MCP server
(a separate process), the server tells the web app at **`/api/floor/signal`** — best effort, two
second fuse; the order stands even if the stage is down. In Azure set `Floor__SignalUrl` (the web
app's `/api/floor/signal`) and `Floor__SignalScope` (`api://<appId>/.default`) on the MCP function
app, and `Floor__SignalCallerId` (that function's managed-identity object id) on the web app — Easy
Auth only proves "signed in to the tenant", this narrows the signal to the MCP server. A signal can
announce an order, never create one; only local development, where the MCP server keeps its own
in-memory store, adopts unknown orders. Aspire wires the URL locally.

## 🎙️ Voice from the stage: an iOS Shortcut orders the pizza

The live opener: the presenter asks someone in the room for a first name and a pizza, says it
into the phone, and the stage takes over. No app on the phone, just a Shortcut on the Action
button.

```
iPhone Shortcut ──audio──▶ StageDoor (Azure Function) ──▶ Speech: transcribe
      ▲                         │                        ──▶ Content guard
      │  "Angekommen: zwei      │                        ──▶ Order reader: who, which pizza, how many
      │   Hawaii für Stefan."   ▼
      └──── { "say": … } ◀── order placed ──▶ floor signal ──▶ stage: name, stopwatch, oven, Vespa
                                                            ──▶ M365 Copilot: Giuseppe shows it as a card
```

1. **The Shortcut** records audio and POSTs the file as the raw body to `/api/stage/voice`, with
   the function key and an `X-Idempotency-Key` (current date and time) as headers. It reads `say`
   from the JSON answer and speaks it. That's four actions: *Record Audio → Get Contents of URL →
   Get Dictionary Value → Speak Text*. A second Shortcut posts a photo of the room to
   `/api/stage/photo` (converted to JPEG, metadata stripped, 1536 px wide).
2. **The stage door** (`PizzaFactory.StageDoor`, `Program.cs`) accepts raw bodies or a form,
   caps size, rate-limits per hour and hands over to `StageIntake`.
3. **`StageIntake.AcceptVoiceAsync`** (`PizzaFactory.Stage/Intake.cs`) cues the stage at once
   ("Giuseppe is listening"), transcribes with Azure AI Speech fast transcription, runs the
   sentence past the content guard, reads the order (`ModelOrderReader` with
   `HeuristicOrderReader` as fallback, first names only), places it as a stage order and sends a
   floor signal. The same idempotency key twice bakes nothing twice.
4. **The stage** (`PizzaFactory.Web`) picks the order up from the signal and lets it overtake the
   kitchen: ticket, bench, oven, box, courier, about 47 seconds from the sentence to the Vespa.
5. **Copilot**: the MCP tool `get_stage_orders` (`PizzaFactory.Mcp/Tools/StageTools.cs`) returns
   the last stage order as a card with the room photo, the name, the pizza and the seconds.

Everything runs key-less towards Azure (managed identity for Speech, OpenAI, Blob, Cosmos); the
only secret is the function key, and it lives in the Shortcut on the phone, never in the repo.
Recordings and photos expire after seven days. Try it without a phone:

```bash
say -v Anna -o maria.aiff "Die Maria hätte gern eine Diavolo." && afconvert -f m4af -d aac maria.aiff maria.m4a
curl -sS -X POST https://<your-stage-door>/api/stage/voice \
  -H "x-functions-key: $KEY" -H "X-Stage-Event: rehearsal" -H "X-Idempotency-Key: $(date +%s)" \
  --data-binary @maria.m4a
```

## 🔀 The story, and the process

The trattoria is a hook. Underneath it, the things Nonna runs — a shift roster,
absence requests, requisitions against a budget, an invoice ledger — are the same
processes a staffing or procurement lead runs, wearing different words. Both the
hero and the Back Office web part carry a **Vocabulary** switch in their settings:
flip it and "the pineapple order" becomes a requisition, "the rota" becomes a
shift roster, "between services" becomes outside operating hours. Nothing behind
it changes, which is the whole claim — if a word list turns this into a back
office, it always was one.

Two processes carry that weight, and both are decisions rather than displays:

**Time off.** A request arrives and the house works out who could cover it
*before* anyone is asked to decide, so a manager sees "Maria asks for Friday
dinner — Rosa and Elena can cover" rather than a yes/no with no information in
it. Filing changes nothing; approving is the only step that moves the roster.
That separation is what makes an approval mean something. When nobody qualified
is free it says so plainly, and approving still grants the day and leaves the
shift visibly open — the alternative is a roster that lies.

**Requisitions against a budget.** Three rules decide, in this order: money, then
authority, then autonomy. Within the limit the system acts alone. Over the limit
it waits for a signature. Over *budget* it is refused outright and offers no
approve button at all, because a signature cannot conjure funds. Orders awaiting
a signature count as committed, since a requisition on somebody's desk is money
you have very nearly spent.

Every decision explains itself with the arithmetic in it — *"€8.90 for 1000g of
Mozzarella would breach August 2026: €1.80 left of €5.00. Needs a budget decision,
not a signature."* "Computer says no" is not a process.

## ⏱️ Services, not days

The house only trades inside a **service window**. Between services nothing ticks,
nothing accrues and nothing costs: the pantry is stocked, the diary is full of
upcoming reservations, and the last service's takings stand. Opening one starts
the real system for fifteen minutes and then it closes itself, because the thing
most likely to happen after a demo is that everyone walks away from it.

Closing totals the takings once and writes them to the ledger, so the seven-day
history prefers days the house really traded and falls back to a seeded backstory
only where it has none. Reporting finally has a subject.

Open a service from the dashboard's play button or the button on the SharePoint
hero, which counts down the minutes left.

## 🧩 The Microsoft 365 side

Half of this demo does not live in the repo — it lives in a tenant. Two SPFx
packages, two declarative agents, a SharePoint site, an Entra app and a handful
of Azure resources. This is what they are and how to recreate them.

> Everything sits behind Microsoft Entra. There is no anonymous route into any
> surface, including the APIs.

### What gets deployed

**`giuseppe-copilot-app`** — one package, nine components:

| Component | What it is |
|---|---|
| **Trattoria Hero (live)** | The FORNO ROSSO front door: the headline over a charred oven glow, with tonight's real service state, tables, orders and revenue read live from the factory. |
| **Trattoria Command** | The manager's cockpit — tonight, the business report, the crystal ball, the reservation book. |
| **Ask Giuseppe (live)** | The real tool-calling agent on a SharePoint page, wearing the staff belt. |
| **Ask Nonna (live)** | The same machinery with the back-office belt only. |
| **Nonna's Desk (live)** | Pending purchase orders with working approve/reject buttons, the rota, the invoices. Approving refills the factory's actual pantry. |
| **Trattoria Menu** | The house menu with availability badges derived from the live pantry. |
| **Trattoria Reserve Ahead** | The pre-order book, bookable. |
| *Copilot component* | Trattoria Command rendered inside Microsoft 365 Copilot. |
| *Viva Connections card* | "Tonight at the trattoria". |

**`nonna-copilot-app`** — Nonna's desk as a Copilot component, plus her
declarative agent. A second package because the SPFx toolchain allows **one
declarative agent per `.sppkg`** and fails the build on two.

Both packages ship with `webApiPermissionRequests` for the factory's API, and
every surface reads it through `AadHttpClient` — the signed-in user's SharePoint
identity, traded for a token with the factory's audience. Nothing is anonymous
and nothing holds a key.

### Recreating it in your own tenant

1. Provision the Azure side (Cosmos, Content Safety, a managed identity, an
   App Service for `PizzaFactory.Web`). The factory runs its own background
   loops, so it wants **always-on** — scale-to-zero stops the perpetuum mobile.
2. Register one Entra app for the front door: single tenant, `api://<appId>`,
   one delegated scope `access_as_user`. No roles — the requirement is "signed
   in to this tenant", not "holds a permission".
3. Turn on App Service built-in authentication against it, and put CORS at the
   **App Service** level rather than in the app.
4. Point `factoryApi.ts` in each package at your host and app id — one constant
   per package — and rebuild.
5. Upload both `.sppkg`, tick **Enable this app and add it to all sites**, and
   choose **Sync to Teams**.
   Giuseppe Catering asks for a first name "for the big screen" before ordering;
   the stage shows it after the bouncer has checked it.
6. Approve the API access request in the SharePoint admin centre.

Steps 5 and 6 are the irreducibly manual ones. Everything else is scriptable.

### Four things that will cost you an afternoon

**A Graph-level permission grant is not enough.** `AadHttpClient` resolves its
resource through *SharePoint's own* API-access store. A grant created with
`POST /v1.0/oauth2PermissionGrants` appears in Graph, passes every check you are
likely to run, and `m365 spo serviceprincipal grant list` still will not show it.
The web parts then fail to get a token — and because every live service falls
back to rehearsal data, the page looks perfectly healthy. Plausible numbers, no
error, no clue. Grant it through the admin centre instead. (The tell in this
demo: rehearsal stock lists **Dough**; the live API only ever reports **Flour**.)

**The declarative agent only reaches the agent catalog via "Sync to Teams".**
Uploading the `.sppkg` and deploying it is not enough, and `m365 spo app add` /
`app deploy` do not perform the sync. There is no automated route:
`SyncSolutionToTeams` over REST refuses non-first-party clients, and the merged
agent zip cannot be sideloaded directly because only the app-catalog sync
substitutes the MCP URL placeholder inside it.

**The Copilot manifest version is not the solution version.** They drift, and
Copilot keys off the manifest. Change `declarativeAgent.json` and you must bump
`copilot/manifest.json` too, or Copilot keeps serving the old agent.

**Easy Auth's `allowedApplications` must not be an empty array.** Empty means
*deny*, and you get a 403 for a token that is otherwise perfect. Omitting the
property is usually the better answer than listing callers — a single-tenant app
plus one allowed audience is already a tight gate, and the list has to name an
exact client principal (see below).

**Changes to the auth settings need a site restart.** Until then the middleware
keeps enforcing the previous policy, which looks precisely like a permission
problem and will send you hunting in the wrong place.

**The SSO registration must match the plugin URL exactly — and the Developer Portal
keeps whitespace.** Copilot refuses to fetch a token when the registration's base
URL differs from the MCP server URL in the plugin, and says so only in the agent's
debug info (`-developer on` in the chat): `TokenFetchFailed: The base URL in your
authentication configuration does not match the server URL`. Ours carried a
trailing space for weeks; Giuseppe just answered with nothing. When an agent's
reply stays blank, turn on developer mode first.

**And there are two principals with nearly the same name.** SPFx tokens come from
**SharePoint Online Web Client Extensibility** — not from *SharePoint Online
Client Extensibility Web Application Principal*, which is a different object.
Approving through the admin centre picks the right one for you; hand-granting
through Graph is how you pick the wrong one and then spend an afternoon
wondering why a permission that plainly exists does nothing.

## The look: FORNO ROSSO

The design language is the glow of the wood fire: molten tomato **red is the hero** — embers,
sauce, the heat of the oven — burning over warm charred surfaces, with flour-dusted creams,
crust gold for highlights, and basil in whispers. Type is **Fraunces** (the artisanal-food display serif, bundled locally,
OFL) over **Karla** for UI. The storefront wears the night; the back of house wears the
flour bench — one brand, two rooms, one CSS token system (`wwwroot/app.css`). Details that
matter: dot-leader menu lines like a Florentine print shop, an ember-pulse on cooking
orders, grain texture over the char, and a staggered hero reveal.

## The tech, in one breath

.NET 10 · .NET Aspire · Blazor (interactive Server) · a live restaurant floor simulation · Azure Cosmos DB · Model Context Protocol (MCP) ·
Agent-to-Agent (A2A) · `Microsoft.Extensions.AI` function calling · Microsoft **Work IQ** (M365 context
over MCP) · Microsoft 365 Agents SDK (Teams) · M365 Copilot declarative agent (built with `wiqd`) ·
Azure AI Content Safety + Prompt Shields · Azure OpenAI · **key-less throughout** (managed identity /
`az login`, no secrets in source) · three.js stage (vendored, no CDN) · 279 tests incl. Playwright E2E.

## Optional: run on Azure (key-less)

Everything cloud-bound is config-driven and authenticated with managed identity — **no keys**. Set any
of these (e.g. via environment or the Aspire AppHost) to light up the real services; leave them unset
to stay fully local:

| Setting | Enables |
|---|---|
| `Cosmos:Endpoint` | Persist to Azure Cosmos DB instead of in-memory |
| `ContentSafety:Endpoint` | Cloud moderation + Prompt Shields (vs. the offline heuristic) |
| `Giuseppe:Endpoint` + `Giuseppe:Deployment` | Giuseppe on an Azure OpenAI deployment |
| `Supplier:Endpoint` | The external A2A supplier for self-healing restock |

## License

[MIT](LICENSE).
