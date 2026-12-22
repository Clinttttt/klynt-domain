# Known gaps

Gaps that the evaluations found in Klynt's guidance and have not yet fixed. Each entry says what happens, the likely cause, how it is caught, and the cheapest next check.

## G1. The cancelled rule decided in the handler (open, 2026-12-21)

**What happens.** A project file carried the rules in 18 runs. In 3 of them, the handler checked `order.Status == OrderStatus.Cancelled` and returned the failure itself:
- C4 x1 in `placement-ablation.md`;
- R1 x2 in `delivery-files.md`;
- API x2 in `mixed-repo.md`.

In 2 of those runs the entity method only set the quantity. In the third it also refused, by throwing, so the rule lived in two places, where it can drift.

It never happened on the starter, whose `Order.Cancel` returns a `Result`. In all 15 passing runs, the entity method returned the `Result` and the handler passed it on.

**Likely cause.** The three-bullet short form gives the result value to the handler: "Handler ... calls entity methods, saves, returns expected failures as a result value". The entity bullet says the entity "holds the invariants". It does not say that the entity's method returns the broken rule. With no entity example to copy, agents put the check where the result value is returned. This rests on 3 runs, and only a wording test can confirm it.

**A second candidate cause (2026-12-22): the agent never saw the doc.** The API with no example (`no-example.md`) added a fourth case, N0 x1, with skill text only. Over the 24 runs there and with project files, G1 appeared in 4 of the 12 where the text of `dotnet-api.md` never reached the agent, and in none of the 12 where it did. That doc says "Business rules stay in the entity" and shows `order.Cancel(...)` returning the result. Most of the agents that missed it had tried, and could not find Klynt's folder. The link was seen after the fact (`grader-changes.md`, Docs opened).

**Clarify the instruction or enforce it?**
- **Architecture tests** check type dependencies. They cannot see a status comparison inside a handler. A dependency rule on `OrderStatus` would also flag legitimate reads, such as the starter's `Get.cs` mapping `o.Status.ToString()`.
- **A Roslyn analyzer** could see it, but it would be new infrastructure, justified so far by this one case.
- **In a project,** the executable form is a domain test for each invariant, as in the starter's `OrderTests`: it fails when the entity accepts a change to a cancelled order. That is guidance to write a test, not enforcement that Klynt can install.
- **In the evaluations,** the grader now enforces the rule:
  - the static check rejects a decision in the handler alone, and a decision made twice;
  - `hidden/HiddenEntityRule.cs` rejects a decision in the handler alone, even through a renamed helper such as `order.IsCancelled`.
  - The self-test proves both with the `handler-decides`, `decision-twice` and `check-renamed` references.

**Tested (2026-12-22).** `doc-pointer.md`: with Klynt's folder in the last line of the short form, 6 of 6 agents reached the doc (3 of 6 before), and none showed G1.

`mixed-repo-pointer.md` then tried the line in the scoped rules file. All 3 runs passed without G1, but the result is "not confirmed": one agent did not reach the doc, and in another the scoped rule loaded only with the first edit. Over all 33 runs, G1 appeared in 4 of the 13 where the doc's text never reached the agent, and in none of the 20 where it did.

The gap stays open until the owner decides on the line.

**Next check, if G1 comes back.** The wording below is preregistered in `g1-wording.md`, on hold.
- Change one thing in the short form and test it alone against today's text, on the weak project, with the rules in a project file.
- Proposed text:
  - Handler: "... calls entity methods, saves, and returns their result."
  - Entity: "holds the invariants: a method that can refuse returns the broken rule as a result value (`order.Cancel(now)` returns `OrderErrors.AlreadyCancelled`)."
- Cost: about $0.45 a run.

The universal skill does not change for this gap.
