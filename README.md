# Konflikt '47 Kompanion

A web companion for the tabletop game Konflikt '47. Its main job will be to remind players, turn by turn, which rules apply to the unit they are activating. Around that: an army list builder, an in-game tracker, a rules reference and a campaign log.

**Status:** anyone can create a free account at <https://konflikt47kompanion.net>. Signed-in players can browse the units of all five armies, and track a game with reminders of the rules that matter for each unit. They can build army lists, play them, and log the results in campaigns. See [how reminders work](docs/REMINDERS.md). See the [plan](docs/PLAN.md) and [roadmap](docs/ROADMAP.md).

The official rules and army lists are free at <https://www.konflikt47.com/rift>. The project page is at <https://denmanjohn-maker.github.io/konflict47kompanion/>.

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

Import unit data from an official army list, and pictures of its units if you have permission to show them (see [the importer](docs/IMPORTER.md)):

```bash
dotnet run --project src/Kompanion.Importer -- usa
```

## Accounts

Anyone can create an account at `/register`, with an email and a password. The email is not checked, and at most 30 accounts an hour can be created this way. Unit data is still only served to signed-in players (see [the importer](docs/IMPORTER.md)).

To create the owner, set `OWNER_CODE` to a long random value and open `/register#` followed by that value. The owner can remove people on the Players page, and can send invite links, which work whatever the setting below says.

To close registration to everyone without an invite link, set `INVITE_ONLY` to `true`.

There is no password reset. If a player forgets theirs, the owner removes the account and the player creates it again.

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
| `INVITE_ONLY` | Set to `true` so that only people with an invite link can create an account. |
| `MigrateOnStartup` | Set to `false` to stop the app updating the database schema when it starts. |
| `OWNER_CODE` | Invite code for the very first account, which becomes the owner. It does nothing once an account exists. |
| `PORT` | Port to listen on. Railway sets it; the container uses 8080 otherwise. |

## Deploy to Railway

1. Create a project from this GitHub repository. Railway builds the `Dockerfile` it finds at the root.
2. Add a PostgreSQL service to the project.
3. On the app service, set `DATABASE_URL` to `${{Postgres.DATABASE_URL}}`, `PORT` to `8080`, and the health check path to `/health`.
4. Under Settings → Networking, generate a domain, or add a custom one as described in [DNS](docs/DNS.md).

Every pull request and every change to `main` is tested and built on GitHub (see `.github/workflows/checks.yml`). Railway waits for those checks and only deploys `main` if they pass.

## Project page

`site/` is the project page, published to GitHub Pages by `.github/workflows/pages.yml` whenever it changes on `main`. In the repository's settings, Pages must have "GitHub Actions" as its source.

## Rights

This is an unofficial fan project, not affiliated with or endorsed by Warlord Games. Konflikt '47 and its rules are the property of Warlord Games.
