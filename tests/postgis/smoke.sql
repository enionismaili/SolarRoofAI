\set ON_ERROR_STOP on
-- Synthetic coordinates only. X = longitude, Y = latitude, EPSG:4326.
-- A transaction + session-local objects leave no fixtures after success/failure.
BEGIN;
SET LOCAL statement_timeout = '30s';
CREATE FUNCTION pg_temp.assert_true(ok boolean, message text) RETURNS void
LANGUAGE plpgsql AS $$
BEGIN
    IF ok IS DISTINCT FROM TRUE THEN
        RAISE EXCEPTION 'Spatial assertion failed: %', message;
    END IF;
END $$;

SELECT pg_temp.assert_true(current_setting('server_version_num')::int / 10000 = 17,
                           'PostgreSQL major version 17');
SELECT pg_temp.assert_true(EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'postgis'),
                           'PostGIS enabled');
SELECT pg_temp.assert_true(PostGIS_Version() LIKE '3.5%', 'PostGIS version 3.5');
SELECT version() AS server_version, PostGIS_Version() AS spatial_version;

CREATE TEMP TABLE footprint_fixture (
    id integer PRIMARY KEY,
    geom geometry(Polygon, 4326) NOT NULL CHECK (ST_IsValid(geom))
) ON COMMIT DROP;
CREATE INDEX fixture_geometry_gist ON footprint_fixture USING gist (geom);
CREATE INDEX fixture_geography_gist ON footprint_fixture USING gist ((geom::geography));

INSERT INTO footprint_fixture (id, geom) VALUES
(1, ST_GeomFromGeoJSON('{"type":"Polygon","coordinates":[[[21,42],[21.0002,42],[21.0002,42.0002],[21,42.0002],[21,42]]]}')),
(2, ST_GeomFromGeoJSON('{"type":"Polygon","coordinates":[[[21.0003,42],[21.0005,42],[21.0005,42.0002],[21.0003,42.0002],[21.0003,42]]]}')),
(3, ST_GeomFromGeoJSON('{"type":"Polygon","coordinates":[[[21.01,42],[21.0102,42],[21.0102,42.0002],[21.01,42.0002],[21.01,42]]]}'));

SELECT pg_temp.assert_true(count(*) = 3 AND bool_and(ST_SRID(geom) = 4326 AND ST_IsValid(geom)),
                           'valid GeoJSON stored in geometry(Polygon,4326)') FROM footprint_fixture;
SELECT pg_temp.assert_true(ST_Covers(geom, ST_SetSRID(ST_Point(21.0001, 42.0001),4326)),
                           'strictly inside') FROM footprint_fixture WHERE id = 1;
SELECT pg_temp.assert_true(ST_Covers(geom, ST_SetSRID(ST_Point(21, 42.0001),4326))
                           AND NOT ST_Contains(geom, ST_SetSRID(ST_Point(21,42.0001),4326)),
                           'boundary edge covered but not contained') FROM footprint_fixture WHERE id = 1;
SELECT pg_temp.assert_true(ST_Covers(geom, ST_SetSRID(ST_Point(21,42),4326)),
                           'boundary vertex covered') FROM footprint_fixture WHERE id = 1;
SELECT pg_temp.assert_true(NOT ST_Covers(geom, ST_SetSRID(ST_Point(21.001,42.0001),4326)),
                           'outside is not covered') FROM footprint_fixture WHERE id = 1;

-- Project due east from the east edge. Geography measures meters, not degrees.
WITH distances AS (
    SELECT geom::geography AS building,
           ST_Project(ST_SetSRID(ST_Point(21.0002,42.0001),4326)::geography,10,pi()/2) AS near_point,
           ST_Project(ST_SetSRID(ST_Point(21.0002,42.0001),4326)::geography,40,pi()/2) AS far_point
    FROM footprint_fixture WHERE id = 1
)
SELECT pg_temp.assert_true(ST_DWithin(building,near_point,25)
    AND NOT ST_DWithin(building,far_point,25)
    AND ST_Distance(building,near_point) BETWEEN 9.9 AND 10.1
    AND ST_Distance(building,far_point) BETWEEN 39.9 AND 40.1,
    '10m near and 40m far from building against 25m threshold') FROM distances;

SELECT pg_temp.assert_true(array_agg(id ORDER BY id) = ARRAY[1,2],
                           'two nearby candidates; no production ranking rule implied')
FROM footprint_fixture
WHERE ST_DWithin(geom::geography,ST_SetSRID(ST_Point(21.00025,42.0001),4326)::geography,25);
SELECT pg_temp.assert_true(count(*) = 2, 'both valid GiST indexes created')
FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid JOIN pg_am a ON a.oid = c.relam
WHERE i.indrelid = 'footprint_fixture'::regclass AND a.amname = 'gist' AND i.indisvalid;

DO $$
DECLARE
    rejected boolean := false;
    unknown_geom geometry := ST_GeomFromText('POLYGON((21 42,21.1 42,21.1 42.1,21 42))');
BEGIN
    -- Typmod alone can assign SRID 4326 to SRID 0 inputs. Detect missing source
    -- CRS BEFORE insertion; never silently treat unknown coordinates as WGS84.
    PERFORM pg_temp.assert_true(ST_SRID(unknown_geom) = 0 AND ST_SRID(unknown_geom) <> 4326,
                               'unknown source SRID detected explicitly before ingestion');
    BEGIN
        INSERT INTO footprint_fixture VALUES (4, ST_GeomFromText('POLYGON((0 0,1 0,1 1,0 0))',3857));
    EXCEPTION WHEN OTHERS THEN
        IF SQLERRM NOT LIKE '%SRID%' THEN RAISE; END IF;
        rejected := true;
    END;
    PERFORM pg_temp.assert_true(rejected, 'mismatched SRID rejected by geometry column');
    rejected := false;
    BEGIN
        INSERT INTO footprint_fixture VALUES (5, ST_GeomFromGeoJSON(
            '{"type":"Polygon","coordinates":[[[21,42],[21.0002,42.0002],[21.0002,42],[21,42.0002],[21,42]]]}'));
    EXCEPTION WHEN check_violation THEN
        rejected := true;
    END;
    PERFORM pg_temp.assert_true(rejected, 'self-intersecting polygon rejected by validity check');
    PERFORM pg_temp.assert_true((SELECT count(*) = 3 FROM footprint_fixture), 'rejected inputs inserted no rows');
END $$;
ROLLBACK;
SELECT CASE WHEN to_regclass('pg_temp.footprint_fixture') IS NULL THEN 'PASS: fixtures cleaned up'
            ELSE 'FAIL: fixture leaked' END AS cleanup;
-- Fail even if cleanup behavior changes.
DO $$ BEGIN
    IF to_regclass('pg_temp.footprint_fixture') IS NOT NULL THEN
        RAISE EXCEPTION 'Fixture cleanup failed';
    END IF;
END $$;
\echo 'PASS: all PostGIS readiness assertions'
