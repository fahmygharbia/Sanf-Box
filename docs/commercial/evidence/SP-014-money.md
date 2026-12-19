# What an order records about money, and whether a fee or a cost can be split out of it

The question this answers: given the rows the pilot already writes, can a report show what a sale earned and what it
cost, separately? The answer is no for the cost side and yes for the money that was actually received. This file says
which columns decide that, and gives the query that reads them.

## The columns, read off the row rather than the plan

`SanfBox.Infrastructure.Persistence.PilotOrderRow` is the whole record of an order, and the model snapshot puts it in
one table, `"PilotOrders"`, with no column renamed, so every column is quoted PascalCase. Five of its columns carry a
number about money:

| Column | Type | What it holds |
| --- | --- | --- |
| `"Amount"` | decimal, not null | The price the operator entered when the order was placed. There is no checkout to read it from. |
| `"Currency"` | text, not null | The order's currency. One column for the order, not one per amount. |
| `"SettlementAmount"` | decimal, nullable | What the operator verified as received. Refused at confirmation when it is not the price. |
| `"RefundAmount"` | decimal, nullable | What was given back, written once. |
| `"SettlementReference"` | text, nullable | The reference the operator verified. Evidence, not an amount. |

Everything else on the row is the order's state, its timestamps, who verified or refunded, the download grant, and the
delivered file. There is no column for a fee charged by anyone, no column for what the goods cost, no tax, no
commission, and no second currency.

## The query

One row per order with the money that can be read, and the two questions a person actually asks: did the settlement
match the price, and what was kept after a refund.

```sql
SELECT
    o."Reference",
    o."State",
    o."Currency",
    o."Amount"                                              AS price_entered,
    o."SettlementAmount"                                    AS settlement_verified,
    o."RefundAmount"                                        AS refunded,
    -- What the owner kept: the verified settlement where there is one, else nothing. A pending order has kept nothing.
    CASE WHEN o."SettlementAmount" IS NULL THEN NULL
         ELSE o."SettlementAmount" - COALESCE(o."RefundAmount", 0)
    END                                                     AS kept,
    -- The two amounts a person has to compare, said out loud rather than left to arithmetic.
    CASE WHEN o."SettlementAmount" IS NULL THEN 'not settled'
         WHEN o."SettlementAmount" = o."Amount" THEN 'matches price'
         ELSE 'differs from price'
    END                                                     AS settlement_against_price,
    o."PlacedAt",
    o."ConfirmedAt",
    o."RefundedAt"
FROM "PilotOrders" o
ORDER BY o."PlacedAt" DESC;
```

And the totals a pilot report would print, per currency because the rows can differ:

```sql
SELECT
    o."Currency",
    COUNT(*)                                                AS orders,
    COUNT(*) FILTER (WHERE o."State" = 'Confirmed')          AS confirmed,
    SUM(o."SettlementAmount")                               AS received,
    SUM(COALESCE(o."RefundAmount", 0))                      AS refunded,
    SUM(o."SettlementAmount") - SUM(COALESCE(o."RefundAmount", 0)) AS kept
FROM "PilotOrders" o
WHERE o."SettlementAmount" IS NOT NULL
GROUP BY o."Currency"
ORDER BY o."Currency";
```

## What the query cannot show, and why

A fee or a cost split needs a second number about the same sale, and the order holds exactly one: what was charged. So:

- A payment-provider fee is not on the row. Nothing records one because there is no provider in this milestone - the
  settlement is verified by hand - so a fee column would be a number with no source.
- What the goods cost is not on the row either. The order names the pack it was sold from (`"PackId"`) and the draft
  (`"DraftId"`), not the prices of the rows inside it, and the catalogue those rows came from moves after the sale. A
  cost computed today from the pack would be a number about the catalogue, not about this sale.
- A settlement in another currency cannot be recorded honestly. There is one `"Currency"` column, so a settlement that
  arrived in a different currency would be stored as if it were in the order's, and every total above would be wrong by
  an exchange rate nobody wrote down.

Making the split computable is therefore a decision about what to record, not a query anybody can write today: a fee
amount with the provider it belongs to, a cost of goods frozen at the moment of sale, and a settlement currency of its
own. Each is a column somebody has to decide to keep, and none of them is invented here.

## Status

The first query now runs in the product: `GET /api/orders/receipts` answers one row per currency with `orders`,
`confirmed`, `gross`, `refunded` and `kept`, computed by `SanfBox.Domain.Publishing.OrderReceipts` from the account's own
orders. Gross is what a settlement verified - an order that never settled took nothing - and `kept` is the difference, so a
refund is never written over the sale it belongs to. `OrderReceiptsTests` proves the three numbers and the per-currency
split; `PilotOrderRouteTests` proves the route over HTTP in the database job.

The SQL above is still what a person would run against the table itself, and it has not been executed here: there is no
database in the environment that wrote this file. The column list is checkable without one - it is
`PostgresSanfBoxDbContextModelSnapshot.cs` for `PilotOrderRow`, which is also what the migration created.
