# Read-only source database audit

This utility inventories an explicitly selected MySQL/MariaDB schema. It does not
migrate, repair, export or modify source records. **Do not run it against the real
source as part of PR #3.** Later execution requires separate authorization and a
review of privileges, timing and expected scan cost.

## Design and privileges

`audit.sql` contains only SELECT statements over server metadata and
`information_schema`. Running that file alone produces the metadata portion.
`audit.py` runs those queries and checks visible base tables/columns before composing
fixed aggregate SELECT templates. This small standard-library runner is necessary
because static MySQL SELECTs cannot conditionally reference a missing table/column
without failing at parse time. It uses no stored procedures, dynamic server-side
PREPARE, session SET, administrative commands, DDL or DML.

Use a dedicated account granted **SELECT only** on the schema being audited (or all
seven named tables plus any other tables needed for the inventory). Information
schema visibility follows the account's source privileges. No global administrator,
FILE, EXECUTE, PROCESS, write, schema-change or grant privileges are needed. The
operator must confirm coverage: invisible objects are indistinguishable from absent
ones, so a restricted report is never proof that an object does not exist.

Key metadata comes directly from KEY_COLUMN_USAGE: a referenced table identifies an
FK, PRIMARY identifies the primary key, and other key constraints are unique keys.
MariaDB can hide TABLE_CONSTRAINTS from SELECT-only accounts, so the audit deliberately
avoids joining against that table. It does not request additional write privileges
to obtain metadata. The unchanged FK/PK assertions run on both server families.

The source tables scanned are Analyses, RoofSegments, SolarSummaries,
AnalysisBuildingFootprints and RoofModels. EF migration IDs and versions are metadata
and are also returned. BuildingFootprints receives **metadata estimates only**, in
both modes. No exact COUNT, geometry validation or other source-table scan is issued
against that potentially million-row reference dataset.

The SQL guard rejects non-SELECT and multi-statement input as defense in depth for
these templates. It is not a general SQL sandbox; fixed query review and SELECT-only
server privileges are the actual controls. The audit does not execute views or
stored functions. The CLI never prints SQL errors or partially completed reports.
The separate CI setup and test harness under `tests/database-audit/` are intentionally
not audit tools: they create disposable fixtures and verify privileges.

## Later authorized use

Requirements: Python 3.10+ and the MySQL CLI (tested with the Ubuntu MySQL 8.0
client). This client also connects to MariaDB servers. No Python packages, Docker
or application connection strings are required. Use an operator-created file outside
the repository with mode 0600 and only a `[client]` section:

```ini
[client]
host=YOUR_AUTHORIZED_HOST
port=3306
user=YOUR_SELECT_ONLY_ACCOUNT
password=YOUR_PASSWORD
# Add client-appropriate TLS verification settings for a remote connection.
```

Explicit host, port, user and password and owner-only file permissions are required.
Only those fields and documented TLS fields are allowed; init-command
and local-infile are rejected. The client is invoked without a shell, with the
explicit defaults file first, TCP, binary batch mode and local-infile disabled.
For each invocation, `MYSQL_TEST_LOGIN_FILE` points to an absent file inside a new
owner-only temporary directory, preventing a local `.mylogin.cnf` from overriding the
selected host/account. This [documented MySQL mechanism](https://dev.mysql.com/doc/refman/8.0/en/mysql-config-editor.html)
works with MySQL 8.0, which lacks the newer `--no-login-paths` flag. HOME is unchanged
and the temporary directory is cleaned up. Multiline options are
rejected so an indented init-command cannot bypass configuration validation. Never pass a password on
the command line or commit the file. Verify the selected client and its TLS options
against the target server before use; use certificate verification for remote access.

```sh
# Begin with inventory only. These are instructions, not an action taken by PR #3.
python3 scripts/database-audit/audit.py \
  --defaults-file /secure/path/audit-client.cnf \
  --database YOUR_AUTHORIZED_SCHEMA --metadata-only

# Full application aggregates, only after estimating their cost:
python3 scripts/database-audit/audit.py \
  --defaults-file /secure/path/audit-client.cnf \
  --database YOUR_AUTHORIZED_SCHEMA
```

Use `--client /path/to/mysql` for a non-default executable. `--timeout 30` bounds each client invocation;
it is **not** a guaranteed server-side query execution limit. Disconnect/cancellation
may not stop server work immediately. Schedule scans appropriately and arrange an
operator-managed server query limit if necessary. The tool does not issue SET or
KILL commands. Counts, grouping and NULL checks can scan the five application tables
multiple times; use metadata-only first. It is not a performance benchmark.

## Output and limitations

JSON contains schema/server/storage/collation metadata, estimated table sizes/counts,
PK/FK/index metadata, exact application counts, status buckets, imagery availability,
duplicate identifier groups, unexpected NULL counts and orphan/one-to-one link counts.
It never returns identifiers from source rows, individual coordinates, GeoJSON, image
bytes, object keys, credentials or raw analyses. Unrecognized status strings are
collapsed to `[UNEXPECTED]`; NULL has its own bucket. Expected status names are
normalized using trimmed, case-insensitive comparison.

Imagery key presence means non-NULL/nonblank; BLOB presence means non-NULL/nonempty.
The key-present and bytes-present counts each include the both-present group. Both
and neither are reported only when both columns are visible; missing columns produce
explicit skipped results, not guessed zeros. Keys do not prove that an R2 object or
local file still exists. No storage access is performed.

The five application table names and their known AnalysisId relationships match the
current EF model. Unexpected NULL checks cover model-required fields listed in the
runner and every visible NOT NULL column. This is not a complete semantic validator:
it does not validate every JSON field, UUID encoding or every possible custom FK.
Schema names/casing outside the existing application model need a reviewed extension.
Duplicate IDs and one-to-one links are aggregate groups, never offending source IDs.

All TABLE_ROWS and index cardinalities are labeled estimates, even when MyISAM can
report an exact count. Results are independent SELECTs, across separate client
sessions. They are **not a consistent database-wide snapshot**. Concurrent writes can
make cross-table counts disagree; MyISAM in particular has no transactional snapshot
guarantee. Do not add locks or claim snapshot consistency to hide this limitation.
Use an approved restored backup or coordinated write freeze for authoritative migration
reconciliation. An exact count describes that query, not a whole-database point in time.

CI verifies synthetic full, sparse and empty schemas on MySQL 8.0 and MariaDB 10.11,
including InnoDB/MyISAM, SELECT-only grants, identical source rows before/after, no
private sentinel values in reports, repeat runs and actual CLI output. This does not
certify the documented legacy MariaDB 10.2 deployment or any real source database.
Actual metadata estimates can vary between queries even without application writes.

Reports are metadata/aggregates only but can still reveal business volumes; keep any
later real-source report private and outside CI/public issue logs. No real audit report
or source credentials belong in this repository.
