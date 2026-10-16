# PR #4 validation record

Baseline: `bfea1067d718ee110ba258fd92896a2f918902fa` (verified origin/main after PR #3).
Branch: `postgres-schema`; [pull request #4](https://github.com/enionismaili/SolarRoofAI/pull/4).
The records below cover implementation commit `8d0e7e00c8983b3f1884733faef964da385c3c05`;
the final documentation-only commit follows it. The PR check panel contains the final
head's rerun results, without requiring a self-referential commit hash in this document.

## Results

| Verification | Result / evidence |
| --- | --- |
| Existing Release build | Zero warnings and errors locally and in hosted CI |
| Existing tests | 129 passed: 48 unit/architecture, 74 regression, 7 HTTP integration; no skips |
| Existing application CI | [Passed](https://github.com/enionismaili/SolarRoofAI/actions/runs/38961905991), including MySQL model drift and Production startup/auth smoke |
| Isolated Release build | Zero warnings and errors locally and in hosted CI |
| New schema suite | 43 passed, zero failed/skipped: 9 model/safety and 34 real PostgreSQL cases |
| PostgreSQL schema CI | [Passed](https://github.com/enionismaili/SolarRoofAI/actions/runs/38961905822); PostgreSQL 17/PostGIS 3.5, two independently fresh databases, initial/repeated migration, cleanup |
| PostgreSQL drift and SQL artifact | No pending model changes; generated SQL matches the checked-in artifact byte-for-byte |
| PostGIS readiness | [Passed](https://github.com/enionismaili/SolarRoofAI/actions/runs/38961905609) |
| Existing Docker build/smoke | [Passed](https://github.com/enionismaili/SolarRoofAI/actions/runs/38961905614): HTTP, auth, non-root user and writable storage |
| MySQL/MariaDB audit verification | [Both passed](https://github.com/enionismaili/SolarRoofAI/actions/runs/38961905646) |
| GitGuardian Security Checks | Passed on `8d0e7e0`; no exclusions or settings changes |
| Independent final review | No actionable correctness findings; source/diff and hosted evidence review, no database access by reviewer |

The full new suite verifies tables and actual column metadata, UUID and UTC behavior,
legacy bytes/imagery metadata, nullable fields, exact text/GeoJSON, one-to-many and
one-to-one relationships, all required FKs, all one-to-one uniqueness constraints,
database cascades, Polygon/MultiPolygon round trips, SRID, identity and indexes,
unsupported/invalid/unknown-SRID/3D/empty/out-of-range geometry rejection, varchar
lengths, required reference fields, repeat migrations and independently fresh migration.

## Isolation and scope proof

The resolved `project.assets.json` graphs show API EF Core/Relational 9.0.10 + Pomelo
9.0.0 and no Npgsql; new tooling/tests show EF Core/Relational 10.0.13 + Npgsql 10.0.3
and no Pomelo/EF9. Domain retains no package dependencies.

`git diff --exit-code bfea106 --` across the existing four production projects, all
three existing test projects, SolarRoofAI.sln, Dockerfile and the four existing
workflows returned no differences. MySQL migration sources/snapshot are byte-identical.
The unrelated primary checkout's lifecycle/revision changes were preserved outside
this clean worktree. `git diff --check` passed.

## Adjustments and limits

- Added explicit Relational 10.0.13 to resolve a demonstrated tooling/test transitive
  patch mismatch, without modifying the existing application graph.
- Used generic PostGIS geometry plus explicit database constraints so SRID 0 is rejected
  rather than silently assigned 4326. Added non-empty, 2D and geographic extent checks.
- SQL review caught the reference varchar types being overridden by Domain mapping.
  A new test reproduced the defect; scoping that mapping to Domain made it pass.
  The unused, unpublished initial migration was corrected before publication.
- A draft PR enabled hosted real-database verification before the final documentation
  commit. Four coherent implementation commits remain the intended final history.
- GitGuardian initially flagged the CI-only literal username/password connection.
  Runtime composition from test-service environment variables removed the finding;
  only this PR's latest commit was rewritten with an exact remote-SHA lease and a
  local recovery branch. No actual service credential required rotation, and no
  scanner exclusions were introduced.
- Hosted Actions currently warn about v4 actions' Node runtime transition and the
  upcoming ubuntu-latest image change; builds/tests pass. The new workflow follows
  the existing workflow versions. Future runner/image updates remain maintenance work.
- Loopback/name checks cannot prove a target is disposable; only the new hosted service
  was used. No real database, production server, provider, R2 object or deployment was
  accessed or modified. The application remains on MySQL. No merge or auto-merge.
- Import/query benchmarks, CRS provenance, historical UUID/time conversion, imagery
  transfer, operational recovery and production cutover remain PR #5/#6 work; see
  [schema documentation](postgresql-schema.md) and the existing cutover checklist.
