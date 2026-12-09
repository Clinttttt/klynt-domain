<p align="center">
  <img src="assets/logo.svg" width="130" alt="Klynt logo">
</p>

<h1 align="center">Klynt</h1>

<p align="center">
  <em>House rules for AI coding agents.</em>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/works%20with-Claude%20Code%20%7C%20Codex-0891b2?style=flat-square" alt="Works with Claude Code and Codex">
  <img src="https://img.shields.io/badge/.NET-10-0891b2?style=flat-square" alt=".NET 10">
  <img src="https://img.shields.io/badge/platform-Windows-0891b2?style=flat-square" alt="Windows">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-0891b2?style=flat-square" alt="MIT license"></a>
</p>

<p align="center">
  <a href="#before--after">Before / after</a> &middot;
  <a href="#install">Install</a> &middot;
  <a href="#use">Use</a> &middot;
  <a href="#how-it-works">How it works</a> &middot;
  <a href="#whats-inside">What's inside</a>
</p>

---

An AI agent can write code that works today and is hard to change tomorrow: rules buried in endpoints, a new structure in every feature, "done" without a test.

Klynt gives the agent one set of house rules: **where code goes, how much checking a change needs, and what counts as done.** It is Markdown rules, C# templates and architecture tests. C# and .NET come first; PostgreSQL, Angular and React are covered too.

## Before / after

You ask for a "cancel order" endpoint. A typical first answer:

```csharp
app.MapPost("/api/orders/{id}/cancel", async (Guid id, AppDbContext db) =>
{
    var order = await db.Orders.FindAsync(id);
    if (order is null) return Results.NotFound();
    if (order.Status == OrderStatus.Cancelled) return Results.BadRequest("Already cancelled");

    order.Status = OrderStatus.Cancelled;
    await db.SaveChangesAsync();
    return Results.Ok(order);
});
```

It runs. But any caller can cancel anyone's order, the business rule is stuck in a route, and the response exposes the database entity.

With Klynt, the same feature is one folder with one job per file:

```text
Features/Orders/Cancel/
├── Command.cs     the input, plain values
├── Endpoint.cs    HTTP only
└── Handler.cs     the use case, limited to the signed-in user's orders
```

```csharp
// Endpoint.cs
app.MapPost("/api/orders/{id:guid}/cancel",
    async (Guid id, Handler handler, CancellationToken ct) =>
        (await handler.Handle(new Command(id), ct)).ToHttpResult())
   .Produces(204).ProducesProblem(404).ProducesProblem(409);

// Domain/Order.cs: the rule lives in the entity
public Result Cancel(DateTimeOffset now)
{
    if (Status == OrderStatus.Cancelled) return OrderErrors.AlreadyCancelled;

    Status = OrderStatus.Cancelled;
    CancelledAt = now;
    return Result.Success();
}
```

The full example is in [Code structure](Klynt%20Architecture/code-structure.md#one-use-case).

## Install

Once per computer, in PowerShell:

```powershell
npm install -g --allow-git=root github:Clinttttt/klynt-domain
```

This adds the `klynt` command. `--allow-git=root` lets npm 12 and later install from GitHub.

If Windows answers that running scripts is disabled, allow local scripts once, then try again:

```powershell
Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
```

**Needs:** Windows, [Node.js](https://nodejs.org), Git, and Claude Code or Codex. The .NET starter also needs the .NET 10 SDK, and Docker for its tests.

## Use

Open a new terminal in a project:

```powershell
klynt install both auto
```

Start a new agent session. From then on the agent loads the rules by itself when it works on code.

| Command | Does |
| --- | --- |
| `klynt install both auto` | adds Klynt for Claude Code and Codex (or only `claude`, or only `codex`) |
| `klynt manual` | loads the rules only when you type `/klynt` (Codex: `$klynt`) |
| `klynt auto` | back to automatic |
| `klynt status` | shows what is installed here |
| `klynt remove` | removes it |

The installer refuses to overwrite or delete skill files you have edited.

**Start a new .NET API** in an empty folder, with one example feature, PostgreSQL, JWT authentication and tests:

```powershell
& "$(npm root -g)\klynt\Klynt Architecture\starter\New-KlyntApi.ps1" -Name Todo.Api
```

**Update:** run the install command again, then `klynt install both auto` in your projects.

**Remove from this computer:** `klynt remove` in your projects, then `npm uninstall -g klynt`.

## How it works

1. **One short skill, always the same.** [The rules](klynt%20Agent/integration/templates/engineering-judgment/SKILL.md) are under 1,000 words: look first, pick the depth, put code where it belongs, prove it works.
2. **Details only when needed.** The skill points to one file per topic. A database task reads the PostgreSQL file; a React task never does.
3. **Checks before prose.** [Architecture tests](Klynt%20Architecture/verification/VERIFICATION.md) fail when an endpoint touches the database or one feature reaches into another. A test cannot be forgotten; a paragraph can.
4. **Your project wins.** Instructions in the project's own `AGENTS.md` or `CLAUDE.md` override Klynt.

## What's inside

| Topic | Covers |
| --- | --- |
| **Architecture** | |
| [Code structure](Klynt%20Architecture/code-structure.md) | where code goes, the .NET API layout, Minimal APIs or controllers, templates |
| [Architecture](Klynt%20Architecture/ARCHITECTURE.md) | monolith or services, layers, domain modeling |
| [Integration patterns](Klynt%20Architecture/integration-patterns.md) | remote calls, retries, events, outbox, saga |
| [Enforcement](Klynt%20Architecture/verification/VERIFICATION.md) | architecture tests, analyzers, dependency checks |
| [ADR template](Klynt%20Architecture/decisions/adr-template.md) | recording a decision that is costly to reverse |
| **Stacks** | |
| [.NET](klynt%20Agent/stacks/dotnet/dotnet.md) | EF Core, DI, async, errors, validation, security, testing, logging |
| [WPF](klynt%20Agent/stacks/dotnet/wpf.md) | desktop apps |
| [PostgreSQL](klynt%20Agent/stacks/database/postgresql.md) | schema, indexes, locking, safe migrations, PostGIS, Drizzle |
| [Web](klynt%20Agent/stacks/web/web.md) | API contract, browser sign-in, security, frontend structure |
| [Angular](klynt%20Agent/stacks/web/angular.md) | Angular 22 |
| [React and Next.js](klynt%20Agent/stacks/web/react.md) | React 19, Next.js 16, Vite |
| **Ways of working** | |
| [Workflows](Klynt%20Mode/MODE.md) | explore, design, diagnose, refactor, review, verify, optimize, ship |
| [Trust model](klynt%20Agent/core/trust-model.md) | what counts as evidence; what to do when an agent repeats a mistake |
| [Project context](klynt%20Agent/core/project-context.md) | project notes and handoffs |
| [Writing conventions](klynt%20Agent/core/writing-conventions.md) | docs, ADRs, editing Klynt |
| [Philosophy](klynt%20Agent/core/philosophy.md) | the principles behind it |
| [Installer details](klynt%20Agent/integration/INTEGRATION.md) | what the installer writes, agents without skills, its tests |

## Changing Klynt

Clone it and run setup, so `klynt` uses your copy:

```powershell
git clone https://github.com/Clinttttt/klynt-domain.git "C:\Klynt Domain"
& "C:\Klynt Domain\setup.ps1"
```

Any folder works; run setup again if you move it. Klynt grows only when a real mistake repeats and no check can catch it.

## Credits

Made by [Clint](https://github.com/Clinttttt). The trust model draws on Lauren Tan's public talks about agent-written code; Klynt is an independent adaptation.

## License

[MIT](LICENSE)
