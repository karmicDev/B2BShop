# B2BShop – Specification

## 1. Goal

A solid ordering backend for many providers (restaurants, bakeries, shops), and a native
SwiftUI client in a separate repository. The core journey:

> find a provider → browse its menu → configure a product → build a basket → place an order → follow its status

Two audiences read this repository: food-delivery teams (iOS catalogue and ordering flow)
and .NET teams (domain modelling, data integrity, testing).

## 2. What already exists

- Product catalogue (global, no provider yet), carts with quantities and totals
- Concurrency-safe cart quantity changes (optimistic concurrency, unique index, retries)
- Identity registration, cookie login, current-user endpoint, cart ownership (404 for others)
- Place model with unique normalized name, type and validated address with coordinates
- 42 tests against real PostgreSQL via Testcontainers, CI on every push

## 3. Domain model (target)

```
Place 1─n MenuCategory 1─n Product 1─n OptionGroup 1─n OptionChoice
User  1─n Cart (one open cart per user and place) 1─n CartLine ─n SelectedChoice
User  1─n Order 1─n OrderLine (snapshot) ─n OrderLineChoice (snapshot)
```

### Place
Existing fields plus: description, image URL, `IsAcceptingOrders`, minimum order (cents),
delivery fee (cents), delivery radius (metres).

### MenuCategory
Name, sort order, belongs to one place.

### Product
Belongs to one place and one category. Name, description, image URL, base price (cents),
availability, dietary flags (vegetarian, vegan, gluten-free, lactose-free, spicy),
sort order.

### OptionGroup and OptionChoice
A group has a name, `MinSelections`, `MaxSelections` and a sort order.
A choice has a name, a price delta (cents, may be 0 or negative) and availability.

Examples:
- "Size" min 1 max 1: Small +0, Medium +200, Large +400
- "Extra toppings" min 0 max 3: Cheese +150, Mushrooms +100

Validation (domain, unit tested):
- every chosen choice belongs to the product
- no choice is chosen twice
- for each group: `Min <= chosen <= Max`
- unavailable products or choices cannot be added or ordered

### Cart
One open cart per user and place. A cart line is a product, a quantity (1–99) and a set of
chosen options. Two lines with the same product and the same options merge into one line;
different options are separate lines. A canonical **configuration key** (sorted choice IDs)
plus a unique index `(CartId, ProductId, ConfigurationKey)` keeps the existing concurrency
guarantees.

### Pricing (server only)
- unit price = base price + sum of choice deltas
- line total = unit price × quantity
- subtotal = sum of line totals
- total = subtotal + delivery fee
- checkout fails if subtotal < minimum order

### Order
Created from a cart at checkout. Stores a snapshot of every line: product name, unit price,
quantity, chosen option names and deltas, plus subtotal, delivery fee, total, delivery
address and the place. Later menu changes never change an order.

Status as a state machine:

```
Placed → Accepted → Preparing → OutForDelivery → Delivered
Placed → Rejected
Placed | Accepted → Cancelled
```

Any other transition is rejected with 409.

### Idempotent checkout
`POST /api/orders` requires an `Idempotency-Key` header. The same key from the same user
returns the original order instead of creating a second one. This closes the known
"repeated request after a network failure" limitation for the most important write.

## 4. API (target)

| Method | Path | Who | Purpose |
|---|---|---|---|
| GET | `/api/places?type=&lat=&lng=` | anyone | list places, optionally nearest first |
| GET | `/api/places/{id}` | anyone | place details |
| GET | `/api/places/{id}/menu` | anyone | categories, products, option groups in one call |
| POST | `/api/places` | Admin | create place |
| POST/PUT/DELETE | `/api/places/{id}/menu/...` | PlaceManager of that place, Admin | manage menu |
| GET | `/api/carts?placeId=` | customer | the caller's open cart for a place |
| POST | `/api/carts` | customer | get or create the caller's cart for a place |
| POST | `/api/carts/{id}/lines` | customer | add product with options |
| PUT | `/api/carts/{id}/lines/{lineId}` | customer | change quantity or options |
| DELETE | `/api/carts/{id}/lines/{lineId}` | customer | remove line |
| POST | `/api/orders` | customer | checkout (Idempotency-Key) |
| GET | `/api/orders`, `/api/orders/{id}` | customer | own orders |
| POST | `/api/orders/{id}/status` | PlaceManager, Admin | move order status |

Errors: Problem Details. Documentation: built-in OpenAPI document at `/openapi/v1.json`.

## 5. Authentication and roles

- Native clients use Identity **bearer tokens** (access + refresh). Cookies stay for browsers.
- Roles: `Customer` (default), `PlaceManager` (linked to specific places), `Admin`.
- The first admin is created only from configuration in Development, never via an endpoint.

## 6. Decisions

| # | Topic | Proposal | Status |
|---|---|---|---|
| D1 | Basket | Server-side cart with configured lines | **Decided** (29.11.): backend must be complete, no client-side shortcut |
| D2 | iOS auth | Bearer tokens, stored in Keychain | **Decided** |
| D3 | iOS repo | Separate repository `B2BShop-iOS` | **Decided** |
| D4 | Option groups | Owned by one product (not shared across products) | **Decided** (29.11.) |
| D5 | Existing global products | Migration moves them to a demo place; no global products afterwards | **Decided** (29.11.) |
| D6 | Delivery radius | Checked at checkout using the place and delivery coordinates | **OPEN** |
| D7 | B2B angle | Out of scope for now (no company accounts, no customer-specific prices) | **OPEN** |
| D8 | Payment | Out of scope, orders are "pay on delivery" (BS-011 is built on this assumption) | **OPEN** |
| D9 | Repo name | Keep `B2BShop` | **OPEN** |
| D10 | Carts from before BS-009 | Migration deletes them; carts are short-lived and there is no production data | **Decided** (29.11.) |

Why D1: the ordering rules (options, prices, minimum order) must be enforced where
nobody can bypass them, and a basket that survives reinstalling the app or switching device
is what real delivery apps do.

## 7. Out of scope

Real payments, push notifications, courier tracking, ratings, vouchers and loyalty,
multi-currency, localisation of menu content.

## 8. Quality bar

- Every endpoint: integration tests for success and every error status
- Option validation and pricing: unit tests including boundaries (min/max, 0 and 99, negative deltas)
- Concurrency: tests for parallel adds of the same configured line
- CI: build, pending-migration check, all tests on every push and pull request
