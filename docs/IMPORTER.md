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

## Pictures of units

The app shows a picture on each unit's page, in the unit list, in the army list builder and while playing, once some are loaded. Until then, the units that the home page draws show that drawing, and the rest show their category's icon. A loaded picture takes the place of a drawing. The drawings are the site's own, in `wwwroot/drawings`, and `UnitDrawings` says which units use them. Only load pictures whose owner has agreed to it: Warlord Games' are their copyright, and the army lists' "personal use only" does not cover showing them here.

1. Import the army list, so that `data/extracted/<id>.json` is there.
2. Put the pictures in `data/pictures/<army list id>`, each named after its unit's id, such as `data/pictures/usa/<unit id>.jpg`. They can be `.jpg`, `.png` or `.webp`.
3. Check them. This lists the ids of the units that have no picture, and any file that does not fit:

   ```bash
   dotnet run --project src/Kompanion.Importer -- pictures usa
   ```

4. Load them, with the credit their owner asked for. It is shown under each picture:

   ```bash
   DATABASE_URL=postgresql://kompanion:kompanion@localhost:5433/kompanion dotnet run --project src/Kompanion.Importer -- pictures usa --load --credit "the agreed wording"
   ```

Loading makes that army's pictures match the folder, so to withdraw one, take its file out and load again. To withdraw them all, load an empty folder. A browser may keep its own copy for up to a day.

Each picture is saved again in two sizes, which also removes anything hidden in the file, such as where a photo was taken. Like the unit data, pictures are served only to signed-in players and are never committed. A unit that is dropped from a new edition loses its picture.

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
