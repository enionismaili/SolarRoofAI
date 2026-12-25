# Footprint import and lookup on PostGIS

This is the reference import that `postgresql-schema.md` planned as "PR #5" (GitHub PR 5 is
something else: the fix for interrupted MySQL imports). The API still reads MySQL. Nothing
here is referenced by it, and the command accepts only a disposable loopback database.

`tooling/SolarRoofAI.PostgreSql.Footprints` holds the importer, an `IRoofGeometryProvider`
for PostGIS and a small command. It adds no tables or migrations.

## Import

For each tile of the chosen regions, in one transaction:

1. Download and stream the file into a temporary table. No tile is held in memory.
2. Check every line. Bad lines are left out and counted by reason.
3. Drop exact copies: repeats in the file, then polygons already stored.
4. Insert, with the database CHECK constraints as the last guard.

An interrupted run leaves whole tiles or nothing. Running it again downloads the files again
and adds only what is missing. It never deletes.

| Situation | Result |
| --- | --- |
| Tile already has rows from another dataset version | `OtherVersionPresent`: left alone, not downloaded. Outlines differ between versions, so mixing them would store buildings twice. |
| File ends in the middle of a line | `Incomplete`: nothing written. .NET's gzip reader reports a cut file as a normal end, so this is checked explicitly. A cut that falls exactly on a line end is not detected. |
| Unknown quadkey, empty file, or over 1% of lines rejected | `Refused`: nothing written. |
| Same polygon in two countries' files for a border tile | Stored once. |
| Two imports at once | The second waits for each tile, then finds the rows already stored. |

"Exact copy" means the same coordinates in the same order. The same building drawn slightly
differently is not detected.

### Coordinates

GeoJSON is WGS 84 longitude/latitude by definition, and nothing in the file proves it was
followed. A line is accepted as SRID 4326 only if it declares no other CRS, its values are in
range, and it lies in the tile it was published under, within 0.01 degrees. The last check
catches swapped axes, which are in range for Kosovo. Any other coordinate system is
rejected, not transformed.

### Outlines that cross themselves

PostGIS cannot store an outline that crosses itself, and the real Kosovo files have 9. Leaving
them out would do more than lose 9 buildings: a lookup on one of them answers with the
neighbouring building. So the importer stores a repaired geometry, which only the index uses,
and keeps the original text and area, which give the answer. They are reported as `Repaired`.
If the repair changes the area by more than 2%, the outline is rejected instead.

This lists the repaired rows:

```sql
SELECT "Id" FROM "BuildingFootprints"
WHERE NOT ST_OrderingEquals("Geometry", ST_GeomFromGeoJSON("GeoJson"));
```

### Area

`FootprintAreaM2` is computed by `FootprintGeometry.AreaM2`, the same code as today, so panel
estimates do not move. For the real Kosovo buildings it is 0.63 to 0.66% below PostGIS's area on
the ellipsoid.

## Lookup

`PostgreSqlFootprintProvider` uses the GiST index to find candidates and leaves the choice to
`FootprintGeometry`, as the MySQL provider does. Overlapping buildings are taken west to
east, which is the order MySQL's index normally gives without promising it.

The [parity cases](../../tests/footprint-parity/README.md) run in CI against both the current
MySQL code and PostGIS. Known differences:

- **Bad outlines.** MySQL also stores outlines that this import rejects: open ones, and ones
  that cross themselves so badly that a repair changes their area. The Kosovo files have none.
- **Very wide buildings.** MySQL misses a building when the point is more than about 400 m east
  of its western edge. PostGIS finds it. One building in Kosovo is that wide.
- **More than 64 candidates.** MySQL looks at 64 at most. PostGIS has no limit.

## Measurements

The real Kosovo files, release of 3 February 2026: 737,149 buildings in 9 tiles, 57 MB
compressed. PostgreSQL 17/PostGIS 3.5 and MariaDB 10.2 ran in local containers on one machine,
one at a time, on 25 December 2026. Compare them with each other, not with a real server.

| | PostGIS | MariaDB 10.2, current code |
| --- | --- | --- |
| First import | 35 s | 22 s |
| Import again, nothing new | 26 s | not measured |
| Lookup, median / p95 | 0.6 / 1.0 ms | 3.6 / 12 ms |
| Table | 345 MB | 273 MB |
| Indexes | 51 MB | 52 MB |

- All 737,149 buildings were stored, 9 of them repaired. None was rejected or repeated.
- Both chose the same building, distance and area at all 20,009 points: 20,000 on or near
  random buildings, and one on each repaired outline. None of these points is inside two
  buildings at once; the parity cases cover that.
- Lookup times are for 4,000 points, with data in memory and MariaDB's query cache off. With
  the cache on, asking again for the same coordinate took about 0.3 ms.
- MariaDB's index narrows by longitude first, so each lookup reads a north-south strip of the
  country. The GiST index narrows both directions.
- The original GeoJSON text is 192 MB of the PostGIS table and the geometry 90 MB. Dropping
  the text would save about half, but it gives the answer and is stored with each analysis.

## Commands

```sh
export SOLARROOF_PG_TEST_CONNECTION="Host=127.0.0.1;Port=5432;Database=solarroof_pg_test_footprints;Username=<user>;Password=<password>"
dotnet run --project tooling/SolarRoofAI.PostgreSql.Footprints -- import
dotnet run --project tooling/SolarRoofAI.PostgreSql.Footprints -- benchmark
```

`import` applies the schema migration, then downloads Microsoft's Kosovo files (about 57 MB).
It exits with 1 unless every tile was imported. An optional argument replaces the URL of the
tile list. `benchmark` reports sizes, lookup times and the query plan for what is stored.

## Not done

- The real dataset has been imported only into a disposable local database.
- The tile list address, the one the API uses, still works but serves the release of 3 February
  2026. [DataHub](https://datahub.io/commons/microsoft-building-footprints) lists one of 12
  November 2026 under another host. Which one to import is still to be decided.
- No use by the API: Npgsql is not in its dependency graph, and switching is a separate step.
- No upgrade from one dataset version to the next.
