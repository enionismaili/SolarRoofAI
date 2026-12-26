# Imagery storage (Cloudflare R2)

Imazhet nuk ruhen ma si `LONGBLOB` ne DB. Ne DB ruhet veq `Analysis.ImageryObjectKey`
(p.sh. `analyses/{id}/imagery.png`), kurse bytes-at shkojne ne R2.

Pa R2 credentials app-i bie automatikisht ne `LocalFolderImageryStore` (shkruan ne
`Storage/imagery/`), keshtu qe dev-i funksionon edhe pa Cloudflare.

---

## 1. Ne Cloudflare dashboard

1. **R2 → Create bucket** → emri: `solarroof-imagery`
   (nese perdor emer tjeter, ndryshoje `R2:BucketName` ne `appsettings.json`)
2. **R2 → Overview** → kopjo **Account ID** (djathtas)
3. **R2 → Manage R2 API Tokens → Create API Token**
   - Permissions: **Object Read & Write**
   - Scope: veq bucket-i `solarroof-imagery`
   - Ruaj **Access Key ID** dhe **Secret Access Key** (shfaqen veq njehere)

## 2. Vendos secrets lokalisht

Kto komanda ekzekutoji ne terminalin tand — vlerat s'duhet me hy kurre ne git:

```bash
cd SolarRoofAI.Api

dotnet user-secrets set "R2:AccountId"        "<account-id>"
dotnet user-secrets set "R2:AccessKeyId"      "<access-key-id>"
dotnet user-secrets set "R2:SecretAccessKey"  "<secret-access-key>"

dotnet user-secrets set "ConnectionStrings:DefaultConnection" \
  "Server=<host>;Port=3306;Database=<db>;User=<user>;Password=<password>;MaximumPoolSize=5;"
```

> `MaximumPoolSize=5` sepse MySQL-i ne shared hosting ka limit te ulet lidhjesh.

Per prod perdor environment variables ne vend te user-secrets:

```
R2__AccountId, R2__AccessKeyId, R2__SecretAccessKey
ConnectionStrings__DefaultConnection
```

## 3. Apliko migrimin

```bash
dotnet ef database update
```

Shton veq kolonen `ImageryObjectKey` — additive, s'prek te dhena ekzistuese.

## 4. Verifiko

```bash
dotnet run
```

Ne startup duhet me dale:

```
info: SolarRoofAI.Api[0]
      Imagery store: Cloudflare R2
```

Pastaj:

```bash
curl -X POST http://localhost:5046/api/analyses \
  -H "Content-Type: application/json" \
  -d '{"latitude":42.6629,"longitude":21.1655}'

# prit ~2s, mandej (zevendeso <id>):
curl http://localhost:5046/api/analyses/<id>          # ImageryObjectKey duhet me kon i mbushur
curl -o roof.png http://localhost:5046/api/analyses/<id>/imagery
```

Objekti duhet me u dukë edhe ne R2 dashboard nen `analyses/<id>/<attempt-id>/imagery.png`.

---

## Detaje implementimi

| Ceshtje | Zgjidhja |
|---|---|
| R2 s'e implementon CRC32 checksum-in e AWS SDK v4 | `DisableDefaultChecksumValidation = true` ne `PutObjectRequest` |
| R2 s'e implementon chunked payload signing (`STREAMING-AWS4-HMAC-SHA256-PAYLOAD not implemented`) | `DisablePayloadSigning = true` ne `PutObjectRequest` |
| R2 kerkon path-style addressing | `ForcePathStyle = true` |
| R2 s'ka regione | `AuthenticationRegion = "auto"` |
| Worker i vjeter pas recovery | Key sipas attempt-id — nje upload i vonuar nuk mbishkruan imazhin e rezultatit te ri |
| Rollback i transaksionit | Upload behet PARA tx-it: ma mire orphan ne R2 se rresht DB qe pikon te hiq |
| Rreshtat e vjeter me BLOB | `GET /imagery` bjen ne `ImageryBytes` nese `ImageryObjectKey` osht null |

### Kur te behet backfill

Kolona `Analysis.ImageryBytes` osht lene qellimisht. Mas backfill-it te rreshtave te
vjeter, hiqe nga `Domain/Analysis.cs`, hiqe fallback-un ne `GetImagery`, edhe gjenero
migrim te ri (`DropColumn`).

### Kostoja

Free tier: 10 GB storage, 1M Class A ops (writes), 10M Class B ops (reads), egress falas.
Me ~594 KB per imazh → **~17,000 analiza brenda free tier-it**. Mbi kete, ~$0.015/GB/muaj.


## Konsistenca dhe recovery (15 tetor 2026)

Para nisjes se versionit te ri apliko migrimin `AddAnalysisRevision` me procesin e
zakonshem te deploy-it (`dotnet ef database update --project SolarRoofAI.Api`).
Migrimi shton `Analyses.Revision`, token per kontrollin e shkrimeve konkurruese.
Mos mbaj worker-a te versionit te vjeter aktive krahas versionit te ri: ata nuk
kontrollojne token-in. Migrimi nuk ndryshon rezultatet ekzistuese.

- `POST /api/analyses/{id}/segments` invalidon `SolarSummary` dhe vendos
  `NeedsReview`. Klienti duhet te therrase `recalculate-solar` per rezultat te ri.
  Lista bosh heq segmentet, modelin e catise dhe rezultatin solar; para rillogaritjes
  duhen dhene segmente te reja. Gjurma e nderteses mbetet e ruajtur.
- Redaktimi refuzohet me `409` per `Pending` ose `Processing`. Inputet e pavlefshme
  kthejne `400`: maksimum 100 segmente, 512 pika/Polygon, 64 KiB tekst GeoJSON,
  siperfaqe pozitive me total maksimum 1,000,000 m², confidence ne [0,1],
  tilt ne [0,90] dhe azimut ne [0,360). Poligonet duhet te kene unaza te mbyllura,
  koordinata gjeografike te vlefshme dhe te mos vetenderpriten. `AreaM2` mbetet
  matje e dhene nga perdoruesi, jo siperfaqe e nxjerre automatikisht nga GeoJSON.
- `PUT /status` lejon anulimin e `Pending`/`Processing`; perseritja e statusit
  aktual eshte idempotente. Perfundimi kontrollohet nga worker-i/rillogaritja;
  `Failed -> Pending` behet vetem me `POST /retry`.
- Rillogaritja lejohet per `NeedsReview`, `Completed` dhe `CompletedWithWarnings`
  me model catie. Fallback-u solar vendos `CompletedWithWarnings`; rezultati i
  provider-it e heq paralajmerimin e vjeter te fallback-ut.
- Shkrimet e vjetruara kthejne `409`; klienti duhet ta rilexoje analizen.
- Recovery provon cdo 30 sekonda, edhe pas gabimeve te DB-se. Nje sweep lexon deri
  ne 1024 analiza Pending dhe queue-ja lokale deduplikon ID-te ne pritje.
- Worker-i ka timeout 5 minuta. Recovery rikthen Processing vetem kur lease-i
  eshte me i vjeter se 10 minuta ose mungon StartedAtUtc (rresht legacy).
  Nisja e nje instance tjeter nuk rikthen punen aktive. Ora e host-eve duhet te
  jete e sinkronizuar. Pas nje crash-i puna mund te prese deri ne skadimin e lease-it.
- Revision kontrollohet ne shkrimin e suksesit/deshtimit; nje worker qe ka humbur
  lease-in nuk mund te ndryshoje rezultatin e pronarit te ri. Imazhet ruhen ne
  keys te vecante per tentative. Upload-et pa commit mund te lene objekte orphan;
  pastrimi i tyre mbetet pune operative dhe nuk behet nga ky migrim.
