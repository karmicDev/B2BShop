# Backlog

Tickets are detailed when they are next. Order matters: each builds on the previous ones.
Every ticket must also meet the Definition of Done in `AGENTS.md`, which includes updating the main README.

| ID | Title | Size | Status |
|---|---|---|---|
| [BS-001](BS-001.md) | Finish place endpoints (list, details, admin-only create) | S | done |
| [BS-002](BS-002.md) | Problem Details for all errors; move endpoints out of Program.cs | M | done |
| [BS-003](BS-003.md) | OpenAPI document | S | done |
| [BS-004](BS-004.md) | Bearer token login and refresh, with tests | S | done |
| [BS-005](BS-005.md) | Roles: Admin and PlaceManager, development admin from configuration | M | done |
| [BS-006](BS-006.md) | Menu model: categories; products belong to a place (migration, D5) | L | done |
| [BS-007](BS-007.md) | `GET /api/places/{id}/menu` | M | done |
| [BS-008](BS-008.md) | Option groups and choices, selection validation (unit tests) | L | done |
| [BS-009](BS-009.md) | Cart per place with configured lines and configuration key | L | |
| [BS-010](BS-010.md) | Pricing: subtotal, delivery fee, minimum order | M | |
| BS-011 | Checkout: orders with snapshot and Idempotency-Key | L | |
| BS-012 | Order status state machine and endpoints | M | |
| BS-013 | Nearby places and delivery radius check | M | |
| BS-014 | Menu management endpoints for PlaceManager | L | |
| BS-015 | Berlin demo seed data | S | |
| BS-016 | Architecture overview (diagram, design decisions) for the README | S | |
| BS-017 | Faster tests: one PostgreSQL container per test class with database reset (full suite takes ~8 min, CI limit is 15) | M | |
