# Modules

A module is a business area with its own data and its own decisions. The owner approves this list before the first code; a change to it is asked again. `Add-KlyntModule.ps1` creates what is listed here and missing in the code.

| Module | Owns (tables) | Must never go wrong | Tells others | Listens to | Later work |
| --- | --- | --- | --- | --- | --- |
| Users | users, refresh_tokens | nobody signs in as someone else | - | - | - |

- Owns: the tables the code may have. Without `outbox_messages` and `inbox_messages`, which every module with events gets.
- Tells others: what happened, such as `StudentEnrolled`, when another module must act on it. Listens to: the same names. `-` when there is none, which is usual.
- Later work: what happens without a request, such as "free the seat after 2 days without payment".
