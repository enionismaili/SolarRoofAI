CREATE TABLE IF NOT EXISTS `__EFMigrationsHistory` (
    `MigrationId` varchar(150) CHARACTER SET utf8mb4 NOT NULL,
    `ProductVersion` varchar(32) CHARACTER SET utf8mb4 NOT NULL,
    CONSTRAINT `PK___EFMigrationsHistory` PRIMARY KEY (`MigrationId`)
) CHARACTER SET=utf8mb4;

START TRANSACTION;
ALTER DATABASE CHARACTER SET utf8mb4;

CREATE TABLE `Analyses` (
    `Id` char(36) COLLATE ascii_general_ci NOT NULL,
    `Latitude` double NOT NULL,
    `Longitude` double NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `Status` longtext CHARACTER SET utf8mb4 NOT NULL,
    CONSTRAINT `PK_Analyses` PRIMARY KEY (`Id`)
) CHARACTER SET=utf8mb4;

CREATE TABLE `RoofSegments` (
    `Id` char(36) COLLATE ascii_general_ci NOT NULL,
    `AnalysisId` char(36) COLLATE ascii_general_ci NOT NULL,
    `GeoJson` longtext CHARACTER SET utf8mb4 NOT NULL,
    `AreaM2` double NOT NULL,
    `Confidence` double NOT NULL,
    CONSTRAINT `PK_RoofSegments` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_RoofSegments_Analyses_AnalysisId` FOREIGN KEY (`AnalysisId`) REFERENCES `Analyses` (`Id`) ON DELETE CASCADE
) CHARACTER SET=utf8mb4;

CREATE INDEX `IX_RoofSegments_AnalysisId` ON `RoofSegments` (`AnalysisId`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260106210238_InitialMigration', '9.0.10');

ALTER TABLE `Analyses` ADD `FailureReason` longtext CHARACTER SET utf8mb4 NULL;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260107004943_AddFailureReasonToAnalysis', '9.0.10');

CREATE TABLE `SolarSummaries` (
    `Id` char(36) COLLATE ascii_general_ci NOT NULL,
    `AnalysisId` char(36) COLLATE ascii_general_ci NOT NULL,
    `EstimatedKwhPerYear` double NOT NULL,
    `PeakSunHoursPerDay` double NOT NULL,
    `EstimatedPanelsFit` int NOT NULL,
    `EstimatedSystemKw` double NOT NULL,
    `Provider` longtext CHARACTER SET utf8mb4 NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    CONSTRAINT `PK_SolarSummaries` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_SolarSummaries_Analyses_AnalysisId` FOREIGN KEY (`AnalysisId`) REFERENCES `Analyses` (`Id`) ON DELETE CASCADE
) CHARACTER SET=utf8mb4;

CREATE UNIQUE INDEX `IX_SolarSummaries_AnalysisId` ON `SolarSummaries` (`AnalysisId`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260108013558_AddSolarSummary', '9.0.10');

ALTER TABLE `Analyses` ADD `ImageryAttribution` varchar(512) CHARACTER SET utf8mb4 NULL;

ALTER TABLE `Analyses` ADD `ImageryBytes` LONGBLOB NULL;

ALTER TABLE `Analyses` ADD `ImageryCapturedAtUtc` datetime(6) NULL;

ALTER TABLE `Analyses` ADD `ImageryContentType` varchar(128) CHARACTER SET utf8mb4 NULL;

ALTER TABLE `Analyses` ADD `ImagerySource` varchar(64) CHARACTER SET utf8mb4 NULL;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260108210204_AddAnalysisImageryBlob', '9.0.10');

ALTER TABLE `Analyses` ADD `CompletedAtUtc` datetime(6) NULL;

ALTER TABLE `Analyses` ADD `FailedAtUtc` datetime(6) NULL;

ALTER TABLE `Analyses` ADD `StartedAtUtc` datetime(6) NULL;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260109001157_AddAnalysisTimestamps', '9.0.10');

ALTER TABLE `Analyses` ADD `ImageryObjectKey` varchar(256) CHARACTER SET utf8mb4 NULL;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260731000424_AddImageryObjectKey', '9.0.10');

CREATE TABLE IF NOT EXISTS `BuildingFootprints` (
    `Id`              BIGINT       NOT NULL AUTO_INCREMENT,
    `QuadKey`         VARCHAR(16)  NOT NULL,
    `DatasetVersion`  VARCHAR(32)  NULL,
    `MinLon`          DOUBLE       NOT NULL,
    `MinLat`          DOUBLE       NOT NULL,
    `MaxLon`          DOUBLE       NOT NULL,
    `MaxLat`          DOUBLE       NOT NULL,
    `GeoJson`         TEXT         NOT NULL,
    `FootprintAreaM2` DOUBLE       NOT NULL,
    PRIMARY KEY (`Id`),
    INDEX `IX_BuildingFootprints_Bbox` (`MinLon`, `MinLat`),
    INDEX `IX_BuildingFootprints_QuadKey` (`QuadKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260731072906_AddBuildingFootprints', '9.0.10');

ALTER TABLE `Analyses` ADD `AssumptionsJson` longtext CHARACTER SET utf8mb4 NULL;

ALTER TABLE `Analyses` ADD `WarningsJson` longtext CHARACTER SET utf8mb4 NULL;

CREATE TABLE `AnalysisBuildingFootprints` (
    `Id` char(36) COLLATE ascii_general_ci NOT NULL,
    `AnalysisId` char(36) COLLATE ascii_general_ci NOT NULL,
    `GeoJson` longtext CHARACTER SET utf8mb4 NOT NULL,
    `FootprintAreaM2` double NOT NULL,
    `Source` varchar(64) CHARACTER SET utf8mb4 NOT NULL,
    `DatasetVersion` varchar(32) CHARACTER SET utf8mb4 NULL,
    `SelectionMethod` varchar(32) CHARACTER SET utf8mb4 NOT NULL,
    `MatchDistanceM` double NOT NULL,
    `SelectionConfidence` double NOT NULL,
    CONSTRAINT `PK_AnalysisBuildingFootprints` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_AnalysisBuildingFootprints_Analyses_AnalysisId` FOREIGN KEY (`AnalysisId`) REFERENCES `Analyses` (`Id`) ON DELETE CASCADE
) CHARACTER SET=utf8mb4;

CREATE TABLE `RoofModels` (
    `Id` char(36) COLLATE ascii_general_ci NOT NULL,
    `AnalysisId` char(36) COLLATE ascii_general_ci NOT NULL,
    `Method` varchar(32) CHARACTER SET utf8mb4 NOT NULL,
    `EstimatedRoofSurfaceAreaM2` double NOT NULL,
    `UsableAreaM2` double NOT NULL,
    `TiltDeg` double NULL,
    `AzimuthDegNorthClockwise` double NULL,
    `Confidence` varchar(16) CHARACTER SET utf8mb4 NOT NULL,
    CONSTRAINT `PK_RoofModels` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_RoofModels_Analyses_AnalysisId` FOREIGN KEY (`AnalysisId`) REFERENCES `Analyses` (`Id`) ON DELETE CASCADE
) CHARACTER SET=utf8mb4;

CREATE UNIQUE INDEX `IX_AnalysisBuildingFootprints_AnalysisId` ON `AnalysisBuildingFootprints` (`AnalysisId`);

CREATE UNIQUE INDEX `IX_RoofModels_AnalysisId` ON `RoofModels` (`AnalysisId`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260731084126_AddBuildingFootprintAndRoofModel', '9.0.10');

ALTER TABLE `SolarSummaries` ADD `Scenario` varchar(16) CHARACTER SET utf8mb4 NULL;

ALTER TABLE `SolarSummaries` ADD `ScenarioPvgisAspect` double NULL;

ALTER TABLE `SolarSummaries` ADD `ScenarioTiltDeg` double NULL;

ALTER TABLE `SolarSummaries` ADD `SpecificYieldKwhPerKwp` double NULL;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260731085034_AddSolarScenarioToSummary', '9.0.10');

ALTER TABLE `Analyses` ADD `FailureCode` varchar(64) CHARACTER SET utf8mb4 NULL;

ALTER TABLE `Analyses` ADD `FailureRetryable` tinyint(1) NULL;

ALTER TABLE `Analyses` ADD `WarningCodesJson` longtext CHARACTER SET utf8mb4 NULL;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260731121804_AddFailureCodeAndWarningCodes', '9.0.10');

ALTER TABLE `Analyses` ADD `Revision` char(36) COLLATE ascii_general_ci NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000';

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261015194349_AddAnalysisRevision', '9.0.10');

COMMIT;

