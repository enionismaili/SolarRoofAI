# Footprint parity cases

The rule for which building a coordinate belongs to, as data. Both databases are tested
against the same files, because their EF Core versions cannot be loaded in one test project.

- `buildings.geojsonl`: 137 synthetic buildings in Microsoft's line format, tile `120233301`.
  Besides plain buildings: a courtyard, a shared wall, an overlap, a building published three
  times, a hall 230 m long, and two buildings equally far from a point.
- `selections.csv`: 185 coordinates and the expected answer. `building` is the line number of
  the first building with that polygon. Written by the current `FootprintImporter` and
  `MySqlFootprintProvider` running on MariaDB 10.2.

| Test | Path |
| --- | --- |
| `SolarRoofAI.Tests/FootprintParityTests.cs` | current MySQL code, on SQLite |
| `tests/PostgreSqlSchemaTests/FootprintParityTests.cs` | PostGIS import and lookup |

If a deliberate change to the rule breaks one of them, update `selections.csv` and make both pass.
