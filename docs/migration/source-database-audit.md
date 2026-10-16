# Source inventory before a future migration

Use [the read-only audit utility](../../scripts/database-audit/README.md) only in a
separately authorized session. PR #3 tests synthetic databases and does not contact
the real source. The current source stays authoritative.

Before running, identify the exact schema, server identity, expected tables, read-only
account coverage, schema casing and acceptable load window. Record which storage
engines are actually in use. The configured MySQL version is not evidence of the
actual MariaDB server version. Restrict and verify SELECT permissions; do not reuse
application administrator credentials. Run metadata-only first and estimate application
row-scan cost. Missing metadata may mean insufficient visibility, not missing objects.

The report should cover:

- Server version/engine, database, collation, per-table engines and approximate sizes.
- Table-row estimates, PK/FK definitions, indexes, column types and nullability.
- Exact counts of the five application tables and counts by known/unknown/NULL status.
- Imagery key/BLOB presence, both/neither, and explicit skipped checks for absent columns.
- Duplicate identifiers, missing parents, one-to-one violations, coordinate bounds and
  unexpected NULLs where the known schema supports these checks.
- EF migration IDs/versions. Preserve the historical MySQL migration chain separately
  from any future PostgreSQL baseline.

Treat reference `BuildingFootprints` counts as estimates. Its later reimport validation
needs a separately approved provenance/count/geometry reconciliation strategy.
`AnalysisBuildingFootprints` is application history and must be reconciled exactly with
its original AnalysisId association. The audit never exports row identifiers, raw
records, individual coordinates, GeoJSON, BLOB bytes or imagery keys.

The utility submits independent SELECTs and does not acquire a database-wide snapshot.
MyISAM can take read locks and lacks transactional snapshot guarantees; even InnoDB
queries in separate sessions do not share a snapshot. Do not reconcile authoritative
counts while writes continue and claim they describe one instant. Use a verified
restored backup or approved write freeze for the later migration inventory. Query timeouts
are client limits, not guaranteed server cancellation. Protect resulting aggregate
reports because business volumes and schema names may still be sensitive.

Synthetic CI covers MySQL 8.0 and MariaDB 10.11, damaged relationships/nullable fields,
InnoDB/MyISAM, missing columns/tables and empty schemas. It checks SELECT-only grants,
repeatability of aggregates, before/after synthetic row equality and non-disclosure of
sentinel row values. It cannot establish compatibility, costs, completeness or consistency
on the real MariaDB 10.2 deployment. Arbitrary custom relationships, UUID byte ordering,
UTC validity, JSON validity and imagery-object existence need additional approved checks.

References: [MySQL privileges](https://dev.mysql.com/doc/refman/8.0/en/privileges-provided.html),
[MariaDB table metadata and estimates](https://mariadb.com/docs/server/reference/system-tables/information-schema/information-schema-tables/information-schema-tables-table).
