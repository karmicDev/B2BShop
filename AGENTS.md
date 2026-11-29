# AGENTS.md

Rules for AI coding agents (Claude Code, Codex) working in this repository.
`docs/SPEC.md` is the leading document. If code and spec disagree, stop and ask.

## Project

REST API for a multi-provider ordering platform (restaurants and shops), built as a
portfolio project. Consumed by a separate SwiftUI iOS client (repo: `B2BShop-iOS`).

## Stack

- C#, ASP.NET Core Minimal APIs, .NET 10
- Entity Framework Core with Npgsql, PostgreSQL 17
- ASP.NET Core Identity (bearer tokens for native clients, cookies kept for browsers)
- xUnit, WebApplicationFactory, Testcontainers.PostgreSql
- GitHub Actions CI

## Commands

```bash
docker compose up -d                                   # local PostgreSQL
cd B2BShop.Api && dotnet ef database update -- --environment Development
dotnet run --project B2BShop.Api --environment Development --urls http://localhost:5080
dotnet test B2BShop.Api.Tests                          # needs Docker running
cd B2BShop.Api && dotnet ef migrations has-pending-model-changes
```

## Working agreement

- Every ticket gets its file in `docs/tickets/` with acceptance criteria BEFORE any code is written,
  also when several tickets are built in one batch. Each criterion names the test that checks it,
  or says plainly that it is checked manually or not covered.
- One ticket at a time (`docs/tickets/`). Plan first, wait for approval, then build.
- Never refactor, rename or reformat code outside the current ticket.
- The agent does not run git commands. Michael reviews, commits and pushes.
- Commits: Conventional Commits with the ticket ID, e.g. `feat(BS-008): validate option selections`.
- A ticket is done only when it meets the Definition of Done below.

## Definition of Done (applies to every ticket and every batch)

1. All acceptance criteria in the ticket hold; each names the test that checks it, or says
   plainly that it is checked manually or not covered.
2. `dotnet test` passes and `dotnet ef migrations has-pending-model-changes` reports no changes.
3. `README.md` is updated in the same commit:
   - **Status** (done / in progress / next)
   - **API endpoints** table: new, changed and removed routes with auth and status codes
   - **Tests**: number of tests and the coverage list
   - **Known limitations**: add new ones, remove the ones that were fixed
   - Setup steps, if a ticket adds configuration (e.g. User Secrets)
4. `docs/tickets/README.md` marks the ticket as done.
5. `docs/SPEC.md` is updated if a decision changed or an OPEN decision was settled.

## Domain rules (never break these)

- Money is integer cents. Unit prices `int`, sums `long`. No `double` or `decimal` for money.
- The server is the only source of truth for prices. Client-sent prices are ignored.
- Orders store a snapshot (names, prices, chosen options) and never change when the menu changes.
- Resources owned by another user return 404, not 403, so their existence is not revealed.
- Domain objects validate themselves in constructors and methods; no public setters on new entities.
- Every schema change ships as an EF Core migration in the same ticket.

## API conventions

- Errors use RFC 9457 Problem Details (`application/problem+json`).
- Enums are serialized as strings.
- Every endpoint has at least one integration test for its success path and each error status.
- New endpoints live in `Endpoints/<Area>Endpoints.cs` as a `MapGroup`, not in `Program.cs`.
