# Project start

One page, written before the first line of code. Copy it into the project as `.klynt/project.md`.

## Problem

What goes wrong today, and for whom, in two or three sentences.

## Users

Each kind of user and what they need to do.

## Never breaks

Rules that must always hold, each with where it is enforced: a database constraint, an entity method, a test.

## Correct looks like

Concrete examples with input and expected result. Each one becomes a test.

## Out of scope

What this version will not do.

## Shape

The shape from Klynt's Problem shapes (`docs/architecture/system-design.md`), and the ADR that records why.

## Scale

- Users: expected now and in a year, or "unknown, measure first".
- Peak: requests per second at the busiest time, and known peak dates (sales, launches, enrollment).
- Uptime: the target (99.9% allows about 43 minutes down a month) and any maintenance window.
- Data loss: how many minutes of data may be lost, and how long recovery may take.
- Not a web service: the user action, the workload, the target and recovery instead (a desktop app: launch time and idle CPU; an import: rows, memory and restart after a failure).

## Accounts and data

Which of these the system needs, and why: password reset (by email, SMS or an admin), MFA, delete my account, data export, how long data is kept, which privacy law applies.
