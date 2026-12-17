# Konflikt '47 Kompanion — project plan

_Last updated: 2026-12-17_

## What this is

A web-based companion app for the tabletop miniatures game **Konflikt '47** (Warlord Games). The game has a lot of rules to hold in your head: the core order, pin and morale rules, plus faction- and unit-specific special rules. The app's main job is to **remind players, turn by turn, which rules matter right now** — the general rules for the current step and the specific rules of the unit being activated, given its state (pinned, down, damaged and so on).

Around that sit an army list builder, an in-game tracker, a rules quick reference and a campaign/game log.

## What already exists

| App | Maker | Price | Platforms | What it does | Turn-by-turn reminders |
|---|---|---|---|---|---|
| [Warlord Games List Builder](https://apps.apple.com/us/app/id1637349658) | Warlord Games (official) | Free download, subscription for features | iOS / Android | List building for several Warlord games including Konflikt '47, PDF export | No |
| [2nd In Command: K47](https://apps.apple.com/us/app/id6446948194) | Goathead Software | Paid | iOS | List building, unit stats and rules reference | No |

Neither is built around prompting the player during the game, which is the gap this project fills.

## Source material

Warlord publishes these as free PDFs at <https://www.konflikt47.com/rift>:

- Rulebook, Quick Reference and Field Manual
- FAQ & errata
- Army lists for the five factions: Axis, British Commonwealth, Empire of Japan, Soviet Bloc, United States

Unit data is extracted from those PDFs by an importer and committed to this repository as JSON. Reminder text is written in our own words with page references back to the official documents.

> **Note on rights.** The PDFs are free to download, but the content remains Warlord Games' copyright. This is an unofficial fan project and is not affiliated with or endorsed by Warlord Games. Check with Warlord before promoting the app widely.

## Decisions

| Area | Choice |
|---|---|
| Runtime | .NET 10 |
| Back end | ASP.NET Core Minimal API under `/api`, OpenAPI document, Scalar UI in development |
| Front end | Blazor WebAssembly, plain components with Bootstrap and hand-written CSS (no component library) |
| Hosting model | The API project serves the WebAssembly client: one origin, one container |
| Database | PostgreSQL with EF Core 10 + Npgsql |
| Accounts | ASP.NET Core Identity, same-origin cookie sign-in (added in a later step) |
| Hosting | Railway, built from the `Dockerfile` in this repo |
| DNS | Cloudflare, proxied |
| Main address | `https://konflikt47kompanion.net` |

## Solution layout

```
Kompanion.slnx
src/
  Kompanion.Api/        ASP.NET Core host: /api endpoints, /health, serves the client
  Kompanion.Client/     Blazor WebAssembly UI
  Kompanion.Data/       EF Core DbContext, database connection handling
tests/
  Kompanion.Tests/      xUnit
Dockerfile, docker-compose.yml, railway.json
docs/                   PLAN.md (this file), ROADMAP.md, DNS.md
```

Projects added in later steps: `Kompanion.Core` (game model and reminder engine) and `Kompanion.Importer` (PDF data extraction).

## Step 1 — scaffold and deploy

Goal: a working URL on Railway that serves the client, answers `/health` and proves the database connection. No game features yet.

- **Kompanion.Api**
  - Serves the Blazor WebAssembly client and falls back to `index.html` for client-side routes.
  - `GET /api/status` — app name, version, environment, whether the database is reachable.
  - `GET /health` — health check including the database. Reports healthy without a database check when no database is configured, so the first deploy works before Postgres is attached.
  - Listens on `0.0.0.0:${PORT}` (Railway supplies `PORT`; default 8080).
- **Kompanion.Data**
  - `KompanionDbContext` (no entities yet).
  - Converts Railway's `DATABASE_URL` (`postgresql://user:pass@host:port/db`) into an Npgsql connection string; falls back to `ConnectionStrings:Default`.
- **Kompanion.Client**
  - Layout with navigation placeholders (Lists, Play, Rules, Campaigns) and a home page showing API and database status. Mobile- and tablet-first.
- **Kompanion.Tests**
  - `DATABASE_URL` parsing; `/health` and `/api/status` return 200 with no database configured.
- **Deployment files**
  - Multi-stage `Dockerfile` (.NET 10 SDK image to build, ASP.NET runtime image to run, non-root user).
  - `docker-compose.yml` with the app and Postgres for local runs.
  - `railway.json`: Dockerfile builder, health check on `/health`.

### Railway set-up

1. New project from this GitHub repository.
2. Add a PostgreSQL service.
3. On the app service set `DATABASE_URL=${{Postgres.DATABASE_URL}}`.
4. Settings → Networking → add the custom domain `konflikt47kompanion.net` (port 8080). Railway shows a CNAME target and, where required, a `_railway-verify` TXT value for DNS.

## DNS and short addresses

One canonical address; every other name redirects to it. Railway then needs only one custom domain, and sign-in cookies live on a single host.

| Zone | Name | Type | Content | Proxied | Purpose | Status |
|---|---|---|---|---|---|---|
| konflikt47kompanion.net | `@` | CNAME | Railway target | yes | main address | to add after first deploy |
| konflikt47kompanion.net | `_railway-verify` | TXT | value from Railway | — | domain ownership | to add after first deploy |
| konflikt47kompanion.net | `www` | CNAME | konflikt47kompanion.net | yes | redirects to main | done |
| konflikt47kompanion.net | `app` | CNAME | konflikt47kompanion.net | yes | redirects to main | done |
| jdtechprojects.net | `k47` | CNAME | konflikt47kompanion.net | yes | redirects to main | done |
| jdtechprojects.net | `kompanion` | CNAME | konflikt47kompanion.net | yes | redirects to main | done |

Still to do in Cloudflare:

- One **Single Redirect rule per zone**: when the host is one of that zone's short names, redirect (301) to `https://konflikt47kompanion.net` keeping the path and query string. Without these rules a short name reaches Railway under a hostname Railway does not know.
- SSL/TLS mode **Full** on both zones (already set).

Check once everything is in place:

- `https://konflikt47kompanion.net/health` returns 200.
- Each of `www.konflikt47kompanion.net`, `app.konflikt47kompanion.net`, `k47.jdtechprojects.net` and `kompanion.jdtechprojects.net` returns a 301 to the main address.

## Roadmap after step 1

2. **Data mining** — `Kompanion.Importer` console tool. A manifest of the official PDF addresses and edition dates → download → text extraction (UglyToad.PdfPig) → per-faction parsers → `data/extracted/<faction>.json` committed to the repo. Parser warnings are listed for manual correction. United States first, then the other four factions.
3. **Catalog and accounts** — data model (`Faction`, `UnitProfile`, `Weapon`, `SpecialRule`, each carrying its source document and edition date), migrations, seeding from the committed JSON, sign-in, and reference browser pages.
4. **Rules-reminder engine** — `Kompanion.Core`. Reminder rules are data:

   ```json
   {
     "id": "order-test-when-pinned",
     "trigger": "UnitActivating",
     "when": { "pinsAtLeast": 1 },
     "text": "This unit has pins: it must pass an order test before acting.",
     "source": { "doc": "Quick Reference", "page": 0 },
     "severity": "important"
   }
   ```

   - Triggers: `TurnStart`, `DieDrawn`, `UnitActivating`, `OrderGiven`, `Shooting`, `TakingHits`, `Assault`, `MoraleCheck`, `TurnEnd`.
   - Conditions: unit has a named special rule, unit type, order given, pin count, down, damaged, faction.
   - A pure function takes the game state, the event and the active unit and returns the reminders to show. A unit's special rules surface automatically at the steps they apply to.
   - The example above is illustrative; real entries carry the correct page reference.
5. **Army list builder** — lists, entries and options, live points and platoon-slot validation, print view.
6. **In-game tracker** — order dice, pins, casualties, round tracking, an append-only event log, and the reminder panel driven by step 4.
7. **Rules quick reference and campaign/game log.**

## How step 1 is verified

- `dotnet build Kompanion.slnx` and `dotnet test` pass.
- `docker compose up --build`: `/health` reports healthy with the database check and `/api/status` reports the database reachable; the home page loads in a browser and shows that status.
- The container also starts and reports healthy with no `DATABASE_URL` set.
