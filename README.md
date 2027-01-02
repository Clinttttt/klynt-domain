<p align="center">
  <img src="assets/banner.webp" width="100%" alt="Klynt. Engineering toward Formal Verification. Evolving into a deterministic software factory.">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Claude_Code-0e7490?style=flat-square" alt="Claude Code">
  <img src="https://img.shields.io/badge/Codex-0e7490?style=flat-square" alt="Codex">
  <img src="https://img.shields.io/badge/.NET_11-0e7490?style=flat-square" alt=".NET 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-0e7490?style=flat-square&labelColor=164e63" alt="MIT license"></a>
</p>

<p align="center">
  <strong>Deterministic checks today. Formal verification is the goal.</strong><br>
  Every result is reported as passed, failed or not run.
</p>

<p align="center">
  <a href="#get-started"><strong>Get started</strong></a> &nbsp;&middot;&nbsp;
  <a href="#the-difference">The difference</a> &nbsp;&middot;&nbsp;
  <a href="#whats-covered">What's covered</a> &nbsp;&middot;&nbsp;
  <a href="docs/install.md">Documentation</a>
</p>

## Why Klynt

<table>
  <tr>
    <td width="50%" valign="top">
      <h3>Consistent architecture</h3>
      <p>Every feature follows the same structure, so your codebase stays easy to read and safe to change.</p>
    </td>
    <td width="50%" valign="top">
      <h3>Enforced, not suggested</h3>
      <p>Architecture tests fail when code lands in the wrong place. Quality doesn't depend on the AI remembering.</p>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <h3>Verified before done</h3>
      <p>Riskier changes get deeper checks, and every result is reported honestly: passed, failed or not run.</p>
    </td>
    <td width="50%" valign="top">
      <h3>Light on tokens</h3>
      <p>One short skill guides every task. Detailed guides load only when the work calls for them.</p>
    </td>
  </tr>
</table>

## The difference

> *"Add an endpoint to cancel an order."*

| | Typical AI code | With Klynt |
| :--- | :--- | :--- |
| **Structure** | Everything in one route | Endpoint, use case and domain, each with one job |
| **Security** | Anyone can cancel any order | Only the owner can cancel it |
| **Business rules** | Buried in the route | In the domain, easy to test |
| **Errors** | Different in every endpoint | One standard format |
| **Tests** | Often skipped | Required before it's done |

[See the code &rarr;](docs/architecture/backend/dotnet-api.md#one-use-case)

## Get started

**1. Install Klynt** (Windows, with Node.js and Git)

```powershell
npm install -g --allow-git=root github:Clinttttt/klynt-domain
```

**2. Add it to your project**

```powershell
klynt install both auto
```

**3. Start a new Claude Code or Codex session.** Klynt loads automatically when you work on code.

Updates, commands and the .NET starter are in the [documentation](docs/install.md).

## What's covered

| Area | Guides |
| :--- | :--- |
| **Architecture** | [Code structure](docs/architecture/code-structure.md) &middot; [.NET API](docs/architecture/backend/dotnet-api.md) &middot; [.NET sign-in](docs/architecture/backend/dotnet-sign-in.md) &middot; [.NET events](docs/architecture/backend/dotnet-events.md) &middot; [Large file import](docs/architecture/patterns/file-import.md) &middot; [Desktop](docs/architecture/desktop/wpf.md) &middot; [Scaling](docs/architecture/scaling.md) &middot; [System design](docs/architecture/system-design.md) &middot; [Integration patterns](docs/architecture/patterns/integration.md) &middot; [Architecture tests](docs/verification/checks.md) |
| **Backend** | [.NET](docs/stacks/backend/dotnet.md) &middot; [PostgreSQL](docs/stacks/databases/postgresql.md) |
| **Web and desktop** | [Web](docs/stacks/frontend/web.md) &middot; [API contracts](docs/concerns/api-contracts.md) &middot; [Frontend structure](docs/architecture/web/frontend.md) &middot; [Browser tests](docs/verification/web.md) &middot; [Angular](docs/stacks/frontend/angular.md) &middot; [React and Next.js](docs/stacks/frontend/react.md) &middot; [WPF](docs/stacks/desktop/wpf.md) |
| **Workflow** | [Ways of working](docs/workflows.md) &middot; [Trust model](docs/core/trust-model.md) &middot; [Principles](docs/core/philosophy.md) &middot; [Evaluations](evals/README.md) |

**Supported:** .NET APIs with PostgreSQL. **Guidance only:** WPF, Angular, React and Next.js. [What this means](docs/install.md#supported-areas)

## License

[MIT](LICENSE) &copy; [Clinttttt](https://github.com/Clinttttt). The trust model is inspired by Lauren Tan's talks on agent-written code.
