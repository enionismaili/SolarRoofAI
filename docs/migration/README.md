# PostgreSQL readiness and migration plan

PR #3 introduced reproducible checks and planning. PR #4 adds an
[isolated PostgreSQL schema and EF Core 10 tooling](postgresql-schema.md).
**MySQL/MariaDB remains authoritative and the application still uses EF Core 9/Pomelo.**
No production database/schema change, dataset import, imagery movement or deployment occurs.
The four production assemblies and existing `ci.yml` are unchanged.

## Readiness checks

| Workflow | Isolated scope |
| --- | --- |
| `ci.yml` | Existing 129 .NET tests, Release build, MySQL EF model drift, Production startup |
| `postgres-schema-ci.yml` | Isolated EF Core 10 schema, fresh PostgreSQL migrations, round trips, constraints and model drift; footprint import; history copy from MariaDB 10.11 |
| `postgis-ci.yml` | `postgis/postgis:17-3.5`, PostgreSQL 17/PostGIS 3.5; synthetic spatial SQL twice |
| `docker-verify.yml` | Real existing Dockerfile build; disposable Production container, HTTP/auth/non-root/storage checks |
| `database-audit-ci.yml` | SELECT-only audit on synthetic MySQL 8.0 and MariaDB 10.11 services |

All run for PRs targeting main and pushes to main, on GitHub-hosted Ubuntu, with
read-only repository permissions and timeouts. No production secrets or external
customer databases are used. No image is published. Services and disposable databases
are destroyed by the Actions job teardown; Docker smoke explicitly removes its
container/volumes/network with `always()`. Spatial fixtures roll back, including when
psql disconnects after failure. Failure diagnostics contain only disposable CI state.
This describes workflows, not independently verified branch-protection requirements.

The requested image tag is listed by the [image maintainers](https://hub.docker.com/r/postgis/postgis)
and its availability/runtime behavior is verified by actually pulling and running it
in CI. The workflows follow [GitHub's service-container model](https://docs.github.com/en/actions/tutorials/use-containerized-services/create-postgresql-service-containers).
Tags may move; future reproducibility work can pin reviewed image digests. The SQL
asserts PostgreSQL major 17 and PostGIS 3.5 at runtime and prints their patch versions.
Docker remains unnecessary on the MacBook; these image checks run in hosted CI only.

`tests/postgis/smoke.sql` uses longitude=X, latitude=Y, SRID 4326. It checks valid
GeoJSON ingestion, interior/edge/vertex/outside points, 10m versus 40m distances with
a 25m threshold, two nearby candidates, valid GiST indexes for geometry and geography,
invalid polygons, mismatched SRIDs and explicit detection of unknown SRID 0.
[ST_Covers](https://postgis.net/docs/ST_Covers.html) includes the boundary;
[ST_DWithin on geography](https://postgis.net/docs/ST_DWithin.html) uses meters.
There is no degree-to-meter assumption or new production candidate ranking rule.
The tiny fixtures establish function/index creation readiness, not large-dataset
performance or index-plan selection. Comparison against existing MySQL/C# selection
is covered by the [footprint import](footprint-import.md). The extension is enabled in the
disposable service before testing.

The Docker smoke disables external providers, uses an unreachable container-loopback
MySQL endpoint and a disposable API key. A dedicated disposable bridge publishes HTTP only on runner loopback; no production
credentials are supplied. `/` must return 200, `/health` 200/Healthy and unauthenticated `/api/analyses`
401. It checks the configured `app` user, PID 1's effective UID and writable
`/app/Storage`. Database-dependent `/health/ready` is not required to succeed.

## Approved future sequence

1. Inventory and preserve the authoritative MySQL/MariaDB source; verify backups and
   rehearse restoration before migration work.
2. Provision an isolated PostgreSQL/PostGIS target with explicitly approved versions,
   access controls and storage/recovery configuration.
3. PR #4 establishes a **new provider-specific EF migration baseline** in isolated
   tooling; production provider adoption still requires separate approval. Do not reinterpret
   the existing MySQL migration chain
   as PostgreSQL DDL or mark old migrations as applied without a reviewed strategy.
4. Migrate historical application data, preserving identifiers, relationships,
   timestamps, statuses, recorded assumptions and original results.
   [Rehearsed on test data](history-copy.md).
5. Reimport the Microsoft reference dataset into PostGIS with recorded provenance.
6. Reconcile records, relationships, imagery, geometry semantics and application
   behavior, including errors/recovery and interrupted jobs.
7. Perform the controlled, write-frozen cutover described in the checklist.
8. Retain a tested rollback/recovery path and source backup until retention criteria
   and post-cutover reconciliation are satisfied.

## Two different footprint tables

`BuildingFootprints` is the large imported Microsoft reference dataset, created by
the current importer. Reimporting it is separate from migrating analysis history.
`AnalysisBuildingFootprints` contains the footprint selected for a particular
analysis, linked by AnalysisId, with source/version and selection metadata. Preserve
that recorded footprint and association. A newer dataset must never silently rewrite
historical analysis results. Similarly, RoofSegments represent user/segment geometry;
a 2D dataset footprint must not be reclassified as a measured roof face.

## Historical data mapping to investigate

| Source | Target considerations; decisions require later validation |
| --- | --- |
| GUID columns | PostgreSQL UUID; inspect char/binary storage and byte order, round-trip existing IDs without regeneration |
| datetime | PostgreSQL timestamp/timestamptz chosen after verifying actual UTC semantics, precision and legacy zero/invalid dates |
| double | double precision; check finite values, bounds and rounding-sensitive outputs |
| booleans | boolean; inventory tinyint/bit/null variants and reject unexpected encodings |
| strings | text/varchar; check lengths, Unicode, casing, collation/uniqueness and trailing-space behavior |
| imagery BLOB | bytea or separately approved object-store backfill; preserve bytes and fallback retrieval until reconciliation |
| GeoJSON | geometry with verified shape type/SRID/axis order; retain historical source/provenance as required |

Do not assign SRID 4326 merely to relabel unknown/projected coordinates. Transform only
from a known source CRS. Classify invalid geometries and coordinate ranges explicitly;
no silent repair or result changes. A geometry typmod can assign a known SRID to SRID
0 input, so source CRS validation must precede later ingestion.

Imagery may use an R2 object key, legacy BLOB or local fallback file. Object keys alone
do not identify the physical store or guarantee existence. Later work must inventory
storage provenance, preserve retrievability and explicitly report missing objects.
Local container files may be ephemeral. PR #3 moves/deletes no imagery and makes no
R2 calls. See [audit planning](source-database-audit.md) and [cutover checklist](cutover-checklist.md).

## Deferred and unverified

No live source audit has been run. Synthetic MariaDB 10.11 coverage is not validation
of the legacy MariaDB 10.2 server. Existing MyISAM, configured server-version mismatch,
lifecycle/revision fixes, transactional migration consistency, target infrastructure,
EF Core 10/Npgsql, PostGIS production queries, TickerQ and actual data transfer remain
separate work. Readiness checks do not establish zero-loss migration or recovery.
