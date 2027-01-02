# Modules

A module is a business area with its own data and its own decisions. The owner approves this list before the first code; a change to it is asked again. `Add-KlyntModule.ps1` creates what is listed here and missing in the code.

| Module | Owns (tables) | Must never go wrong | Tells others | Listens to | Later work |
| --- | --- | --- | --- | --- | --- |
| Users | users, refresh_tokens | nobody signs in as someone else | - | - | - |
| Orders | orders | nobody sees or cancels another person's order | - | - | - |
