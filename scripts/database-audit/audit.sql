-- Metadata only. Every statement is SELECT; no source-table scans here.
-- section: server
SELECT CASE WHEN VERSION() LIKE '%MariaDB%' THEN 'MariaDB' ELSE 'MySQL-compatible' END AS engine,
       VERSION() AS server_version, @@version_comment AS version_comment,
       DATABASE() AS database_name, @@default_storage_engine AS default_storage_engine,
       @@character_set_server AS character_set_server, @@collation_server AS collation_server,
       @@collation_database AS collation_database;

-- section: tables
SELECT TABLE_NAME AS table_name, TABLE_TYPE AS table_type, ENGINE AS engine,
       TABLE_ROWS AS estimated_rows, DATA_LENGTH AS approximate_data_bytes,
       INDEX_LENGTH AS approximate_index_bytes, TABLE_COLLATION AS table_collation
FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() ORDER BY TABLE_NAME;

-- section: columns
SELECT TABLE_NAME AS table_name, COLUMN_NAME AS column_name, COLUMN_TYPE AS column_type,
       IS_NULLABLE AS is_nullable, CHARACTER_SET_NAME AS character_set,
       COLLATION_NAME AS collation_name
FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()
ORDER BY TABLE_NAME, ORDINAL_POSITION;

-- section: keys
SELECT TABLE_NAME AS table_name, CONSTRAINT_NAME AS constraint_name,
       CASE WHEN REFERENCED_TABLE_NAME IS NOT NULL THEN 'FOREIGN KEY'
            WHEN CONSTRAINT_NAME = 'PRIMARY' THEN 'PRIMARY KEY'
            ELSE 'UNIQUE' END AS constraint_type,
       COLUMN_NAME AS column_name, ORDINAL_POSITION AS ordinal_position,
       REFERENCED_TABLE_SCHEMA AS referenced_schema,
       REFERENCED_TABLE_NAME AS referenced_table, REFERENCED_COLUMN_NAME AS referenced_column
FROM information_schema.KEY_COLUMN_USAGE WHERE TABLE_SCHEMA = DATABASE()
ORDER BY TABLE_NAME, CONSTRAINT_NAME, ORDINAL_POSITION;

-- section: indexes
SELECT TABLE_NAME AS table_name, INDEX_NAME AS index_name, NON_UNIQUE AS non_unique,
       SEQ_IN_INDEX AS sequence_in_index, COLUMN_NAME AS column_name,
       INDEX_TYPE AS index_type, CARDINALITY AS estimated_cardinality
FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = DATABASE()
ORDER BY TABLE_NAME, INDEX_NAME, SEQ_IN_INDEX;
