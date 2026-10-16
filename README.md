# SolarRoof AI

SolarRoof AI is an ASP.NET Core API for preliminary rooftop photovoltaic estimates,
primarily for Kosovo and the Western Balkans. Given coordinates, the current pipeline
obtains imagery, selects a building footprint, estimates usable area and panel count,
and calculates annual energy production. Estimates include assumptions and warnings;
real roof segmentation, shading analysis and geometric panel placement are not implemented.

## Current stack and layout

- C# 14 / .NET 10, ASP.NET Core Minimal APIs.
- EF Core 9 with Pomelo for MySQL/MariaDB; existing migrations remain in the API.
- In-memory analysis queue, background worker and SSE progress events.
- Microsoft Building Footprints, PVGIS and Mapbox adapters, with development fallbacks.
- Cloudflare R2 imagery storage, or a local folder when R2 is not configured.

| Path | Purpose |
| --- | --- |
| `SolarRoofAI.sln` | Tracked solution; run build/test commands from this directory |
| `SolarRoofAI.Api/` | HTTP host, composition root, MySQL persistence, migrations and background processing |
| `SolarRoofAI.Application/` | Analysis orchestration, provider contracts and calculations |
| `SolarRoofAI.Domain/` | Entities, statuses, failure/warning codes and domain models |
| `SolarRoofAI.Infrastructure/` | Independent external-service, local-file and fake adapters |
| `SolarRoofAI.UnitTests/` | Geometry, solar estimation and architecture dependency tests |
| `SolarRoofAI.IntegrationTests/` | Real HTTP pipeline tests using ASP.NET Core TestServer |
| `SolarRoofAI.Tests/` | Existing regression suite: SQLite persistence/worker tests and stubbed provider tests |

The projects are siblings and deploy as one ASP.NET Core application. Project references
enforce API → Application/Infrastructure/Domain, Infrastructure → Application/Domain,
and Application → Domain. Domain has no project or package dependencies. Historical
`SolarRoofAI.Api.*` namespaces are retained deliberately; see
[architecture boundaries and transitional exceptions](docs/architecture.md).

## Build and test

Install the .NET 10 SDK and Git. Initial restore needs access to NuGet.
Docker, database credentials and external API keys are not needed to build or test
the existing application solution. The isolated PostgreSQL suite is described below.

```sh
dotnet restore SolarRoofAI.sln
dotnet build SolarRoofAI.sln -c Release
dotnet test SolarRoofAI.sln -c Release
```

To run individual suites:

```sh
dotnet test SolarRoofAI.UnitTests -c Release
dotnet test SolarRoofAI.IntegrationTests -c Release
```

HTTP integration tests exercise the actual host, routes, authentication, JSON binding
and input validation. Their factory supplies test configuration and removes only the
worker and startup recovery hosted services so they cannot contact a database.
They do not verify persistence, readiness, external providers or background processing.
The existing regression suite uses in-memory SQLite and stub HTTP handlers; SQLite
results do not establish MySQL/MariaDB transaction or migration compatibility.

The separate `SolarRoofAI.PostgreSql.slnx` verifies an isolated EF Core 10/PostgreSQL
schema against disposable PostgreSQL 17/PostGIS 3.5 in hosted CI. It does not change
the active MySQL provider. See [schema ownership, commands and safety](docs/migration/postgresql-schema.md).
Use explicit solution paths; Docker is still unnecessary on the MacBook.

## Running the API

Serving analyses requires a reachable MySQL/MariaDB database, a connection string in
user-secrets or environment variables, and the existing schema. Configure development
settings locally; never commit real credentials:

```sh
dotnet user-secrets set --project SolarRoofAI.Api \
  "ConnectionStrings:DefaultConnection" "<your local connection string>"
dotnet run --project SolarRoofAI.Api --launch-profile http
```

The development profile listens at `http://localhost:5046`; authentication is disabled
by its existing Development configuration. Production requires an API key (for example,
`Auth__ApiKeys__0`), sent in `X-API-Key`. `/health` checks process liveness;
`/health/ready` checks database connectivity. OpenAPI is available in Development.

Actual imagery requests need Mapbox configuration; otherwise the bundled sample image
is used. Footprint lookup requires the imported dataset. PVGIS calls the public service
when enabled. R2 storage requires separate credentials; otherwise images are stored
under `SolarRoofAI.Api/Storage/imagery`. Importing footprints, applying migrations and
exercising real analyses are explicit infrastructure operations, outside the default
build/test commands. See [project guidance](CLAUDE.md), [storage](docs/storage.md) and
[container notes](docs/docker.md) for the existing setup and provider limits.

## CI and follow-up work

GitHub Actions runs restore, Release build and all three test projects on GitHub-hosted
Ubuntu for pull requests targeting `main` and pushes to `main`. The existing model-change
and production-startup checks remain. The smoke check uses a dummy local database
address and test key, verifies liveness/authentication, and does not verify readiness.
No deployment or image publishing is included.

Known database limitations remain outside this PR: the configured MySQL 8 server version
does not match the documented MariaDB 10.2 deployment, and a prior database verification
found MyISAM tables, which cannot roll back transactions. SQLite and HTTP tests do not
resolve or certify those production database behaviors.

The solution now separates API, Application, Domain and Infrastructure as a pragmatic
modular monolith. PostgreSQL/PostGIS with EF Core 10, TickerQ, React with TypeScript,
Identity and hosting changes remain separate future work. The current MySQL/Pomelo
providers, queue, HTTP contracts and migrations are preserved.

## PostgreSQL readiness

The application still uses MySQL/MariaDB. [Migration planning](docs/migration/README.md)
describes isolated PostGIS spatial checks, Docker image verification, synthetic
read-only source-audit tests and the future cutover/recovery checklist. These GitHub-hosted
workflows prepare for migration; they do not change the active provider or deploy anything.
