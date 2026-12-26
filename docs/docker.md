# Docker

## Build

Nga rrenja e repos:

```bash
docker build -t solarroof-api .
```

## Run

`dotnet user-secrets` **nuk lexohet** ne container (osht veq per Development ne makinen
e zhvilluesit). Konfigurimi duhet me ardh si environment variables. Dy nenvija (`__`)
zevendesojne dy piket e seksioneve.

```bash
docker run --rm -p 8080:8080 \
  -e ConnectionStrings__DefaultConnection="Server=<host>;Port=3306;Database=<db>;User=<user>;Password=<password>;MaximumPoolSize=5;" \
  -e Auth__ApiKeys__0="<api-key>" \
  -e R2__AccountId="<account-id>" \
  -e R2__BucketName="solarroof-imagery" \
  -e R2__AccessKeyId="<access-key-id>" \
  -e R2__SecretAccessKey="<secret-access-key>" \
  solarroof-api
```

Pa `Auth__ApiKeys__0` app-i **s'ngrihet fare** ne Production — me qellim, qe nje
API e hapur te mos dale ne internet pa dashje. Per shume celesa: `Auth__ApiKeys__1`, e keshtu me radhe.

Verifiko:

```bash
curl http://localhost:8080/                 # publike
curl http://localhost:8080/health           # liveness — s'e prek DB-ne
curl http://localhost:8080/health/ready     # readiness — 503 nese DB-ja s'arrihet
curl -H "X-API-Key: <api-key>" http://localhost:8080/api/analyses
```

Per health-check te container-it perdor `/health`, jo `/health/ready`: nje DB e
rene s'osht arsye per ta ri-startuar app-in.

Ne log-un e startup-it duhet me dale `Imagery store: Cloudflare R2`. Nese del
`local folder`, ndonje prej katert vlerave te R2-shit mungon dhe imazhet do te
shkojne ne disk brenda container-it — pra humben kur container-i fshihet.

> Mos i vendos secrets ne `docker run` ne prod — perdor secrets-at e platformes
> (Docker/Kubernetes secrets, ose variablat e host-it).

## Cka duhet me ditur

**TLS mbaron te proxy-ja.** Container-i degjon veq HTTP ne 8080.
`UseHttpsRedirection` osht aktiv veq ne Development, sepse prapa nje proxy-je
(Cloudflare, nginx) s'e gjen dot portin HTTPS dhe veq mbush log-un me warning.

**Migrimet s'aplikohen ne startup.** Apliko para deploy-it:

```bash
dotnet ef database update --project SolarRoofAI.Api
```

**Health probe:** `GET /` kthen 200 me JSON. Imazhi s'ka `curl` as `wget`, prandaj
perdor probe-n e orkestratorit (Kubernetes `httpGet`, Docker Compose `healthcheck`
me nje shell test) ne vend te `HEALTHCHECK` ne Dockerfile.

**Queue-ja osht in-memory.** Nje container qe vdes mes procesimit i len analizat ne
`Processing`; `AnalysisRecoveryService` i kthen ne `Pending` pasi t'u skadoje lease-i
(10 minuta). Tani per tani mbaje ne nje replike te vetme: ngjarjet e progresit (SSE)
dalin vetem prej replikes qe po e procesin analizen. Shih [konsistencen](storage.md).

## Madhesia e build context-it

`.dockerignore` heq `bin/`, `obj/`, `.git/` dhe `docs/` — pa te, konteksti osht
~80 MB dhe cdo build i dergon te gjitha te daemon-i.
