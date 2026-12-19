# Army list importer

`Kompanion.Importer` downloads an official army list PDF and turns its unit entries into JSON.

```bash
dotnet run --project src/Kompanion.Importer -- usa
```

- The PDFs it knows about are listed in `content/sources.json`.
- The download is kept in `data/raw`. Add `--refresh` to fetch it again.
- The result goes to `data/extracted/<id>.json`, with the PDF's address, edition and checksum.

Add `--load` to put the result in the database named by `DATABASE_URL`. For the one started by `docker compose up`:

```bash
DATABASE_URL=postgresql://kompanion:kompanion@localhost:5433/kompanion dotnet run --project src/Kompanion.Importer -- usa --load
```

Loading replaces that army list and leaves the others alone. Nothing is loaded if there were any warnings. The app creates the tables when it starts, so start the matching version of the app first.

`data/` is not in Git. Every page of the army lists says "Permission to download and/or print for personal use only. © Copyright Warlord Games". For the same reason, the API only serves unit data to signed-in players. Keep it that way.

## Weapons from the rulebook

```bash
dotnet run --project src/Kompanion.Importer -- rulebook
```

- It reads the Weapons Charts (pages 75 to 77) from the rulebook in `data/raw`. The rulebook is not downloaded: put a copy there under the name given in `content/sources.json`.
- The result goes to `data/extracted/weapons.json`. Add `--load` to put it in the database, which replaces the weapons already there.
- It then lists every weapon line in the extracted army lists that matches no chart weapon. Most are not chart weapons at all, such as a walker's arms. If one is, add its name to the aliases in `WeaponMatcher`: names only, never the numbers.
- Add `--matches` to see what every line was matched to. Check that after a new edition of an army list.

The same rule applies as for unit data: the numbers are served only to signed-in players and are never committed.

## What it extracts

For each unit: points, damage value and morale by quality, movement, standard weapons, profiles of weapons described in the list itself, special rule names, hero statistics, Rift dice and effects, options and upgrades with their costs and limits, and the page number.

It leaves out background text and the wording of rules. A special rule marked `unitSpecific` has wording on the unit's page that the app should point to.

It covers all five factions: `axis`, `british-commonwealth`, `japan`, `soviet` and `usa`.

## How it works

The army lists use one typeface per role (unit name, section title, label, value, background text), so `PdfReader` tags each word with its role and position and `ArmyListParser` reads the tables from those.

Anything that does not fit is printed as a warning and the command exits with an error, rather than being guessed at. No warnings means every entry was complete, not that it is right: check a new list against the PDF.

## Not covered yet

- Army special rules and special platoons, which are laid out differently from unit entries.

## When a new edition comes out

Update the address and edition in `content/sources.json` and run the importer. It stops if the PDF does not carry the edition you entered.
