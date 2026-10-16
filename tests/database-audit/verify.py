#!/usr/bin/env python3
"""CI-only tests against disposable synthetic databases. No production defaults."""
import importlib.util
import json
import os
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('audit', ROOT / 'scripts/database-audit/audit.py')
audit = importlib.util.module_from_spec(spec)
spec.loader.exec_module(audit)


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def main():
    # This test harness requires an explicit loopback service port and temp files.
    port = int(os.environ['AUDIT_CI_PORT'])
    directory = Path(os.environ['RUNNER_TEMP'])
    reader = directory / 'audit-reader.cnf'
    admin = directory / 'audit-admin.cnf'
    for path, user, password in [(reader, 'audit_reader', 'disposable-audit-reader'),
                                 (admin, 'root', 'disposable-audit-root')]:
        path.write_text(f'[client]\nhost=127.0.0.1\nport={port}\nuser={user}\npassword={password}\n')
        path.chmod(0o600)
    try:
        root_command = ['mysql', '--defaults-file=' + str(admin), '--batch']
        subprocess.run(root_command, input=(Path(__file__).with_name('fixture.sql')).read_text(),
                       text=True, check=True, capture_output=True)

        invalid = directory / 'audit-invalid.cnf'
        try:
            for extra in ['init-command=DELETE FROM Analyses\n', '  init-command=DELETE FROM Analyses\n']:
                invalid.write_text(reader.read_text() + extra)
                invalid.chmod(0o600)
                try:
                    audit.Client('mysql', invalid, 'audit_full')
                except ValueError:
                    pass
                else:
                    raise AssertionError('Unsafe client configuration accepted')
        finally:
            invalid.unlink(missing_ok=True)

        # Exact snapshots ONLY of synthetic fixture rows; kept in memory, never logged.
        # SELECT compares all columns, including blobs and nullable fields, not just counts.
        def snapshot():
            snapshots = {}
            for database in ('audit_full', 'audit_sparse', 'audit_empty'):
                client = audit.Client('mysql', admin, database)
                tables = client.query("SELECT TABLE_NAME AS name FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_TYPE = 'BASE TABLE'")
                for row in tables:
                    result = client.query(f'SELECT * FROM {audit.identifier(row["name"])}')
                    snapshots[(database, row['name'])] = sorted(json.dumps(r, sort_keys=True) for r in result)
            return snapshots

        before = snapshot()
        commands = []

        class RecordingClient(audit.Client):
            def query(self, sql):
                commands.append(sql)
                return super().query(sql)

        reports = {}
        for database in ('audit_full', 'audit_sparse', 'audit_empty'):
            client = RecordingClient('mysql', reader, database)
            reports[database] = audit.audit(client)
            repeated = audit.audit(client)
            require(reports[database]['application'] == repeated['application'], f'Repeated counts changed for {database}')
            require(reports[database]['migration_history'] == repeated['migration_history'], 'Repeated migration history')
        full = reports['audit_full']
        require(full['server'][0]['database_name'] == 'audit_full', 'Database identification')
        require(full['server'][0]['engine'] in ('MariaDB', 'MySQL-compatible'), 'Server engine')
        tables = {row['table_name']: row for row in full['tables']}
        require(tables['RoofSegments']['engine'] == 'MyISAM', 'MyISAM metadata')
        require(tables['Analyses']['engine'] == 'InnoDB', 'InnoDB metadata')
        require(any(row['constraint_type'] == 'FOREIGN KEY' for row in full['keys']), 'FK metadata')
        require(any(row['constraint_type'] == 'PRIMARY KEY' for row in full['keys']), 'PK metadata')
        require(any(row['column_name'] == 'AnalysisId' for row in full['indexes']), 'Index metadata')
        app = full['application']
        require([app[t]['exact_rows'] for t in audit.APP_TABLES] == ['6','3','2','1','1'], 'Exact application counts')
        require(app['BuildingFootprints']['estimated_rows'] == '2', 'Reference dataset metadata count')
        checks = app['Analyses']['checks']
        require(checks['coordinates']['invalid_rows'] == '1', 'Invalid coordinates counted')
        require(checks['unexpected_nulls']['Latitude'] == '1', 'NULL coordinates counted')
        require(checks['unexpected_nulls']['Status'] == '1', 'NULL status counted')
        require({r['status']: r['exact_rows'] for r in checks['statuses']} ==
                {'Completed':'2','Failed':'1','Pending':'1','[NULL]':'1','[UNEXPECTED]':'1'}, 'Status buckets')
        require(checks['imagery'] == {'object_key_present':'2','legacy_bytes_present':'2','both':'1','neither':'3'}, 'Imagery readiness counts')
        require(app['RoofSegments']['checks']['identifiers'] == {'duplicate_groups':'1','excess_rows':'1'}, 'Duplicate identifiers')
        require(app['RoofSegments']['checks']['orphan_references']['orphan_rows'] == '1', 'Orphan segment')
        require(app['RoofModels']['checks']['orphan_references']['orphan_rows'] == '1', 'Orphan model')
        require(app['SolarSummaries']['checks']['one_to_one']['duplicate_analysis_groups'] == '1', 'Duplicate one-to-one links')
        require(full['migration_history'] == [{'migration_id':'20260101000000_SyntheticBaseline','product_version':'9.0.10'}], 'EF history')
        sparse = reports['audit_sparse']['application']
        require('skipped' in sparse['RoofSegments'], 'Missing table explicitly reported')
        require('skipped' in sparse['Analyses']['checks']['coordinates'], 'Missing columns explicitly reported')
        require('skipped' in sparse['Analyses']['checks']['imagery']['both'], 'Unknown imagery buckets not guessed')
        require('skipped' in sparse['RoofModels']['checks']['orphan_references'], 'Missing AnalysisId handled')
        require(all('skipped' in row for row in reports['audit_empty']['application'].values()), 'Empty schema')
        require('skipped' in reports['audit_empty']['migration_history'], 'Absent migration history')
        metadata = audit.audit(RecordingClient('mysql', reader, 'audit_full'), metadata_only=True)
        require('exact_rows' not in metadata['application']['Analyses'], 'Metadata-only mode skips counts')
        require(all(re.match(r'^SELECT\b', sql.strip(), re.I) for sql in commands), 'Every submitted audit statement is SELECT')
        require(not any(re.search(r'\bFROM\s+`?BuildingFootprints`?\b', sql, re.I) for sql in commands), 'No reference dataset scan')
        require('sentinel-private' not in json.dumps(reports), 'Source data leaked in report')
        for forbidden in ['UPDATE Analyses SET Status = NULL', 'SELECT 1 INTO OUTFILE \'/tmp/not-allowed\'', 'SELECT 1; DELETE FROM Analyses']:
            try:
                audit.select_only(forbidden)
            except ValueError:
                pass
            else:
                raise AssertionError('SELECT guard accepted mutation')

        # Independently establish that the account has only SELECT grants; do not
        # attempt a potentially successful mutation just to prove it is restricted.
        grants = subprocess.run(['mysql', '--defaults-file=' + str(reader), '--batch', '--skip-column-names'],
                                input='SHOW GRANTS;\n', text=True, check=True, capture_output=True).stdout.splitlines()
        require(all(re.match(r'^GRANT (USAGE|SELECT) ON ', grant) for grant in grants), 'Reader has excess privileges')
        require(sum(grant.startswith('GRANT SELECT ON ') for grant in grants) == 3, 'Expected three SELECT-only schemas')

        # Exercise the actual user CLI too. No report contents printed to CI.
        cli = subprocess.run([sys.executable, str(ROOT/'scripts/database-audit/audit.py'),
                              '--defaults-file', str(reader), '--database', 'audit_full'],
                             capture_output=True, text=True, check=True)
        require(json.loads(cli.stdout)['application'] == full['application'], 'CLI counts differ from verified report')
        require(snapshot() == before, 'Audit modified synthetic source rows')
        print('PASS: metadata, aggregates, sparse/empty schemas, repeatability, CLI, SELECT-only privileges, no data leaks or row modifications')
        print(f'PASS: {len(commands)} submitted audit SELECTs; no BuildingFootprints source scan')
    finally:
        reader.unlink(missing_ok=True)
        admin.unlink(missing_ok=True)


if __name__ == '__main__':
    try:
        main()
    except subprocess.CalledProcessError as error:
        # Fixture is synthetic, but do not train operators to dump SQL or credentials.
        print(f'CI database operation failed with exit code {error.returncode}', file=sys.stderr)
        sys.exit(1)
