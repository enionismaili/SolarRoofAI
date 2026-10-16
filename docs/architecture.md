# Architecture boundaries

SolarRoof AI remains one .NET 10 ASP.NET Core deployment. The production projects
are root-level siblings in the existing `.sln`; no separate services or new runtime
frameworks are introduced.

```text
SolarRoofAI.Api ───────────> SolarRoofAI.Application ──> SolarRoofAI.Domain
       │                           ▲                         ▲
       ├──> SolarRoofAI.Infrastructure ──────────────────────┤
       └────────────────────────────────────────────────────┘
```

| Project | Direct production references | Responsibilities |
| --- | --- | --- |
| API | Application, Infrastructure, Domain | Composition root, HTTP and current persistence/background system |
| Infrastructure | Application, Domain | Independent provider and storage implementations |
| Application | Domain | Pipeline orchestration, contracts, pure calculations |
| Domain | None | Existing entities and domain-level types |

## Moved code

Namespaces remain `SolarRoofAI.Api.Domain` and `SolarRoofAI.Api.Services.*` to keep
this change focused on assembly boundaries and preserve EF entity identities.
Moving namespaces can be evaluated separately. Runtime source is moved without
changing algorithms, defaults, exception handling, cancellation or provider behavior.

- **Domain:** all former `Api/Domain/*.cs`: Analysis, RoofSegment, BuildingFootprint,
  RoofModel, SolarSummary, AnalysisStatus (including failure/warning codes),
  AnalysisFailureException and its subclasses, AnalysisNotes, AnalysisProgressEvent.
- **Application:** IAnalysisProcessor and MockAnalysisProcessor; IRoofGeometryProvider,
  RoofFootprint and FootprintSelection; FootprintGeometry; IImageryProvider and imagery
  models; IImageryStore, StoredImagery and ImageryKeys; ISolarProvider and solar models;
  ISolarEstimator/SolarEstimator and SolarEstimationOptions.
- **Infrastructure:** PvgisSolarProvider, MapboxImageryProvider, R2ImageryStore,
  LocalFileImageryProvider, LocalFolderImageryStore, FakeSolarProvider,
  FakeRoofGeometryProvider and FakeImageryProvider, with their provider-specific options.

`PvgisScenario` is extracted unchanged from PvgisOptions.cs into Application because
both orchestration and the adapter use these scenario identifiers. PvgisOptions and
its existing angle conversion remain with the adapter in Infrastructure. No option
names, scenario values or calculations change. Application uses the existing
IOptions configuration approach, through Microsoft.Extensions.Options. Infrastructure
references logging/options/cache abstractions explicitly because it no longer uses
the Web SDK; its project-level logging import replaces the former implicit import.
AWS S3 stays at the existing version, with references from both the adapter assembly
and API (which constructs AmazonS3Client). EF Core and Pomelo versions are unchanged.

## Intentional API boundaries

| Components retained in API | Reason |
| --- | --- |
| SolarRoofDbContext, design-time factory, all migrations and snapshot | Preserve existing MySQL provider and migration assembly; persistence migration is separate work |
| MySqlFootprintProvider, FootprintImporter, FootprintOptions | Directly coupled to the API DbContext and current footprint storage/import process |
| AnalysisWorker, AnalysisRecoveryService, AnalysisQueue, IAnalysisQueue | Preserve current persistence, lifecycle and in-memory processing behavior |
| AnalysisEventHub and IAnalysisEventHub | Current worker-to-SSE transport remains with the host/background system |
| DatabaseHealthCheck | Checks current API-owned persistence |
| Endpoints, HTTP DTOs, API-key handler/options, rate limiting, Program | HTTP contracts and composition root belong to the host |

No repository abstraction is added to disguise these boundaries. Infrastructure never
references API. Program.cs and its registrations remain unchanged because the original
namespaces are retained; all provider selection, lifetimes, HTTP client setup and
startup behavior are preserved.

Domain retains its existing BCL data annotations, including MySQL-specific `LONGBLOB`
column metadata. It has no ASP.NET Core, EF Core, Pomelo or other package references.
Separating persistence mappings belongs with the future PostgreSQL/PostGIS migration;
removing the annotations now would change the model.

## Verification and deployment compatibility

The three existing suites retain all 122 baseline test cases. Seven lightweight xUnit
architecture cases cover the four project reference sets, cycles, Domain package and
framework isolation, and emitted assembly ownership/references. UnitTests now references
only Domain, Application and Infrastructure; its former EF relational dependency is
removed. IntegrationTests retains its API reference for TestServer. The regression
suite references each production assembly it exercises.

Run the same CI sequence from the repository root:

```sh
dotnet restore SolarRoofAI.sln
dotnet build SolarRoofAI.sln --configuration Release --no-restore -warnaserror
dotnet test SolarRoofAI.sln --configuration Release --no-build
dotnet ef migrations has-pending-model-changes --project SolarRoofAI.Api --configuration Release --no-build
```

Always build changed code before the EF check. The check compares metadata without
applying migrations; it does not establish database readiness or validate existing
server data. All migration and snapshot files remain byte-for-byte unchanged.

The unchanged GitHub Actions workflow also boots Production with a dummy local
connection string and verifies `/` plus unauthenticated `/api/analyses` returning 401.
It runs on GitHub-hosted Ubuntu without real provider calls or deployments.

The Docker build stage copies all four production project files before restoring API.
The .NET 10 SDK/runtime images, non-root `app` user, port 8080, `/app/Storage` behavior
and entrypoint remain unchanged. Docker is not installed in the local Mac environment:
**the Docker image build is not verified locally**. Docker is not required for local
builds or tests. A normal API publish verifies its referenced assemblies and assets,
but is not a substitute for an actual image build.

## Risks and deferred work

- Historical namespaces intentionally differ from assembly names; consumers must
  reference the owning project. External consumers using assembly-qualified names
  would need adjustment; this repository deploys its assemblies together.
- Current MySQL/MariaDB version and MyISAM transaction concerns remain as documented in
  README. SQLite regressions and model drift checks do not certify a production database.
- Earlier uncommitted analysis revision/lifecycle fixes are outside this branch. This
  PR preserves merged main's behavior, including existing lifecycle limitations.
- PostgreSQL/PostGIS, EF upgrades, mapping cleanup, TickerQ, Identity, panel layout,
  frontend work and deployment changes remain separate work.
