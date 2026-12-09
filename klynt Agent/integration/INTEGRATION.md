# Installing Klynt

Klynt reaches an agent through two project skills copied from `templates/`:

| Skill | Role |
| --- | --- |
| `klynt` | manual entry point: `/klynt` in Claude Code, `$klynt` in Codex |
| `engineering-judgment` | the rules; in Automatic mode the agent loads it on its own for coding tasks |

The skills read further files from the Klynt folder: `KLYNT_ROOT`, or else the folder they were installed from. Automatic mode is recommended, so the rules load without typing `/klynt`.

## Commands

Once per computer, get the `klynt` command: install Klynt with npm (see the [README](../../README.md#install)), or run `setup.ps1` in a clone, which also sets `KLYNT_ROOT`. Then, in each project root:

```powershell
klynt install                 # both agents, Manual
klynt install claude auto     # one agent, Automatic
klynt auto                    # switch installed agents to Automatic (or: klynt manual)
klynt status
klynt remove
```

Without the `klynt` launcher:

```powershell
& 'C:\Klynt Domain\klynt Agent\integration\scripts\Install-Klynt.ps1' -Project 'C:\dev\YourProject' -Agent Both -Activation Automatic
```

Skills land in `.claude/skills/` (Claude Code) and `.agents/skills/` (Codex). The installer tracks them by hash and refuses to touch a folder holding edits or unknown files. Start a new agent session after any change.

**After editing or pulling a change to a template, re-run `klynt install <agent> <mode>` in each project.** Installed copies do not update themselves; every other Klynt file is read live.

## Agents without skills

Merge `templates/AGENTS.example.md` into the project's `AGENTS.md`. For Claude Code, `templates/CLAUDE.example.md` (`@AGENTS.md`) imports it.

## Tests

`scripts/Test-KlyntProjectSkill.ps1` exercises install, mode switching, status, removal and the overwrite guards in temporary folders.
