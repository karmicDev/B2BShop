# B2BShop

[![CI](https://github.com/karmicDev/B2BShop/actions/workflows/ci.yml/badge.svg)](https://github.com/karmicDev/B2BShop/actions/workflows/ci.yml)

REST API for an ordering platform, built with **C#, ASP.NET Core, Entity Framework Core and PostgreSQL**. It started as a B2B shop and is evolving into a restaurant ordering platform. It is a personal learning project, developed in small steps with conventional commits.

The backend comes first. Client apps (SwiftUI iOS, then web and Android) are planned and not part of the repository yet.

## Highlights

- **Cart with configured products:** one cart per user and place. A line is a product with its chosen options; the same product with the same options (in any order) merges into one line, different options become separate lines. Every line is validated against the menu on the server.
- **Concurrency-safe cart:** quantity changes use optimistic concurrency with bounded retries, and unique indexes on (cart, product, configuration) and (user, place) prevent duplicates under parallel requests. Tests fire ten parallel adds of the same configuration and ten parallel cart creations against a real database.
- **Real database in tests, fast:** 170 tests; the integration tests run against PostgreSQL 17 through Testcontainers. One container serves the whole run; the migrations are applied once to a template database, and every test gets its own copy of it, so tests stay isolated and parallel. The full suite takes about 2 minutes. Unit tests cover the domain rules: option selection, pricing, configuration keys, name normalization and coordinate validation.
- **Menus with option rules:** places have categories, products and option groups such as "Size: exactly one" or "Extras: up to three". A pure domain function validates a selection in a fixed, documented order, and the database backs the limits with a check constraint.
- **Data-preserving migrations:** the menu migration moves products created before menus existed into a demo place instead of failing on the new required foreign key; a test runs it against a database at the earlier schema.
- **Idempotent checkout:** `POST /api/orders` requires an `Idempotency-Key`. Repeating a request returns the original order instead of a second one; reusing a key for a different request returns HTTP 422. The cart row is locked during checkout (`SELECT ... FOR UPDATE`), so parallel checkouts of one cart create exactly one order, and a unique index backs this up. Tests fire ten parallel requests with one key and five with different keys.
- **Order snapshots:** an order copies place name, product names, chosen options, prices and totals at checkout and re-validates every line against the current menu first. Later menu changes never change an order.
- **Money as integer cents, priced on the server:** prices are stored as cent amounts; one pure `PriceCalculator` computes unit prices (base plus option deltas, never below zero), line totals and subtotals with long integers, adds the delivery fee and checks the minimum order. Clients never send prices.
- **Clean API boundary:** DTOs expose calculated prices and totals instead of database entities. Every error, including 401 from the authentication middleware, is returned as RFC 9457 Problem Details (`application/problem+json`) with a readable `detail`.
- **Authentication and ownership:** ASP.NET Core Identity with registration, cookie login for browsers and bearer tokens with refresh for native clients. Every cart belongs to the user who created it; other users get HTTP 404, so the API does not reveal that the cart exists.
- **Roles without a back door:** `Admin` and `PlaceManager` are seeded by a migration with fixed IDs. No endpoint can grant a role; the first administrator is created from local configuration in Development only.
- **Self-describing API:** an OpenAPI document is generated from the endpoints and checked by a test.
- **Spec-driven workflow:** `docs/SPEC.md` is the leading document; every ticket in `docs/tickets/` lists acceptance criteria and the test that checks each one.
- **Database migration:** moved from SQLite to PostgreSQL with EF Core migrations; the old SQLite migrations are archived in `docs/`.

## Tech stack

| Area | Technology |
| --- | --- |
| Language and framework | C#, ASP.NET Core (.NET 10) |
| Data access | Entity Framework Core, Npgsql |
| Database | PostgreSQL 17 |
| Authentication | ASP.NET Core Identity |
| Testing | xUnit, WebApplicationFactory, Testcontainers |
| Local environment | Docker Compose, .NET User Secrets |
| API description | ASP.NET Core OpenAPI |
| CI | GitHub Actions: build, migration check, all tests on every push and pull request |

## Status

**Done:** registration, cookie login and bearer tokens with refresh; roles (Admin, PlaceManager); places with unique normalized names, type and validated address (BS-001); Problem Details for all errors (BS-002); OpenAPI document (BS-003); menus per place with categories, products, dietary flags and availability (BS-006); the menu endpoint (BS-007); option groups and choices with selection validation (BS-008); carts per place with configured lines (BS-009); pricing with delivery fee and minimum order (BS-010); fast integration tests on a shared container (BS-017); checkout with order snapshots and an idempotency key, and reading own orders (BS-011).

**Next:** interactive API reference with Scalar (BS-018), order status changes (BS-012), then the SwiftUI iOS client in a separate repository. The full backlog is in [`docs/tickets`](docs/tickets/README.md).

## API endpoints

| Method | Path | Behavior |
| --- | --- | --- |
| GET | `/` | Returns `Hello World!` |
| GET | `/openapi/v1.json` | OpenAPI document (not in Production) |
| POST | `/api/auth/register` | Registers a user |
| POST | `/api/auth/login?useCookies=true` | Signs in using cookies (browsers) |
| POST | `/api/auth/login` | Signs in and returns an access token, a refresh token and the expiry (native clients) |
| POST | `/api/auth/refresh` | Exchanges a refresh token for new tokens; HTTP 401 if invalid |
| GET | `/api/auth/me` | Returns the authenticated user's ID, email and roles; otherwise HTTP 401 |
| GET | `/api/places` | Lists all places, sorted by name (public) |
| GET | `/api/places/{id}` | Returns a place, or HTTP 404 (public) |
| GET | `/api/places/{id}/menu` | Returns the place with its categories, products and option groups in sort order (then name); unavailable products are included and marked, empty categories are left out; HTTP 404 for an unknown place (public) |
| POST | `/api/places` | Creates a place (Admin only): HTTP 201; 400 for invalid input; 409 for a duplicate name; 401 anonymous; 403 without the Admin role |
| POST | `/api/carts` | Body `{placeId}`. Returns the caller's cart for that place: HTTP 201 with Location if it was created, HTTP 200 if it already existed; 404 for an unknown place |
| GET | `/api/carts?placeId=` | Returns the caller's cart for a place, or HTTP 404 |
| GET | `/api/carts/{id}` | Returns the caller's cart with lines, chosen options and calculated prices, or HTTP 404 |
| POST | `/api/carts/{id}/lines` | Body `{productId, quantity, choiceIds}`. Adds a configured product; an equal configuration gets the quantity added. Returns the cart |
| PUT | `/api/carts/{id}/lines/{lineId}` | Body `{quantity, choiceIds}`. Changes quantity and options; if the result equals another line, the two merge. Returns the cart |
| DELETE | `/api/carts/{id}/lines/{lineId}` | Removes the line; HTTP 204, also if it was already gone |
| POST | `/api/orders` | Header `Idempotency-Key` (1–100 characters), body `{cartId, deliveryAddress, note?}`. Turns the caller's cart into an order: HTTP 201 with Location; 200 with the original order when the same request is repeated with the same key; 422 if the key was used for a different request; 400 for a missing key, invalid address, too long note or empty cart; 404 for an unknown or foreign cart; 409 if the place is not accepting orders, a line is no longer available or valid, or the minimum order is not reached |
| GET | `/api/orders` | The caller's orders, newest first |
| GET | `/api/orders/{id}` | The caller's order, or HTTP 404 |

Identity also maps its built-in account-management endpoints under `/api/auth`; dedicated coverage currently focuses on registration, cookie and bearer login, token refresh and the current-user endpoint.

All errors use Problem Details. Place names are trimmed; two names that are equal after trimming and ignoring case count as duplicates.

All cart endpoints require a signed-in user and return HTTP 401 otherwise. A cart belongs to the user who created it: reading or changing another user's cart returns HTTP 404, the same as an unknown cart.

Adding or changing a line is checked in a fixed order: quantity 1–99 (also after merging), cart ownership, the place accepting orders (HTTP 409 if not), the product existing (404), the product being on this place's menu (400), and the option selection (400 with the reason, e.g. `'Size' needs at least 1 choice(s).`). Exhausted concurrency retries return HTTP 409.

The cart response contains per line the product, chosen options with their price deltas, unit price, line total and whether everything is still available; per cart the subtotal, delivery fee (only for a non-empty cart), total, minimum order, the amount still missing to reach it, and whether the place is accepting orders. Prices always reflect the current menu; orders freeze them.

Checkout re-validates every cart line against the current menu, because products, options or prices may have changed since they were added. If anything is no longer valid, or the minimum order is not reached, the checkout fails with HTTP 409 and the cart stays as it is. The minimum-order problem carries `minimumOrderInCents` and `amountToMinimumInCents` as extra fields. A successful checkout stores the order and deletes the cart in one transaction. Payment is out of scope: orders are "pay on delivery".

## Local development

Prerequisites:

- .NET 10 SDK
- Docker with Docker Compose and a running Linux container runtime
- On the current macOS setup, Colima provides the Docker runtime: `colima start`

Run the following commands from the repository root unless stated otherwise.

### Start PostgreSQL

Create a local `.env` file beside `compose.yaml`:

```dotenv
POSTGRES_PASSWORD=replace-with-your-local-development-password
```

The `.env` file is excluded from Git. Use a development-only password.

```bash
docker compose up -d
docker compose ps
```

Wait for the `postgres` service to report `healthy`. The container creates the `b2bshop` database and development user on first initialization. PostgreSQL is exposed only on `127.0.0.1:5432`.

Data persists in the named `postgres_data` volume. `docker compose stop` stops the service; `docker compose up -d` starts it again. Removing the volume deletes its database contents. Changing `.env` does not change the password of a database already initialized in the volume.

### Configure the API connection

Docker Compose reads `.env`; ASP.NET Core does not automatically read it. Store the API connection string in local .NET User Secrets using the same password:

```bash
dotnet user-secrets set "ConnectionStrings:ShopDatabase" 'Host=localhost;Port=5432;Database=b2bshop;Username=b2bshop;Password=REPLACE_WITH_YOUR_PASSWORD' --project B2BShop.Api
```

The API project already contains a UserSecretsId. User Secrets are stored outside the repository and loaded in Development. They are not encrypted and are intended for local development only. Do not commit passwords or connection strings containing credentials.

### Apply migrations and run

The local EF tool manifest is inside `B2BShop.Api`, so run these commands from that directory:

```bash
cd B2BShop.Api
dotnet tool restore
dotnet ef database update -- --environment Development
dotnet run --environment Development --urls http://localhost:5080
```

### Development administrator (optional)

Creating places requires the Admin role. To get an admin account locally, store its login in User Secrets; it is created on the next start in Development:

```bash
dotnet user-secrets set "DevelopmentAdmin:Email" "admin@b2bshop.local" --project B2BShop.Api
dotnet user-secrets set "DevelopmentAdmin:Password" "<a-local-password>" --project B2BShop.Api
```

There is no endpoint that grants roles.

Open [the place list](http://localhost:5080/api/places) or [the OpenAPI document](http://localhost:5080/openapi/v1.json). Startup in Development seeds the place "Demo Markt" with three products if no products exist; its menu is at `/api/places/{id}/menu`. Press Ctrl+C to stop the API.

Active PostgreSQL migrations are in `B2BShop.Api/Migrations`. Earlier SQLite migrations are archived in `docs/sqlite-migrations` and are not compiled into the API. `InitialPostgres` creates a fresh schema; it does not transfer data from an existing SQLite database. An old local `shop.db` is no longer used by the API when configured as above. The legacy SQLite connection string and package have been removed from the active application.

`RepairProductIdentitySequence` restarts the product identity sequence at 4 to accommodate the original development products with explicit IDs 1–3. It preserves existing rows and does not rewind the sequence on rollback. This migration targets that known initial dataset; it is not a general repair for databases containing arbitrary product IDs. New sample products omit explicit IDs and use PostgreSQL identity generation. IDs are identifiers, not a gapless counter or a product count.

## Tests

With Docker running, execute from the repository root:

```bash
dotnet test B2BShop.Api.Tests
```

To run a single test:

```bash
dotnet test B2BShop.Api.Tests --filter "FullyQualifiedName~CreateCart_CanBeRetrievedAsEmptyCart"
```

Integration tests use WebApplicationFactory in the Testing environment and Testcontainers.PostgreSql with `postgres:17`. The first test starts one container for the whole run and applies all migrations to a template database. Each factory then creates its own database as a copy of that template (`CREATE DATABASE ... TEMPLATE`), so every test is isolated without paying for a container start or the migrations. Migration tests ask for an empty database instead. The database must be created before the HTTP client. The factory replaces the application's database registration and inserts only the data requested by the test. Disposal shuts down the test API and drops its database; Testcontainers removes the container when the test run ends.

Tests do not use the Docker Compose development database, its password, or its data. Docker must be available, but the Compose PostgreSQL service does not need to be running for tests. Initial runs may download additional container images. The most recent full-suite runs passed all 170 cases in about 2 minutes (before the shared container: 109 cases in almost 8 minutes).

The Place and GeoLocation unit tests run without Docker. The Place cases cover trimmed/normalized construction, rejection of null or whitespace names, preservation of both names after a rejected rename, successful renaming, and construction with an address and type. The GeoLocation cases cover valid boundary coordinates and rejection of out-of-range, NaN and infinite values. Run all Place tests, including the two Docker-backed integration cases, with:

```bash
dotnet test B2BShop.Api.Tests --filter "FullyQualifiedName~PlaceTests"
```

The full suite includes the AddPlaces migration. Place integration tests verify the PostgreSQL unique-violation code and the exact normalized-name index, confirm that a rejected duplicate leaves one stored provider, and reload three distinct providers to check their persisted names.

Integration coverage includes:

- Checkout: order with snapshot and totals equal to the cart, cart removed afterwards, snapshot unchanged after menu changes (names, prices, availability, place name)
- Idempotency: repeated request returns the same order, a reused key with a different request returns 422, ten parallel requests with one key create one order, five parallel requests with different keys for one cart create one order, keys are per user, missing or invalid keys return 400
- Rejected checkouts leave the cart unchanged: invalid address or note, unknown or foreign cart, empty cart, place not accepting orders, a choice that became unavailable, below minimum order (with the missing amount)
- Orders visible only to their owner, newest first, and HTTP 401 without login on every order route

- Carts: get-or-create per place (also under ten parallel requests), lookup by place, merging equal configurations in any order, separate lines for different options, the 99 limit after merging, every option-selection error, unavailable products and choices, products of other places, unknown products, carts and lines, ten parallel adds of one configuration, changing and merging lines, invalid changes leaving a line unchanged, deleting lines, a place that stops accepting orders
- Prices in the cart: option deltas, unit prices, line totals, subtotal, delivery fee, total, the amount missing to the minimum order, current menu prices, lines that became unavailable
- Cart ownership: HTTP 401 without login on every cart route, HTTP 404 for another user's cart on every route, and a separate cart for the second user
- The cart migration deleting old carts (decision D10) while keeping products, users and places, which keep accepting orders

- The test infrastructure itself: every factory has its own database, template databases are fully migrated, empty databases have no migrations

- The menu endpoint: sort order then name for categories and products, all product fields, unavailable products marked, empty categories omitted, no products of other places, an empty menu, option groups and choices in sort order, HTTP 404 for unknown places
- Persisting all menu fields, dietary flags as a bit field, option groups and choices
- Category names unique per place (ignoring case and surrounding spaces), the required product category, and the option-limit check constraint
- The menu migration moving pre-existing products into the demo place, and leaving an empty database empty

- Creating places as Admin (trimmed name, type, address), 401 for anonymous and 403 for customers without storing anything
- Rejecting invalid places with HTTP 400 Problem Details: missing address, blank name or street, wrong postal code, out-of-range coordinates
- HTTP 409 for place names that equal an existing name after trimming and ignoring case
- Public place list sorted by name, and HTTP 404 Problem Details for unknown places
- Bearer login, authenticated requests with the access token, refresh, and rejection of invalid tokens with Problem Details
- The current user's roles
- The OpenAPI document listing the place, cart, product and auth routes

- Rejecting Place names that normalize to an existing name, including case and surrounding-whitespace differences
- Persisting and retrieving multiple Places with distinct names
- Running the actual product initializer and then saving an additional product with a generated ID, verifying the count increases by one and the stored values match
- Unauthenticated current-user requests returning HTTP 401
- Registration, cookie login, and retrieval of the authenticated user

## Planned scope

The next phase focuses on a realistic backend before starting client applications:

1. Extend providers (restaurant, bar, or kiosk) with addresses and coordinates. Add categories and products with descriptions, image URLs, item information, availability, and dietary flags.
2. Add product option groups and choices with selection limits and price adjustments.
3. Extend the existing Identity user where needed; add provider-management permissions. A cart and order will each belong to one provider.
4. Implement ordering: validate availability and options, calculate authoritative prices on the server, and store order items with names, prices, and selected options as they were at purchase time. No real payment integration is planned initially.
5. Add and test the required customer and management endpoints incrementally.
6. Build the SwiftUI iOS client, then web and Android clients against the same API.

Loyalty points, digital stamp cards, and discount vouchers are secondary to the initial ordering flow. EUDI work is a separate project.

## Known limitations

Menus, delivery terms and the accepting-orders switch can only be changed directly in the database or by the development seed; management endpoints follow in BS-014. Orders cannot change status yet (BS-012); there is no payment step. Orders, rewards and client applications are pending. PlaceManagers are not yet linked to specific places, so only Admins can manage places. Logout coverage and a cookie/CSRF strategy are needed before browser-based writes. An unhandled exception returns a generic Problem Details 500, but no automated test triggers that path yet. Creating the development administrator from configuration is checked manually, not by a test.

The product initialization test verifies the current seeding-and-insertion flow after all migrations; it does not separately reproduce the historical sequence repair against a pre-repair database.

Concurrency tests start overlapping HTTP requests but do not deterministically force every conflict path; parallel updates that merge two lines are not tested in parallel yet.

Cart line changes retry optimistic concurrency conflicts and PostgreSQL unique violations for the cart/product/configuration index up to 20 times. Under sustained contention, requests may return HTTP 409. Other database failures are not handled by this retry loop.

Adding a line is relative: repeating a POST after an uncertain network outcome adds the quantity twice. PUT on a line is absolute and safe to repeat. Checkout is deduplicated with an Idempotency-Key; adding cart lines is not.

Quantity is the concurrency token. It detects a different current quantity, but not an intervening change that returns to the same value. Concurrent deletion of carts or products is not specifically handled. The database check constraint on line quantities (1–99) has no test of its own; the domain and the API reject invalid quantities first.
