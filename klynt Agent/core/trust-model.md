# Trust model

> Confidence comes from structure and evidence, not from how confident a report sounds.

## The pyramid

Adapted from Lauren Tan's (poteto) trust pyramid for agent-written code. Invest most at the bottom and least at the top. Two lines from the talk carry the idea: "the codebase is the biggest prompt", and when you correct an agent, make the correction a deterministic check instead of another line in your rules.

| Layer (widest first) | Mechanism | Klynt home |
| --- | --- | --- |
| 1. The codebase | clear structure and good examples; agents copy what they see, anti-patterns included | [Code structure](../../Klynt%20Architecture/code-structure.md) |
| 2. Static checks | types, nullable analysis, analyzers, architecture tests, database constraints | [Enforcement](../../Klynt%20Architecture/verification/VERIFICATION.md) |
| 3. Behavioral verification | unit, integration, end-to-end, runtime and formal checks | [.NET](../stacks/dotnet/dotnet.md), Testing |
| 4. Prose | rules and skills, kept thin, for what no check can express | the Klynt skill |
| 5. Human judgment | product intent, accepted risk, release decisions | the project owner (Klynt's addition) |

## Evidence status

| Status | Meaning |
| --- | --- |
| PASS | the check ran and showed the expected result |
| FAIL | the check ran and showed a mismatch |
| NOT RUN | the check did not run; says nothing about correctness |
| BLOCKED | a named dependency or restriction prevented the check |
| NOT APPLICABLE | the check does not cover this change (give the reason) |

- Name every substitute (mock, stub, in-memory provider) and limit the claim to what actually ran.
- A failing test is fixed or reported as failing; weakening or skipping it to get green is fabrication.
- Report failures unrelated to the change separately from regressions.

## Correction loop

When an agent makes the same mistake twice:

1. Find the cause: a bad example in the codebase, a missing check, or an unclear rule.
2. Add the cheapest guard, lowest layer first: fix the example, then add a check, then a test, and only then one line of prose.
3. Prove the guard: it fails on the bad case and passes on the good one.
4. Keep project-specific rules in the project; promote to Klynt only what holds across projects.
5. Delete Klynt guidance that no longer prevents a real failure.
