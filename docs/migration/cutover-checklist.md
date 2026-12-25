# Future cutover and rollback checklist

The [history copy](history-copy.md) was rehearsed on test data only. That ticks no box below:
each item is about the real source.

This is a planning checklist, not permission to execute a cutover. Assign owners,
maintenance window, expected duration, stop/go criteria and a tested rollback point.
Record evidence for each item; do not infer readiness from successful CI alone.

## Before scheduling

- [ ] Inventory the authoritative source, actual versions, engines, collations,
      identifiers, migration history, data volume and read/write clients.
- [ ] Take verified backups covering transactional **and nontransactional** tables,
      application history, configuration and required local imagery storage.
- [ ] Rehearse restoring backups into an isolated environment; measure recovery time
      and verify consistency, relationships and historical imagery retrieval.
- [ ] Verify target versions, PostGIS extension, new provider-specific schema baseline,
      constraints, indexes, access controls, UTC/UUID mappings and backup/restore behavior.
- [ ] Rehearse historical transfer with IDs and relationships preserved, reference
      dataset reimport/version recorded, and analysis footprints left historically intact.
- [ ] Reconcile per-table counts, status distributions, references, NULLs, duplicates,
      geometry/SRID/axis order, original results and sampled end-to-end behavior.
- [ ] Verify R2/legacy BLOB/local-file imagery provenance and retrieval. Explicitly
      inventory missing objects/files and agree their treatment; do not silently discard.
- [ ] Test interruptions, retries/recovery, rollback and monitoring with representative
      data. Define measurable error, latency, integrity and availability thresholds.

## Controlled cutover

- [ ] Confirm go/no-go approvals and that the verified rollback environment is usable.
- [ ] Freeze all source writes, including API traffic, workers, importers, scheduled
      tasks and manual clients; drain or explicitly reconcile queued/in-flight analyses.
- [ ] Capture the final source consistency point and verify a restorable backup. MyISAM
      consistency needs an explicit strategy; read-only queries alone are insufficient.
- [ ] Perform final synchronization using the rehearsed process. Record transfer IDs,
      reconciliation results and retry/idempotency evidence.
- [ ] Recheck counts, relationships, historical footprints/results and imagery while
      writes remain frozen; stop on unexplained discrepancies.
- [ ] Switch application configuration using the approved release procedure and verify
      no clients continue writing to the old source. Avoid an unplanned dual-writer state.
- [ ] Run liveness/readiness, authenticated read/write, analysis pipeline, imagery,
      error-path and worker recovery smoke tests against the target.
- [ ] Reopen writes only after agreed validation. Record the first accepted target write.
- [ ] Monitor defined thresholds, data integrity, background backlog and customer-visible
      behavior. Keep rollback owners available throughout the observation window.

## Rollback and recovery

- [ ] Before target writes: freeze traffic, stop target workers, restore the approved
      source configuration, and validate the preserved source consistency point.
- [ ] After PostgreSQL accepts new writes: freeze writes again and inventory **all**
      target-only inserts/updates/deletions and imagery changes. Switching a connection
      string back is not a complete rollback and may lose data.
- [ ] Use an implemented, rehearsed reverse reconciliation or recovery procedure with
      conflict handling, identifiers/relationships preserved and validated replays.
      If none exists, escalate for an explicit recovery/loss decision; do not promise
      zero loss or discard target writes silently.
- [ ] Reconcile queue state, in-flight work, external imagery objects and client retries
      so replay neither duplicates completed work nor loses accepted requests.
- [ ] Validate restored functionality, authentication, data relationships and imagery;
      document incident/cutover outcome and recovery measurements.
- [ ] Retain protected source/target backups and transfer evidence until the approved
      retention and reconciliation criteria are met. Decommissioning is a separate action.
