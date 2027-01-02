# Modules

A module is a business area with its own data and its own decisions. The owner approves this list before the first code; a change to it is asked again. `Add-KlyntModule.ps1` creates what is listed here and missing in the code.

| Module | Owns (tables) | Must never go wrong | Tells others | Listens to | Later work |
| --- | --- | --- | --- | --- | --- |
| Users | users, refresh_tokens | nobody signs in as someone else | - | - | - |
| Catalog | products | a product has one price, above zero | ProductCreated | - | - |
| Inventory | stock_items, stock_reservations, stock_reservation_lines | no more is reserved than there is, and an order reserves once | OrderStockReserved, OrderStockRejected | ProductCreated, OrderPlaced, OrderCancelled | - |
| Orders | orders, order_lines | a request places one order, and only its customer sees it | OrderPlaced, OrderCancelled | OrderStockReserved, OrderStockRejected | cancel an order that waits longer than 15 minutes for its stock |
