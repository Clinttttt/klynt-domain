# Klynt documentation

[Install](#install) · [Commands](#commands) · [New .NET API](#new-net-api) · [How it works](#how-it-works) · [Change Klynt](#change-klynt)

## Install

Once per computer, in PowerShell:

```powershell
npm install -g --allow-git=root github:Clinttttt/klynt-domain
```

`--allow-git=root` lets npm 12 and later install from GitHub. Then, in each project root:

```powershell
klynt install both auto
```

Start a new agent session after any change.

| Task | Do |
| --- | --- |
| Update | run both install commands again |
| Remove | `klynt remove` in each project, then `npm uninstall -g klynt` |
| "Running scripts is disabled" | run `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned` once, then try again |

**Needs:** Windows, [Node.js](https://nodejs.org), Git, and Claude Code or Codex.

## Commands

Run in the project root. Add `claude` or `codex` to target one agent; the default is both.

| Command | Does |
| --- | --- |
| `klynt install both auto` | installs Klynt; the agent loads the rules on its own for coding tasks (recommended) |
| `klynt install` | installs Klynt in Manual mode: the rules load when you type `/klynt` (Codex: `$klynt`) |
| `klynt auto`, `klynt manual` | switches the mode |
| `klynt status` | shows what is installed, and "Outdated" when Klynt changed since: `klynt install` refreshes it |
| `klynt remove` | removes Klynt from the project |

## New .NET API

In an empty folder, start with the module list: one row for each business area. An agent with the Klynt skill writes it with you; by hand, copy the template and fill it in.

```powershell
mkdir .klynt; copy "$(npm root -g)\klynt\templates\docs\modules.md" .klynt
& "$(npm root -g)\klynt\starter\New-KlyntApi.ps1" -Name Todo.Api
```

Creates a .NET 11 API with the listed modules, sign-in, PostgreSQL, OpenAPI and tests. Needs the .NET 11 SDK, and Docker for the tests. In a clone, run the same script from the clone's folder.

## How it works

The installer copies two skills from `templates/` into `.claude/skills/` (Claude Code) and `.agents/skills/` (Codex):

| Skill | Role |
| --- | --- |
| `engineering-judgment` | the rules, with pointers to one file per topic |
| `klynt` | the manual entry point |

- The skills read further files from the Klynt folder: `KLYNT_ROOT`, or else the folder they were installed from. Those files are read live; the two copied skills change only when you run `klynt install` again.
- The installer tracks its files by hash and refuses to overwrite or delete a skill folder that holds edits or unknown files.
- Instructions in the project's own `AGENTS.md` or `CLAUDE.md` override Klynt.

**Agents without skills:** merge `skill/AGENTS.example.md` into the project's `AGENTS.md`. For Claude Code, `skill/CLAUDE.example.md` (`@AGENTS.md`) imports it.

## Change Klynt

Clone it and run setup, so the `klynt` command uses your copy:

```powershell
git clone https://github.com/Clinttttt/klynt-domain.git "C:\Klynt Domain"
& "C:\Klynt Domain\setup.ps1"
```

Any folder works; run setup again after moving it. Setup also sets `KLYNT_ROOT`. Read the [writing conventions](core/writing-conventions.md) first, and after changing the installer run `scripts/Test-KlyntProjectSkill.ps1`.

### Supported areas

The README calls an area supported when it has all four. An area that has guides but not all four is "guidance only".

1. A real project that needs it.
2. A working example to copy: a starter or templates.
3. One command that checks everything.
4. A planted mistake that this command catches.

- **.NET API with PostgreSQL** has all four: `scripts/Test-KlyntStarter.ps1` creates a project, tests it and plants the mistakes. Its database part needs Docker with Linux containers, which the CI runner lacks.
- **WPF, Angular and React** lack the command: their templates passed a trial, and no self-test repeats it.
- **Next.js** has a guide only.
