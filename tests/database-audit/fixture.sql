-- ISOLATED CI SETUP ONLY. Never run this fixture against an existing database.
CREATE DATABASE audit_full;
CREATE DATABASE audit_sparse;
CREATE DATABASE audit_empty;
CREATE USER 'audit_reader'@'%' IDENTIFIED BY 'disposable-audit-reader';
GRANT SELECT ON audit_full.* TO 'audit_reader'@'%';
GRANT SELECT ON audit_sparse.* TO 'audit_reader'@'%';
GRANT SELECT ON audit_empty.* TO 'audit_reader'@'%';
USE audit_full;
-- Deliberately nullable fields and absent constraints model damaged legacy data.
CREATE TABLE Analyses (Id varchar(36) PRIMARY KEY, Latitude double, Longitude double,
    Status varchar(100), CreatedAtUtc datetime NOT NULL,
    ImageryObjectKey varchar(256), ImageryBytes longblob) ENGINE=InnoDB;
INSERT INTO Analyses VALUES
('a',42,21,'Completed','2026-01-01','sentinel-private-key',NULL),
('b',42,21,'Completed','2026-01-01',NULL,UNHEX('53454e54494e454c')),
('c',91,181,'Failed','2026-01-01','sentinel-private-key-2',UNHEX('53454e54494e454c')),
('d',NULL,21,'Pending','2026-01-01',NULL,NULL),
('e',42,21,NULL,'2026-01-01','',NULL),
('f',42,21,'sentinel-private-status','2026-01-01','  ',UNHEX(''));
CREATE TABLE RoofSegments (Id varchar(36), AnalysisId varchar(36), GeoJson text,
    AreaM2 double NOT NULL, Confidence double NOT NULL, INDEX (AnalysisId)) ENGINE=MyISAM;
INSERT INTO RoofSegments VALUES
('duplicate','a','sentinel-private-geometry',10,0.5),
('duplicate','missing','sentinel-private-geometry',10,0.5),
(NULL,NULL,NULL,0,0);
CREATE TABLE SolarSummaries (Id varchar(36) PRIMARY KEY, AnalysisId varchar(36) NOT NULL,
    CONSTRAINT fk_summary_analysis FOREIGN KEY (AnalysisId) REFERENCES Analyses(Id)) ENGINE=InnoDB;
INSERT INTO SolarSummaries VALUES ('s1','a'),('s2','a');
CREATE TABLE AnalysisBuildingFootprints (Id varchar(36) PRIMARY KEY, AnalysisId varchar(36), GeoJson text) ENGINE=InnoDB;
INSERT INTO AnalysisBuildingFootprints VALUES ('f1','a','sentinel-private-geometry');
CREATE TABLE RoofModels (Id varchar(36) PRIMARY KEY, AnalysisId varchar(36)) ENGINE=InnoDB;
INSERT INTO RoofModels VALUES ('r1','missing');
CREATE TABLE BuildingFootprints (Id bigint PRIMARY KEY, GeoJson text) ENGINE=MyISAM;
INSERT INTO BuildingFootprints VALUES (1,'sentinel-private-dataset'),(2,'sentinel-private-dataset');
CREATE TABLE __EFMigrationsHistory (MigrationId varchar(150) PRIMARY KEY, ProductVersion varchar(32) NOT NULL);
INSERT INTO __EFMigrationsHistory VALUES ('20260101000000_SyntheticBaseline','9.0.10');
USE audit_sparse;
CREATE TABLE Analyses (Id varchar(36) PRIMARY KEY, ImageryObjectKey varchar(256));
INSERT INTO Analyses VALUES ('a','sentinel-private-key');
CREATE TABLE RoofModels (Id varchar(36));
INSERT INTO RoofModels VALUES ('r');
