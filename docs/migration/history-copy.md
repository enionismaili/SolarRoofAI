# Copying the analysis history to PostgreSQL

This is the rehearsal that `postgresql-schema.md` planned as "PR #6" (GitHub PR 6 is something
else: the footprint import). **It has only ever run on test data.** The API still uses
MySQL/MariaDB, and the command accepts only disposable loopback databases on both sides.

`tooling/SolarRoofAI.PostgreSql.History` copies the five tables of analysis history: `Analyses`,
`RoofSegments`, `SolarSummaries`, `AnalysisBuildingFootprints` and `RoofModels`. The reference
dataset `BuildingFootprints` is [imported again](footprint-import.md) instead.

## How it copies

1. Compare the source's tables, columns and types with the PostgreSQL model.
2. In one PostgreSQL transaction, copy every row and check every value.
3. Read the source a second time and compare every value with what was copied.
4. Commit only if both sides are the same.

The source is only read: SELECT is the only privilege the account needs. Images are held in
memory one or two at a time.

| Situation | Result |
| --- | --- |
| Interrupted | Nothing is stored. Run it again. |
| The source has a value or row PostgreSQL cannot take unchanged | `Refused`, with table, column, reason, count and the first five Ids. Nothing is stored. |
| The source changes during the copy | `SourceChanged`: nothing is stored. A change after the second reading is not noticed, so writes still have to be frozen for the real copy. |
| The target already has analyses | `TargetNotEmpty`: nothing is stored. `compare` tells whether they are the same. |
| Two copies at once | The second waits, then finds the rows. |

It refuses rather than repairs. What to do with, say, a roof model whose analysis is gone is a
decision about real data, and none has been looked at yet.

## Decisions

**Ids.** The source stores them as `char(36)` text, so there is no byte order to interpret. They
are kept as they are. A `binary(16)` column would be refused.

**Times are UTC.** MySQL's `datetime` has no time zone, so this rests on the code: every version
of the API in this repository's history wrote these columns from `DateTime.UtcNow`, and none used
the database's clock. Rows edited by hand could still be in local time. The report counts analyses
that started before they were created or lie in the future, which would be a sign of that. Both
databases keep microseconds, so nothing is rounded. Zero dates and `0001-01-01` are refused.

**Unfinished analyses are copied as they are.** On startup the API puts `Pending` and `Processing`
analyses back in its queue, and each one costs a Mapbox request. An API started on a copy would run
them again, also while the original still runs. Let them finish before the real copy.

**Images stay where they are.**

| Image | What happens |
| --- | --- |
| In R2 or the local folder (`ImageryObjectKey`) | The key is copied. The object is not touched: the new database points to the same one. |
| Old image inside the database (`ImageryBytes`) | The bytes are copied. The API can keep reading them the same way. |
| Key whose object is gone | Counted. The API already answers 404 for it today. |
| Key whose object is gone, but the old bytes are still in the row | Counted separately. The API answers 404 here too, but the image can be saved. |

Both databases sharing one image store has a consequence: deleting an analysis in one deletes the
image for the other. The command looks for objects only in a local folder. Looking in R2 is not
connected, because no real key has been used.

## Rehearsal, 25 December 2026

MariaDB 10.2.44, the version of the real server, and PostgreSQL 17/PostGIS 3.5, in local containers.

The current API wrote six analyses to MariaDB with its external providers switched off. One was
then turned into an old-style row with its image in the database. These were copied, then
multiplied to 2,000 analyses with 8,000 dependent rows and 594 MB of images in the database.

| Step | Time |
| --- | --- |
| `check` (before the 2,000 roof segments were added) | 4 s |
| `copy`, with the comparison | 23 s |
| Back up / restore MariaDB (`mysqldump`) | 3 s / 20 s |
| Back up / restore PostgreSQL (`pg_dump`) | 23 s / 25 s |

- Copy, restored MariaDB and restored PostgreSQL all had the same 10,000 rows, value for value.
- **Going back works before the switch.** The API ran on the restored MariaDB, returned both an old
  and a new image byte for byte, and accepted a new analysis.
- How many analyses the real database holds is not known, so neither is the real duration.

The tests in `HistoryCopyTests.cs` run in CI on MariaDB 10.2 and cover the table above, 15 kinds of
damage, Unicode, the smallest and largest numbers, and a 6 MB image hashed by both servers.

## Commands

```sh
export SOLARROOF_SOURCE_TEST_CONNECTION="Server=127.0.0.1;Port=3306;Database=solarroof_source_test_history;User=<user>;Password=<password>"
export SOLARROOF_PG_TEST_CONNECTION="Host=127.0.0.1;Port=5432;Database=solarroof_pg_test_history;Username=<user>;Password=<password>"
dotnet run --project tooling/SolarRoofAI.PostgreSql.History -- check [image folder]
dotnet run --project tooling/SolarRoofAI.PostgreSql.History -- copy [image folder]
dotnet run --project tooling/SolarRoofAI.PostgreSql.History -- compare
```

`check` writes nothing. `copy` applies the schema migration first. All three exit with 1 when
something is wrong.

The tests build their source from `tests/history-copy/source-schema.sql`, which is generated from
the API's migrations. CI fails when it is out of date. After adding a MySQL migration:

```sh
dotnet ef migrations script --project SolarRoofAI.Api --output tests/history-copy/source-schema.sql
```

## Not done

- **The real database.** The next step is a backup of it, restored into a local MariaDB, and
  `check` on that. It shows the size, the damage if any, and where the images are, without the tool
  ever connecting to the real server.
- **Going back after the switch.** Once the API writes to PostgreSQL, new analyses exist only there,
  and nothing copies them back. Until that is built, returning to MariaDB would lose them.
- The API on PostgreSQL. One difference to expect: it returns times from MySQL without a `Z`, and
  will return them with one.
