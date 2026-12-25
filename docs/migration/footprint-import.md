# Footprint import and lookup on PostGIS

This is the reference import that `postgresql-schema.md` planned as "PR #5" (GitHub PR 5 is
something else: the fix for interrupted MySQL imports). The API still reads MySQL. Nothing
here is referenced by it, and the command accepts only a disposable loopback database.

`tooling/SolarRoofAI.PostgreSql.Footprints` holds the importer, an `IRoofGeometryProvider`
for PostGIS and a small command. It adds no tables or migrations.

## Import

For each tile of the chosen regions, in one transaction:

1. Download and stream the file into a temporary table. No tile is held in memory.
2. Check every line. Bad lines are counted by reason, never repaired.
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

### Area

`FootprintAreaM2` is computed by `FootprintGeometry.AreaM2`, the same code as today, so panel
estimates do not move. It is 0.63 to 0.66% below PostGIS's area on the ellipsoid for every
synthetic building in Kosovo's extent.

## Lookup

`PostgreSqlFootprintProvider` uses the GiST index to find candidates and leaves the choice to
`FootprintGeometry`, as the MySQL provider does. Overlapping buildings are taken west to
east, which is the order MySQL's index normally gives without promising it.

The [parity cases](../../tests/footprint-parity/README.md) run in CI against both the current
MySQL code and PostGIS. Known differences:

- **Invalid polygons.** MySQL stores a self-intersecting outline; PostGIS refuses it, so that
  building would be missing. How many exist in the real Kosovo files has not been measured.
- **Open rings.** MySQL accepts an outline whose last point is not its first. This rejects it.
- **Very wide buildings.** MySQL misses a building when the point is more than about 400 m east
  of its western edge. PostGIS finds it.
- **More than 64 candidates.** MySQL looks at 64 at most. PostGIS has no limit.

## Measurements

Synthetic data only: 737,149 buildings (the real Kosovo count) in 12 tiles and about 1,500
settlements, 56 MB compressed. PostgreSQL 17/PostGIS 3.5 and MariaDB 10.2 in local containers
on one machine, run one after another on 25 December 2026. Compare them with each other, not
with a real server. Lookups are from the second pass over the points on, with warm caches.

| | PostGIS | MariaDB 10.2, current code |
| --- | --- | --- |
| First import | 28 s | 18 s |
| Import again, nothing new | 21 s | not measured |
| Lookup, median / p95 | 0.6 / 1.0 ms | 0.4 / 0.9 ms |
| Table | 328 MB | 261 MB |
| Indexes | 51 MB | 54 MB |

- Both chose the same building, distance and area at all 5,100 points tested. 54 of those
  points were inside more than one building.
- PostGIS is not faster here. The current bounding-box index already serves this query well.
- The original GeoJSON text is 178 MB of the PostGIS table and the geometry 88 MB. Dropping
  the text would save about half, but it is what the API returns and stores with each analysis.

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

- No import of the real dataset. The tile check, the 1% limit and the number of invalid
  polygons are unverified against it.
- The default address of the tile list is the one the API uses. [DataHub's page on the
  dataset](https://datahub.io/commons/microsoft-building-footprints) (December 2026) says the
  host has changed twice and links newer releases elsewhere. Check it before a real import.
- No use by the API: Npgsql is not in its dependency graph, and switching is a separate step.
- No upgrade from one dataset version to the next.
