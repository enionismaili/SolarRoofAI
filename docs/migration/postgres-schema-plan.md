# Isolated PostgreSQL Schema Implementation Plan

**Goal:** Establish an independently tested PostgreSQL baseline without changing the running MySQL application.
**Architecture:** A separate .NET 10 solution contains Domain, EF Core 10 schema tooling and dedicated real PostgreSQL tests. The approved PR #4 specification is the execution authority; implementation proceeds inline.
**Tech stack:** EF Core/Design 10.0.13, Npgsql EF/PostGIS 10.0.3, PostgreSQL 17/PostGIS 3.5.

## Constraints and review focus

Existing production sources, MySQL migrations, solution, package versions, Dockerfile and workflows stay byte-identical. No real database access, dataset imports or deployment. Only synthetic disposable CI databases. Explicit project/context/startup arguments for new EF commands.

Review unknown SRID coercion, non-UTC timestamps, independently fresh migrations, required/unique/cascade relationships and accidental cross-graph dependencies. Tests must exercise each.

## Tasks

- [x] 1. Add isolated solution/project, context and dedicated factory. Resolve exact packages; build Release with warnings as errors. Factory accepts only an explicitly selected loopback `solarroof_pg_test_` target; missing configuration uses a non-listening inspection placeholder.
- [x] 2. Add Domain mappings and persistence-only ReferenceBuildingFootprint. Generate InitialPostgreSql and review SQL. Use generic geometry with explicit SRID/type/validity/dimension/extent checks to reject unknown SRID at the database boundary. Verify unchanged MySQL source graph.
- [x] 3. Add dedicated tests and GitHub PostGIS service workflow. Verify metadata, round trips, relationships, database constraints, safety, repeat/fresh migrations and drift. Run existing 129 tests and independent dependency checks.
- [x] 4. Document exact commands, mappings and remaining PR #5/#6 work. Review diff, push approved branch, open PR, inspect all existing/new CI and GitGuardian results. Record actual evidence and any adjustments.

## Implementation evidence and decisions

- Tooling restored and built independently with zero warnings/errors; EF CLI works with the class library directly.
- Exact proposed package versions were available. Relational 10.0.13 was added explicitly after tests exposed a transitive 10.0.4/10.0.13 mismatch; no existing graph was upgraded.
- SQL review found reference string types incorrectly affected by Domain scalar mapping. A dedicated test failed, mapping was scoped to Domain, then all 9 model tests passed. The unpublished initial migration was corrected before push and reports no drift.
- All 129 existing tests passed locally; Release build has zero warnings/errors. Existing production/test sources, MySQL migrations, original solution, workflows and Dockerfile compare byte-identical to bfea106.
- Draft PR #4 starts disposable hosted verification before the final documentation/evidence commit. Hosted verification is now complete: 43 new tests, all existing CI, Docker, audit and GitGuardian checks pass.

- Independent final review found no actionable correctness findings. Detailed evidence and deviations: [validation record](postgres-schema-validation.md). Final documentation changes trigger another full PR check run.
