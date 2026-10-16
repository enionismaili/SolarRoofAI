#!/usr/bin/env python3
"""Metadata and aggregate-only source inventory. Never run implicitly at app startup."""
import argparse
import configparser
import json
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path

APP_TABLES = ("Analyses", "RoofSegments", "SolarSummaries", "AnalysisBuildingFootprints", "RoofModels")
ONE_TO_ONE = ("SolarSummaries", "AnalysisBuildingFootprints", "RoofModels")
REQUIRED = {
    "Analyses": {"Id", "Latitude", "Longitude", "Status", "CreatedAtUtc"},
    "RoofSegments": {"Id", "AnalysisId", "GeoJson", "AreaM2", "Confidence"},
    "SolarSummaries": {"Id", "AnalysisId"},
    "AnalysisBuildingFootprints": {"Id", "AnalysisId", "GeoJson"},
    "RoofModels": {"Id", "AnalysisId"},
}
STATUSES = ("Pending", "Processing", "NeedsReview", "Completed", "CompletedWithWarnings", "Failed", "Cancelled")


def identifier(name):
    return '`' + name.replace('`', '``') + '`'


def select_only(sql):
    """Defense in depth for these fixed templates, NOT a general SQL sandbox."""
    sql = sql.strip().removesuffix(';').strip()
    if not re.match(r'^SELECT\b', sql, re.I) or ';' in sql:
        raise ValueError('Only single SELECT statements are permitted')
    tokens = re.sub(r"'[^']*'|`(?:``|[^`])*`", '', sql)
    if re.search(r'\b(INSERT|UPDATE|DELETE|ALTER|DROP|TRUNCATE|REPLACE|CREATE|CALL|SET|INTO|LOCK|LOAD_FILE|GET_LOCK|SLEEP|BENCHMARK)\b', tokens, re.I):
        raise ValueError('Statement is outside the read-only audit templates')
    return sql


class Client:
    def __init__(self, executable, defaults_file, database, timeout=30):
        # Use only the explicit operator-supplied client configuration. Reject
        # init-command/local-infile and other options that could add side effects.
        config = configparser.ConfigParser(interpolation=None)
        with Path(defaults_file).open() as source:
            config.read_file(source)
        allowed = {
            'host', 'port', 'user',
            'ssl-ca', 'ssl-cert', 'ssl-key', 'ssl-mode', 'ssl-verify-server-cert',
            'password',
        }
        if config.sections() != ['client'] or config.defaults() or set(config['client']) - allowed:
            raise ValueError('Use only a [client] section with connection/TLS options')
        if any('\n' in value for value in config['client'].values()):
            raise ValueError('Multiline client options are not permitted')
        if not all(config['client'].get(key, '').strip() for key in ('host', 'port', 'user', 'password')):
            raise ValueError('Explicit host, port, user and password are required')
        if Path(defaults_file).stat().st_mode & 0o077:
            raise ValueError('Client file must be accessible only by its owner')
        self.command = [executable, '--defaults-file=' + str(Path(defaults_file).resolve()),
                        '--protocol=TCP', '--binary-mode=1',
                        '--batch', '--local-infile=0', '--connect-timeout=5', '--database=' + database]
        self.timeout = timeout

    def query(self, sql):
        # SQL via stdin, credentials via protected file; never shell interpolation.
        # MySQL 8.0 lacks --no-login-paths. Its documented alternate-login-file
        # variable points into an owner-only temporary directory with no login
        # file. Never inherit an operator's .mylogin.cnf or redirect HOME.
        with tempfile.TemporaryDirectory(prefix='solarroof-audit-') as directory:
            environment = os.environ.copy()
            environment['MYSQL_TEST_LOGIN_FILE'] = str(Path(directory) / 'absent-login.cnf')
            result = subprocess.run(self.command, input=select_only(sql) + ';\n', text=True,
                                    capture_output=True, timeout=self.timeout, check=False, env=environment)
        if result.returncode:
            code = re.search(r'ERROR (\d+)', result.stderr)
            raise RuntimeError('Database SELECT failed' + (f' (code {code[1]})' if code else ''))
        lines = result.stdout.splitlines()
        if not lines:
            return []
        headers = lines[0].split('\t')
        return [dict(zip(headers, (None if value == 'NULL' else value for value in line.split('\t')), strict=True))
                for line in lines[1:]]


def metadata_queries():
    sql = Path(__file__).with_name('audit.sql').read_text()
    for section in re.split(r'^-- section: ', sql, flags=re.M)[1:]:
        label, query = section.split('\n', 1)
        yield label.strip(), select_only(query)


def audit(client, metadata_only=False):
    report = {name: client.query(sql) for name, sql in metadata_queries()}
    tables = {row['table_name']: row for row in report['tables']}
    columns = {}
    for row in report['columns']:
        columns.setdefault(row['table_name'], {})[row['column_name']] = row

    def has(table, *names):
        return tables.get(table, {}).get('table_type') == 'BASE TABLE' and all(
            name in columns.get(table, {}) for name in names)

    def missing(table, *names):
        return {'skipped': 'table/columns absent, not visible, or not a base table',
                'required_columns': list(names)}

    def count_where(table, condition, alias):
        return client.query(f'SELECT COUNT(*) AS {identifier(alias)} FROM {identifier(table)} WHERE {condition}')[0]

    report['consistency'] = 'Independent SELECTs; NOT a consistent database-wide snapshot, including MyISAM.'
    report['application'] = {}
    for table in APP_TABLES + ('BuildingFootprints',):
        if not has(table):
            report['application'][table] = missing(table)
            continue
        if metadata_only or table == 'BuildingFootprints':
            report['application'][table] = {'estimated_rows': tables[table]['estimated_rows'],
                                             'source': 'information_schema.TABLES; estimate, not exact',
                                             'data_checks': 'skipped; no source-table scan'}
            continue
        info = client.query(f'SELECT COUNT(*) AS exact_rows FROM {identifier(table)}')[0]
        info['checks'] = {}
        checks = info['checks']
        if has(table, 'Id'):
            checks['identifiers'] = client.query(
                f'SELECT COUNT(*) AS duplicate_groups, COALESCE(SUM(n-1),0) AS excess_rows '
                f'FROM (SELECT COUNT(*) AS n FROM {identifier(table)} WHERE Id IS NOT NULL '
                'GROUP BY Id HAVING COUNT(*) > 1) duplicates')[0]
        else:
            checks['identifiers'] = missing(table, 'Id')
        required = REQUIRED[table] | {name for name, col in columns[table].items() if col['is_nullable'] == 'NO'}
        checks['unexpected_nulls'] = {
            name: count_where(table, f'{identifier(name)} IS NULL', 'null_rows')['null_rows']
            for name in sorted(required & columns[table].keys())}
        checks['absent_required_columns'] = sorted(REQUIRED[table] - columns[table].keys())
        if table != 'Analyses':
            if has(table, 'AnalysisId') and has('Analyses', 'Id'):
                checks['orphan_references'] = count_where(table,
                    f'AnalysisId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Analyses a '
                    f'WHERE a.Id = {identifier(table)}.AnalysisId)', 'orphan_rows')
            else:
                checks['orphan_references'] = missing(table, 'AnalysisId', 'Analyses.Id')
            if table in ONE_TO_ONE and has(table, 'AnalysisId'):
                checks['one_to_one'] = client.query(
                    f'SELECT COUNT(*) AS duplicate_analysis_groups FROM '
                    f'(SELECT COUNT(*) AS n FROM {identifier(table)} WHERE AnalysisId IS NOT NULL '
                    'GROUP BY AnalysisId HAVING COUNT(*) > 1) duplicates')[0]
        report['application'][table] = info

    if not metadata_only and has('Analyses'):
        checks = report['application']['Analyses']['checks']
        if has('Analyses', 'Status'):
            # Never output unrecognized arbitrary strings from source rows.
            cases = ' '.join(f"WHEN LOWER(TRIM(Status)) = '{s.lower()}' THEN '{s}'" for s in STATUSES)
            checks['statuses'] = client.query(
                f"SELECT CASE WHEN Status IS NULL THEN '[NULL]' {cases} ELSE '[UNEXPECTED]' END AS status, "
                'COUNT(*) AS exact_rows FROM Analyses GROUP BY 1 ORDER BY 1')
        else:
            checks['statuses'] = missing('Analyses', 'Status')
        checks['coordinates'] = (count_where('Analyses',
            'Latitude NOT BETWEEN -90 AND 90 OR Longitude NOT BETWEEN -180 AND 180', 'invalid_rows')
            if has('Analyses', 'Latitude', 'Longitude') else missing('Analyses', 'Latitude', 'Longitude'))
        imagery = {}
        predicates = {'object_key_present': "ImageryObjectKey IS NOT NULL AND TRIM(ImageryObjectKey) <> ''",
                      'legacy_bytes_present': 'ImageryBytes IS NOT NULL AND OCTET_LENGTH(ImageryBytes) > 0'}
        for field, column in [('object_key_present', 'ImageryObjectKey'), ('legacy_bytes_present', 'ImageryBytes')]:
            imagery[field] = (count_where('Analyses', predicates[field], 'rows')['rows']
                              if has('Analyses', column) else missing('Analyses', column))
        if has('Analyses', 'ImageryObjectKey', 'ImageryBytes'):
            key, blob = predicates.values()
            imagery['both'] = count_where('Analyses', f'({key}) AND ({blob})', 'rows')['rows']
            imagery['neither'] = count_where('Analyses', f'NOT ({key}) AND NOT ({blob})', 'rows')['rows']
        else:
            imagery['both'] = imagery['neither'] = missing('Analyses', 'ImageryObjectKey', 'ImageryBytes')
        checks['imagery'] = imagery

    history = '__EFMigrationsHistory'
    report['migration_history'] = (client.query(
        'SELECT MigrationId AS migration_id, ProductVersion AS product_version '
        'FROM __EFMigrationsHistory ORDER BY MigrationId')
        if has(history, 'MigrationId', 'ProductVersion') else missing(history, 'MigrationId', 'ProductVersion'))
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--defaults-file', required=True, help='Protected [client] file; SELECT-only account')
    parser.add_argument('--database', required=True, help='Schema explicitly authorized for audit')
    parser.add_argument('--client', default='mysql', help='MySQL client executable (also connects to MariaDB)')
    parser.add_argument('--metadata-only', action='store_true', help='Skip application row scans')
    parser.add_argument('--timeout', type=int, default=30, help='Client timeout per query in seconds; not a server query limit')
    args = parser.parse_args()
    try:
        if args.timeout <= 0:
            raise ValueError('timeout must be positive')
        result = audit(Client(args.client, args.defaults_file, args.database, args.timeout), args.metadata_only)
        print(json.dumps(result, indent=2))
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired, configparser.Error) as error:
        # Do not echo client stderr, SQL, paths, credentials or source values.
        print(f'Audit failed ({type(error).__name__}); verify client, permissions and schema. No partial report emitted.', file=sys.stderr)
        return 1
    return 0


if __name__ == '__main__':
    sys.exit(main())
