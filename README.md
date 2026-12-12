<p align="center">
  <img src="assets/banner.webp" width="100%" alt="Klynt. Your AI writes the code. Klynt sets the standard. Engineering standards for Claude Code and Codex.">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Claude_Code-0e7490?style=flat-square" alt="Claude Code">
  <img src="https://img.shields.io/badge/Codex-0e7490?style=flat-square" alt="Codex">
  <img src="https://img.shields.io/badge/.NET_10-0e7490?style=flat-square" alt=".NET 10">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-0e7490?style=flat-square&labelColor=164e63" alt="MIT license"></a>
</p>

<p align="center">
  <strong>AI writes code fast. Klynt makes it code you can keep.</strong><br>
  One architecture, automated checks, and proof that the work is done.
</p>

<p align="center">
  <a href="#get-started"><strong>Get started</strong></a> &nbsp;&middot;&nbsp;
  <a href="#the-difference">The difference</a> &nbsp;&middot;&nbsp;
  <a href="#whats-covered">What's covered</a> &nbsp;&middot;&nbsp;
  <a href="klynt%20Agent/integration/INTEGRATION.md">Documentation</a>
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
      <h3>Proof before done</h3>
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

[See the code &rarr;](Klynt%20Architecture/dotnet-api.md#one-use-case)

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

Updates, commands and the .NET starter are in the [documentation](klynt%20Agent/integration/INTEGRATION.md).

## What's covered

| Area | Guides |
| :--- | :--- |
| **Architecture** | [Code structure](Klynt%20Architecture/code-structure.md) &middot; [.NET API](Klynt%20Architecture/dotnet-api.md) &middot; [Large file import](Klynt%20Architecture/file-import.md) &middot; [System design](Klynt%20Architecture/ARCHITECTURE.md) &middot; [Integration patterns](Klynt%20Architecture/integration-patterns.md) &middot; [Architecture tests](Klynt%20Architecture/verification/VERIFICATION.md) |
| **Backend** | [.NET](klynt%20Agent/stacks/dotnet/dotnet.md) &middot; [PostgreSQL](klynt%20Agent/stacks/database/postgresql.md) |
| **Web and desktop** | [Web](klynt%20Agent/stacks/web/web.md) &middot; [Angular](klynt%20Agent/stacks/web/angular.md) &middot; [React and Next.js](klynt%20Agent/stacks/web/react.md) &middot; [WPF](klynt%20Agent/stacks/dotnet/wpf.md) |
| **Workflow** | [Ways of working](Klynt%20Mode/MODE.md) &middot; [Trust model](klynt%20Agent/core/trust-model.md) &middot; [Principles](klynt%20Agent/core/philosophy.md) |

## License

[MIT](LICENSE) &copy; [Clinttttt](https://github.com/Clinttttt). The trust model is inspired by Lauren Tan's talks on agent-written code.
