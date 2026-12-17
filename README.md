# Konflikt '47 Kompanion

A web companion for the tabletop game Konflikt '47. Its main job will be to remind players, turn by turn, which rules apply to the unit they are activating. Around that: an army list builder, an in-game tracker, a rules reference and a campaign log.

**Status:** signed-in players can browse the units of all five armies, and track a game with reminders of the rules that matter for each unit. They can build army lists, play them, and log the results in campaigns. See [how reminders work](docs/REMINDERS.md). See the [plan](docs/PLAN.md) and [roadmap](docs/ROADMAP.md).

The official rules and army lists are free at <https://www.konflikt47.com/rift>.

## Run it

With Docker, including a Postgres database:

```bash
docker compose up --build
```

Then open <http://localhost:8080>.

With the .NET SDK (11 or later), without a database:

```bash
dotnet run --project src/Kompanion.Api
```

Then open <http://localhost:5169>. To use a database, set `DATABASE_URL` to a `postgresql://user:password@host:port/database` address first.

Run the tests (Docker must be running, because some of them start a Postgres container):

```bash
dotnet test
```

The app needs a current browser (it uses recent WebAssembly features) and either HTTPS or `localhost`.

Import unit data from an official army list (see [the importer](docs/IMPORTER.md)):

```bash
dotnet run --project src/Kompanion.Importer -- usa
```

## Accounts

Accounts are by invitation. To create the owner, set `OWNER_CODE` to a long random value, open `/register` and use it as the invite code. The owner can then invite and remove people on the Players page.

There is no password reset. If a player forgets theirs, the owner removes the account and sends a new invite.

## Addresses

| Path | What it is |
|---|---|
| `/` | The app |
| `/api/status` | Version, and whether the database is reachable |
| `/health` | Health check; fails if a configured database is unreachable |
| `/scalar` | API reference (development only) |

## Settings

| Variable | Meaning |
|---|---|
| `DATABASE_URL` | Postgres address. Without it the app runs with no database. |
| `MigrateOnStartup` | Set to `false` to stop the app updating the database schema when it starts. |
| `OWNER_CODE` | Invite code for the very first account, which becomes the owner. It does nothing once an account exists. |
| `PORT` | Port to listen on. Railway sets it; the container uses 8080 otherwise. |

## Deploy to Railway

1. Create a project from this GitHub repository. Railway builds the `Dockerfile` it finds at the root.
2. Add a PostgreSQL service to the project.
3. On the app service, set `DATABASE_URL` to `${{Postgres.DATABASE_URL}}`, `PORT` to `8080`, and the health check path to `/health`.
4. Under Settings → Networking, generate a domain, or add a custom one as described in [DNS](docs/DNS.md).

Every pull request and every change to `main` is tested and built on GitHub (see `.github/workflows/checks.yml`). Railway waits for those checks and only deploys `main` if they pass.

## Rights

This is an unofficial fan project, not affiliated with or endorsed by Warlord Games. Konflikt '47 and its rules are the property of Warlord Games.
