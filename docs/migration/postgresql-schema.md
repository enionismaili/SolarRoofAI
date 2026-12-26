# Isolated PostgreSQL schema (PR #4)

The API still uses EF Core 9/Pomelo and MySQL/MariaDB. This PR establishes a separate
schema baseline for future migration work; it does not switch the application provider,
import reference or historical data, move imagery, provision MSI, or deploy anything.

## Ownership and dependency boundary

```text
SolarRoofAI.sln                         SolarRoofAI.PostgreSql.slnx
  API (EF 9 / Pomelo 9)                   tooling/SolarRoofAI.PostgreSql.Schema
  Application / Infrastructure             EF 10 / Npgsql / PostGIS
  Domain <-------------------------------- Domain (unchanged, no packages)
  three existing test projects           tests/PostgreSqlSchemaTests
```

The [reference import](footprint-import.md) later added `tooling/SolarRoofAI.PostgreSql.Footprints`
to the PostgreSQL solution. It references Application, for the existing footprint geometry
code, and this schema library. The schema library itself still references Domain only.
The [history copy](history-copy.md) added `tooling/SolarRoofAI.PostgreSql.History`, which
references Infrastructure for the image stores and MySqlConnector for reading the source.

The new class library references Domain only. Its DbContext, design-time factory,
configurations, reference dataset model and migrations belong to that library. The
separate solution contained exactly that library, Domain and the new tests in PR #4. It
is not referenced by any existing production or test project. No API startup host is used:
the class-library design-time factory works directly with `dotnet-ef`.

Explicit package pins in the new tooling:

| Package | Version |
| --- | --- |
| Microsoft.EntityFrameworkCore | 10.0.13 |
| Microsoft.EntityFrameworkCore.Relational | 10.0.13 |
| Microsoft.EntityFrameworkCore.Design (PrivateAssets=all) | 10.0.13 |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.3 |
| Npgsql.EntityFrameworkCore.PostgreSQL.NetTopologySuite | 10.0.3 |

Restore also resolves Npgsql/Npgsql.NetTopologySuite 10.0.3, NetTopologySuite 2.6.0
and NetTopologySuite.IO.PostGis 2.1.0. The dedicated tests use Microsoft.NET.Test.Sdk
17.14.1, xUnit 2.9.3 and its Visual Studio runner 3.1.4. No versions in the existing
projects changed. The explicit Relational pin is necessary: the private Design
reference otherwise raises its version only in the tooling, while tests resolve the
provider's lower minimum, causing MSB3277. Both new projects now resolve 10.0.13.
The API still resolves EF Core/Relational 9.0.10 and Pomelo 9.0.0, without Npgsql.

## Schema and compatibility

| Table | Meaning and keys |
| --- | --- |
| Analyses | Existing analysis record, client-supplied UUID primary key |
| RoofSegments | Existing actual/user-drawn roof segments; many per analysis |
| SolarSummaries | Existing estimate; unique required AnalysisId |
| AnalysisBuildingFootprints | Historical selected footprint snapshot; unique required AnalysisId |
| RoofModels | Existing derived roof model; unique required AnalysisId |
| BuildingFootprints | New Microsoft reference dataset store; bigint identity primary key |

The four dependent application tables have required UUID foreign keys to Analyses
and database `ON DELETE CASCADE`. One-to-one AnalysisId indexes remain unique;
RoofSegments has a non-unique AnalysisId index. The reference dataset has no FK to
Analyses: deleting an analysis must not remove reference data.

Existing Domain types and historical `SolarRoofAI.Api.Domain` namespaces are reused
unchanged. UUID primary keys use `ValueGeneratedNever`, so PostgreSQL never replaces
historical IDs. Domain constructors may still assign new UUIDs in memory. Existing
doubles map to `double precision`, integers to `integer`, nullable bool to `boolean`,
and UTC DateTime values to `timestamp with time zone`. All existing nullability and
MaxLength annotations are retained. Unbounded strings, GeoJSON snapshots, assumptions,
warning codes and warnings remain `text`, preserving the original string rather than
normalizing it as jsonb. Text is not validated as JSON by this baseline.

Fluent mapping overrides the retained Domain `[Column(TypeName = "LONGBLOB")]` on
ImageryBytes with `bytea`. Object key/content type/source/attribution/capture timestamp
remain intact. No imagery read, move, backfill or deletion is performed.

### Historical UUID and UTC decisions

The decisions are recorded in [history copy](history-copy.md#decisions). They still have to be
checked against the real data. The reasons they were needed:

PostgreSQL UUIDs are not a MySQL binary-GUID conversion strategy. Audit the source
representation, byte ordering, validity, duplicates and FK relationships before
copying any historical identifiers. Do not regenerate IDs to hide invalid rows.

Npgsql accepts UTC DateTime for timestamptz and rejects ordinary Local/Unspecified
values; tests cover both rejected kinds and UTC round trips. No legacy timestamp
switch or automatic `SpecifyKind(..., Utc)` conversion is installed. PostgreSQL stores
an instant, not the originating timezone, and timestamp precision is microseconds
versus .NET's 100ns ticks. Fixtures use exactly representable microsecond values.
Historical MySQL `datetime` values have no timezone: PR #6 must establish provenance,
source timezone/DST rules and precision before conversion. Provider sentinel handling
(e.g. DateTime.MinValue/MaxValue infinity) must be considered during that data audit.
See [Npgsql date/time semantics](https://www.npgsql.org/doc/types/datetime.html).

## Reference geometry contract

`ReferenceBuildingFootprint` belongs to tooling, not Domain:

- Id: bigint identity BY DEFAULT; QuadKey: required varchar(16).
- DatasetVersion: nullable varchar(32), retained for reproducible imports.
- Geometry: required PostGIS `geometry`, with explicit database CHECK constraints.
- FootprintAreaM2: double precision; supplied metric area, never computed from degrees.
- GeoJson: required text, retained original representation.
- GiST on Geometry and B-tree on QuadKey. QuadKey is intentionally non-unique because
  each tile contains many buildings; no dataset-import deduplication policy is added.

Geometry accepts Polygon and MultiPolygon only, known SRID 4326, valid, non-empty,
2D coordinates within longitude [-180,180] and latitude [-90,90]. X is longitude and
Y latitude. `ST_SRID`, `GeometryType`, `ST_IsValid`, `ST_NDims`, `ST_IsEmpty` and extent
checks are enforced by PostgreSQL, including writes that bypass EF or use future COPY.

**Why no `geometry(Geometry,4326)` typmod?** PostGIS can assign that typmod's SRID to
an input with SRID 0. The baseline deliberately uses generic `geometry` plus an explicit
`ST_SRID("Geometry") = 4326` CHECK so unknown SRID is rejected without relabeling.
The database still enforces 4326 for every stored row; clients should read the CHECK
contract, not rely only on typmod introspection. Tests prove SRID 0 rejection through
both EF and raw SQL, and reject wrong SRID, points, lines, invalid, empty, 3D and
out-of-range geometries. This is an intentional implementation choice permitted by
the explicit-constraints requirement.

Constraints cannot establish whether coordinates labeled 4326 actually came from
that CRS. The [reference import](footprint-import.md) has to validate source CRS and
coordinate order, reject unknown sources, and explicitly transform verified non-4326 input rather than relabel it. Extent checks
catch gross errors, not every swapped-axis or misidentified-CRS case. Do not repair
invalid geometries silently. Handle antimeridian/polar data and dataset validation as
part of import design; the current fixtures exercise small synthetic polygons.
[Npgsql spatial setup](https://www.npgsql.org/efcore/mapping/nts.html) configures both
EF and the ADO.NET spatial plugin through `UseNetTopologySuite()`.

Keeping GeoJSON and binary Geometry duplicates coordinate information, adds row/TOAST,
backup and I/O costs, and the GiST adds index storage. The exact overhead depends on
vertex counts and compression; it is not necessarily exactly twice the original size.
The [import measurements](footprint-import.md#measurements) give the actual sizes.
The baseline does not enforce equivalence between the original GeoJSON and Geometry;
import validation must establish that correspondence and the metric area provenance.

## PostGIS and migrations

`HasPostgresExtension("postgis")` emits `CREATE EXTENSION IF NOT EXISTS postgis` in
`tooling/SolarRoofAI.PostgreSql.Schema/Migrations/20261016201601_InitialPostgreSql.cs`.
The associated designer and PostgreSqlDbContextModelSnapshot are provider-specific.
A second migration, `AddAnalysisRevision`, adds the column that detects conflicting writes.
The small [SQL review artifact](initial-postgresql.sql) is generated by EF and includes
the six tables, constraints, indexes and the PostgreSQL migration history entries.
Existing MySQL migrations/history are not copied, modified or marked applied here.

PostGIS binaries must exist on a future server and an authorized administrator must
provision the extension or grant appropriate extension-creation permission. Do not
assume the eventual application/migration role can install extensions. The disposable
CI role can create databases/extensions solely inside its test container. Production
role design, extension upgrades and MSI provisioning remain separate approved work.

## Verified commands (repository root)

Always identify the solution; there are now two. Building one does not upgrade or
restore the other's provider graph.

```sh
dotnet restore SolarRoofAI.sln
dotnet build SolarRoofAI.sln --configuration Release --no-restore -warnaserror
dotnet test SolarRoofAI.sln --configuration Release --no-build

dotnet restore SolarRoofAI.PostgreSql.slnx
dotnet build SolarRoofAI.PostgreSql.slnx --configuration Release --no-restore -warnaserror
# Works without a database; this is not the full integration suite.
dotnet test SolarRoofAI.PostgreSql.slnx --configuration Release --no-build --filter Category=Model

dotnet tool install dotnet-ef --tool-path /tmp/solarroof-pg-ef10 --version 10.0.13
```

These operations need no database. Unset `SOLARROOF_PG_TEST_CONNECTION` to use the
inspection placeholder (loopback port 1, no credentials). The factory reads no API
appsettings, DefaultConnection, user secrets or machine configuration. Always build
after edits before using `--no-build`.

```sh
/tmp/solarroof-pg-ef10/dotnet-ef migrations has-pending-model-changes \
  --project tooling/SolarRoofAI.PostgreSql.Schema \
  --startup-project tooling/SolarRoofAI.PostgreSql.Schema \
  --context PostgreSqlDbContext --configuration Release --no-build

/tmp/solarroof-pg-ef10/dotnet-ef migrations script \
  --project tooling/SolarRoofAI.PostgreSql.Schema \
  --startup-project tooling/SolarRoofAI.PostgreSql.Schema \
  --context PostgreSqlDbContext --configuration Release --no-build \
  --output docs/migration/initial-postgresql.sql
```

The baseline was generated with the following command; do not regenerate it on an
existing branch or delete already-applied history. Future approved schema changes
need a new descriptive migration name and refreshed review SQL.

```sh
/tmp/solarroof-pg-ef10/dotnet-ef migrations add InitialPostgreSql \
  --project tooling/SolarRoofAI.PostgreSql.Schema \
  --startup-project tooling/SolarRoofAI.PostgreSql.Schema \
  --context PostgreSqlDbContext --configuration Release
```

### Disposable integration execution only

The dedicated workflow provisions `postgis/postgis:17-3.5` and `mariadb:10.11`, sets
`SOLARROOF_PG_TEST_CONNECTION` and `SOLARROOF_SOURCE_TEST_CONNECTION` to their dynamically
mapped loopback services, and runs:

```sh
dotnet test SolarRoofAI.PostgreSql.slnx --configuration Release --no-build
```

Missing explicit configuration fails the integration suite; it never falls back to
SQLite, InMemory, a local application database, or silently skipped tests. Validated
connections require a literal loopback host and a database named
`solarroof_pg_test_<suffix>` (ASCII letters/digits/underscore, PostgreSQL identifier
length limit). This is an accidental-target safeguard, not proof of disposability:
a loopback tunnel can point elsewhere. Use only the freshly provisioned CI service;
never supply a production tunnel or use EF's `--connection` override to bypass the
factory. No `database update` against a user or production database is part of this PR.

The fixture creates unique databases from `template0` with no inherited PostGIS
extension/schema, applies migrations using the isolated context, and validates
PostgreSQL 17/PostGIS 3.5. Tests roll back their writes. A second independently fresh
database is migrated and migration reapplication preserves schema/history/data.
The fixture drops only database names it created; an always-run CI check verifies
cleanup. GitHub removes the entire container/network/volumes on completion or failure.
Tests use no Microsoft dataset, R2, Mapbox or PVGIS. No local Docker installation is
required. CI also checks model drift and byte-for-byte regeneration of the SQL artifact.

## Remaining work and limits

- Reference import, deduplication, CRS/GeoJSON validation, area provenance, benchmarks and
  selection parity: done, see [footprint import](footprint-import.md). The real Kosovo files
  were used in a disposable database only. Using PostGIS from the API remains.
- "PR #6": GUID/timezone decisions, historical copy, imagery compatibility and recovery were
  rehearsed on test data, see [history copy](history-copy.md). The inventory of the real source,
  a way back after the switch, and the cutover itself remain.
- No production connection, provider switch, startup migration, new lifecycle/revision
  entities, tenant model, infrastructure provisioning, image publishing or deployment.
- The image tag can receive upstream changes; CI asserts major versions. Synthetic tests
  establish schema correctness, not production scale, operational recovery or query speed.
- Existing source audit and [cutover checklist](cutover-checklist.md) remain applicable.

## Verification evidence

See the [PR #4 validation record](postgres-schema-validation.md) for test counts, hosted
run links, dependency isolation checks and implementation adjustments.
