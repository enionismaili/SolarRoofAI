# SolarRoofAI — Konteksti i projektit dhe funksionimi i parashikuar

**Dokument orientues për Claude Code**  
**Versioni:** 1.0  
**Data:** 31 korrik 2026

---

## 1. Përmbledhje ekzekutive

SolarRoofAI është një API për analizën paraprake të potencialit fotovoltaik të një ndërtese duke u nisur nga koordinatat gjeografike.

Përdoruesi jep:

- latitude;
- longitude;
- në mënyrë opsionale, specifikat e panelit dhe disa supozime për çatinë.

Sistemi duhet të kthejë:

- poligonin e ndërtesës ose gjeometrinë bazë të çatisë;
- sipërfaqen planimetrike të ndërtesës;
- sipërfaqen e vlerësuar si të përdorshme për panele;
- numrin e paneleve që mund të vendosen;
- fuqinë e instaluar të sistemit në kWp;
- prodhimin vjetor të vlerësuar në kWh;
- supozimet, kufizimet, paralajmërimet dhe nivelin e besueshmërisë së rezultatit.

Tregu primar është **Kosova**. Tregjet dytësore janë **Shqipëria, Maqedonia e Veriut, Serbia, Mali i Zi dhe Bosnja dhe Hercegovina**.

SolarRoofAI nuk duhet të varet nga Google Solar API, sepse mbulimi i tij në Kosovë është praktikisht i pamjaftueshëm. Arkitektura duhet të jetë e pavarur nga provider-i dhe të përdorë:

- **Microsoft Global ML Building Footprints** për poligonet e ndërtesave;
- **PVGIS** për prodhimin dhe potencialin solar sipas lokacionit, pjerrësisë dhe orientimit;
- **Mapbox Satellite / Static Images** për imazheri, verifikim vizual dhe paraqitje në UI.

Pika më e rëndësishme konceptuale është kjo:

> Microsoft Building Footprints jep konturin 2D të ndërtesës, jo segmentet reale të çatisë, pjerrësinë, azimutin, oxhaqet, dritaret e çatisë ose hijëzimin lokal.

Prandaj MVP-ja duhet të prodhojë një **vlerësim të deklaruar qartë**, jo të pretendojë se ka kryer analizë inxhinierike ose segmentim të saktë 3D të çatisë.

---

## 2. Qëllimi i produktit

Qëllimi është që nga një koordinatë të krijohet automatikisht një raport paraprak solar për një shtëpi ose ndërtesë rezidenciale.

Rasti tipik i përdorimit:

1. Përdoruesi zgjedh shtëpinë në hartë ose shkruan adresën.
2. Frontend-i e shndërron adresën në koordinata.
3. Backend-i identifikon ndërtesën përkatëse.
4. Llogarit sipërfaqen e saj.
5. Vlerëson sipërfaqen e përdorshme.
6. Vendos ose përllogarit panelet brenda zonës së përdorshme.
7. Llogarit fuqinë e sistemit.
8. Merr nga PVGIS prodhimin solar për konfigurimin përkatës.
9. Kthen rezultatet dhe gjeometrinë që frontend-i t’i vizatojë mbi hartë ose fotografi satelitore.

Produkti duhet të jetë i dobishëm për:

- pronarë shtëpish;
- instalues fotovoltaikë;
- kompani që përgatisin oferta paraprake;
- platforma që duan të automatizojnë lead qualification;
- komuna ose organizata që bëjnë vlerësime në shkallë më të gjerë.

Ky është një **pre-feasibility estimator**. Nuk zëvendëson:

- matjen fizike të objektit;
- projektin elektrik;
- analizën strukturore;
- inspektimin e çatisë;
- analizën profesionale të hijëzimit;
- lejet dhe verifikimet ligjore.

---

## 3. Çfarë është dhe çfarë nuk është “AI” në këtë projekt

Emri SolarRoofAI nuk do të thotë se çdo hap duhet të përdorë një LLM ose model gjenerativ.

MVP-ja duhet të jetë kryesisht një pipeline determinist:

- kërkim gjeohapësinor;
- përpunim poligonesh;
- llogaritje sipërfaqesh;
- panel packing;
- thirrje të PVGIS;
- ruajtje dhe kthim rezultatesh.

AI/Computer Vision mund të shtohet më vonë për:

- identifikimin e segmenteve reale të çatisë nga imazheria;
- klasifikimin e tipit të çatisë;
- zbulimin e oxhaqeve, dritareve dhe pengesave;
- vlerësimin e hijëzimit;
- vlerësimin e pjerrësisë dhe orientimit;
- krahasimin e footprint-it me imazherinë më të re.

Claude Code nuk duhet të shtojë LLM në rrjedhën bazë vetëm për shkak të emrit “AI”.

---

## 4. Provider-at e vendosur

### 4.1 Microsoft Global ML Building Footprints

Microsoft është provider-i i zgjedhur për footprint-et e ndërtesave.

Dataset-i është një dataset global i poligoneve të ndërtesave, i publikuar si të dhëna të shkarkueshme dhe i ndarë sipas shtetit dhe quadkey-ve. Nuk duhet trajtuar si një API e zakonshme ku për çdo analizë dërgohet një kërkesë te Microsoft.

Implementimi i rekomanduar është:

1. Të shkarkohen vetëm partition-et që mbulojnë Kosovën.
2. Më pas të shtohen vendet e tjera të Ballkanit Perëndimor.
3. Të dhënat të importohen në databazën tonë ose në një spatial store të dedikuar.
4. Poligonet të kenë spatial index.
5. Në kohën e analizës të bëhet query lokal sipas koordinatës.
6. Të ruhet versioni i dataset-it dhe metadata e burimit.

Microsoft footprint duhet të përdoret për:

- identifikimin e ndërtesës;
- konturin 2D;
- sipërfaqen planimetrike;
- orientimin e përafërt të formës së ndërtesës;
- krijimin e zonës fillestare ku mund të provohet panel layout.

Nuk duhet të përdoret si provë e drejtpërdrejtë për:

- numrin real të faqeve të çatisë;
- pjerrësinë reale;
- azimutin real të secilës faqe;
- lartësinë, përveç kur atributi ekziston dhe kalon validimin;
- pengesat mbi çati;
- hijëzimin nga ndërtesat ose pemët.

### 4.2 PVGIS

PVGIS është provider-i i zgjedhur për potencialin dhe prodhimin solar.

PVGIS duhet të thirret vetëm nga backend-i. Për një konfigurim fixed PV mund të përdoren:

- latitude dhe longitude;
- `peakpower` në kW;
- `loss` në përqindje;
- `angle` si pjerrësi nga horizontali;
- `aspect` si orientim, sipas konventës së PVGIS;
- JSON output.

Për orientimin e PVGIS:

- `0` = jug;
- `90` = perëndim;
- `-90` = lindje.

Për një sistem prej 1 kWp mund të merret prodhimi specifik vjetor dhe pastaj të shumëzohet me kWp e sistemit. Alternativisht, PVGIS mund të thirret direkt me fuqinë reale të sistemit dhe të përdoret rezultati vjetor i tij.

Nëse ka disa segmente reale ose të supozuara të çatisë, prodhimi duhet llogaritur veçmas për secilin segment dhe pastaj të mblidhet.

Duhet të ketë:

- timeout;
- retry të kontrolluar;
- caching sipas lokacionit dhe konfigurimit;
- respektim të rate limit;
- ruajtje të versionit dhe parametrave të kërkesës;
- fallback të qartë, jo numra të sajuar.

### 4.3 Mapbox

Mapbox përdoret për:

- fotografi satelitore ose ajrore;
- paraqitjen e footprint-it mbi imazh;
- verifikim vizual nga përdoruesi;
- zgjedhjen manuale mes disa ndërtesave kandidate;
- përgatitjen e imazhit që më vonë mund të analizohet me Computer Vision.

Në MVP, Mapbox nuk duhet konsideruar burim primar i gjeometrisë. Gjeometria fillestare vjen nga Microsoft footprint dataset.

Duhet të ruhet attribution-i dhe metadata e burimit sipas kërkesave të provider-it.

---

## 5. Rrjedha e plotë e analizës

```mermaid
flowchart TD
    A[Klienti dërgon latitude/longitude] --> B[POST /api/analyses]
    B --> C[Ruaj Analysis = Pending]
    C --> D[Vendos Analysis ID në queue]
    D --> E[AnalysisWorker: Processing]
    E --> F[Microsoft Footprint Lookup]
    F --> G{U gjet ndërtesa?}
    G -- Jo --> H[Failed ose NeedsReview: BuildingNotFound]
    G -- Po --> I[Normalizim dhe validim i poligonit]
    I --> J[Llogaritje e sipërfaqes në m²]
    J --> K[Krijim i usable roof polygon]
    K --> L[Panel layout / panel count]
    L --> M[Llogarit system kWp]
    M --> N[PVGIS estimate]
    N --> O[Ruaj rezultatet dhe provider metadata]
    O --> P[Completed ose CompletedWithWarnings]
    P --> Q[Frontend vizaton footprint dhe panelet mbi Mapbox]
```

### 5.1 Krijimi i analizës

Endpoint-i pranon latitude dhe longitude, i validon, krijon analizën me status `Pending`, e ruan dhe e vendos në queue.

Përgjigjja fillestare duhet të jetë `201 Created` ose `202 Accepted` dhe të përmbajë URL-në ku mund të kontrollohet statusi.

### 5.2 Gjetja e ndërtesës

Nga koordinata krijohet një point me renditje të saktë:

- X = longitude;
- Y = latitude.

Rregullat e zgjedhjes:

1. Prefero poligonin që e përmban pikën.
2. Nëse asnjë poligon nuk e përmban pikën, kërko ndërtesën më të afërt brenda një distance të konfigurueshme, për shembull 25–40 metra.
3. Nëse ka disa kandidate, renditi sipas:
   - contains/intersects;
   - distancës;
   - confidence të Microsoft;
   - validitetit të gjeometrisë;
   - sipërfaqes së arsyeshme;
   - përputhjes vizuale, kur kjo të implementohet.
4. Nëse rezultati është i paqartë, kthe kandidatët për zgjedhje manuale dhe përdor status `NeedsReview`.
5. Mos shpik poligon kur nuk gjendet ndërtesë.

### 5.3 Llogaritja e sipërfaqes

GeoJSON-i në WGS84 nuk duhet përdorur direkt për sipërfaqe metrike.

Gjeometria duhet:

1. të validohet dhe, kur është e mundur, të riparohet;
2. të projektohet në një CRS metrik të përshtatshëm për lokacionin;
3. pastaj të llogaritet sipërfaqja në m².

Për Kosovën, UTM Zone 34N zakonisht është i përshtatshëm, por sistemi nuk duhet ta hardcode-ojë atë për tërë Ballkanin. Projekcioni duhet të zgjidhet dinamikisht sipas longitude ose të përdoret një metodë gjeodezike e besueshme.

Duhet të ruhen të dyja:

- `footprintAreaM2`: sipërfaqja planimetrike;
- `estimatedRoofSurfaceAreaM2`: sipërfaqja e vlerësuar e çatisë, vetëm nëse përdoret një pjerrësi e supozuar ose e matur.

Nëse pjerrësia është `tilt`, një vlerësim i thjeshtë mund të jetë:

```text
estimatedRoofSurfaceAreaM2 = footprintAreaM2 / cos(tilt)
```

Ky rezultat duhet etiketuar si vlerësim, jo matje reale.

### 5.4 Modeli i çatisë në MVP

Në MVP nuk ka të dhëna të mjaftueshme për të prodhuar segmente reale të çatisë.

Prandaj përdor një nga modelet e mëposhtme:

#### Modeli A — Footprint-only

- Një poligon i vetëm.
- Pjerrësia dhe orientimi janë `unknown`.
- Panel count llogaritet brenda footprint-it të zvogëluar me setback.
- PVGIS përdor një skenar të deklaruar qartë, për shembull optimum ose konfigurim të zgjedhur nga përdoruesi.

#### Modeli B — Heuristic roof model

- Orientimi i ndërtesës vlerësohet nga minimum rotated rectangle ose longest edge.
- Mund të krijohen dy faqe të supozuara për një çati gable.
- Çdo pjerrësi dhe orientim duhet të ketë `source = heuristic` dhe confidence të ulët ose mesatar.
- Ky model nuk duhet paraqitur si roof segmentation real.

#### Modeli C — User-assisted

- Përdoruesi zgjedh tipin e çatisë.
- Jep pjerrësinë dhe drejtimin.
- Sistemi rillogarit panel layout dhe PVGIS.

Për MVP rekomandohet Modeli A, me mundësi për input manual. Modeli B mund të shtohet si eksperiment i kontrolluar.

### 5.5 Sipërfaqja e përdorshme

Metoda e rekomanduar:

1. Fillo me footprint polygon.
2. Apliko inward buffer për setback nga skajet.
3. Zbrit pengesat e njohura, kur të ekzistojnë.
4. Rezultati bëhet `usableRoofPolygon`.
5. Llogarit `usableAreaM2` nga poligoni i ri.

Fallback i MVP-së mund të jetë:

```text
usableAreaM2 = footprintAreaM2 × usableAreaFactor
```

Por ky fallback duhet:

- të përdoret vetëm kur panel packing gjeometrik nuk është implementuar;
- të jetë i konfigurueshëm;
- të shfaqet në `assumptions`;
- të mos përdorë faktor tepër optimist si default pa validim lokal.

### 5.6 Vendosja e paneleve

Numri i paneleve nuk duhet të mbështetet përgjithmonë vetëm në pjesëtimin e sipërfaqes me sipërfaqen e panelit.

Panel layout engine duhet:

1. të marrë poligonin e përdorshëm;
2. të marrë dimensionet reale të modulit;
3. të aplikojë spacing dhe setback;
4. të provojë portrait dhe landscape;
5. të provojë disa kënde orientimi;
6. të pranojë vetëm drejtkëndëshat që ndodhen plotësisht brenda poligonit;
7. të zgjedhë konfigurimin me numrin ose prodhimin më të mirë;
8. të kthejë gjeometrinë e secilit panel si GeoJSON.

Për fazën e parë lejohet area heuristic, por përgjigjja duhet të ketë:

```json
{
  "panelCountMethod": "area-heuristic",
  "warning": "Panel count does not yet use geometric packing."
}
```

### 5.7 Llogaritja e fuqisë

```text
systemKw = panelCount × panelWatt / 1000
```

Specifikat e panelit duhet të vijnë nga konfigurimi ose kërkesa, jo nga konstante të shpërndara në kod.

Defaults aktuale mund të përdoren vetëm si placeholder të dokumentuar:

- panel power: 435 W;
- width: 1.134 m;
- height: 1.762 m;
- system losses: 14%.

### 5.8 Llogaritja e energjisë vjetore

Metoda e preferuar:

1. Llogarit kWp e sistemit.
2. Përcakto tilt dhe aspect për segmentin ose skenarin.
3. Thirr PVGIS.
4. Përdor rezultatin vjetor të PVGIS.
5. Për disa segmente, llogarit dhe mblidh rezultatet.

Formula aktuale:

```text
systemKw × peakSunHours × 365 × performanceRatio
```

mund të mbahet vetëm si fallback ose për testim. Nuk duhet të jetë metoda kryesore kur PVGIS është funksional, sepse PVGIS tashmë modelon variacionin sezonal dhe parametrat e sistemit më mirë se një mesatare e vetme e peak sun hours.

---

## 6. Kontrata e rekomanduar e rezultatit

Shembull konceptual, jo domosdoshmërisht kontrata finale:

```json
{
  "id": "analysis-guid",
  "status": "CompletedWithWarnings",
  "location": {
    "latitude": 42.6629,
    "longitude": 21.1655
  },
  "building": {
    "geometry": { "type": "Polygon", "coordinates": [] },
    "footprintAreaM2": 112.4,
    "source": "microsoft-global-ml-building-footprints",
    "datasetVersion": "2026-07-24",
    "sourceConfidence": 0.88,
    "selectionMethod": "point-contained"
  },
  "roofModel": {
    "method": "footprint-only",
    "estimatedRoofSurfaceAreaM2": 112.4,
    "usableAreaM2": 73.1,
    "tiltDeg": null,
    "azimuthDegNorthClockwise": null,
    "confidence": "low"
  },
  "panelLayout": {
    "method": "polygon-packing",
    "panelModel": "generic-435w",
    "panelWidthM": 1.134,
    "panelHeightM": 1.762,
    "panelWatt": 435,
    "count": 31,
    "systemKw": 13.49,
    "panelsGeoJson": {
      "type": "FeatureCollection",
      "features": []
    }
  },
  "solarEstimate": {
    "provider": "pvgis",
    "annualKwh": 17640,
    "specificYieldKwhPerKwp": 1307,
    "lossPercent": 14,
    "tiltDeg": 30,
    "pvgisAspect": 0
  },
  "assumptions": [
    "The Microsoft polygon is treated as the roof footprint.",
    "Roof obstacles are not detected.",
    "Tilt and azimuth were supplied by the selected scenario."
  ],
  "warnings": [
    "This is a preliminary estimate and not an engineering design."
  ],
  "createdAtUtc": "2026-07-31T08:00:00Z",
  "completedAtUtc": "2026-07-31T08:00:02Z"
}
```

Duhet të vendoset një konventë e vetme për azimutin e brendshëm të sistemit. Rekomandim:

- brenda domain-it: `0° = north`, clockwise;
- adapter-i i PVGIS e konverton në konventën e PVGIS ku `0 = south`, `90 = west`, `-90 = east`.

Mos përziej dy konventat pa emra të qartë të fushave.

---

## 7. Arkitektura e rekomanduar e kodit

```text
SolarRoofAI.Api
├── Contracts
├── Domain
│   ├── Analysis
│   ├── BuildingFootprint
│   ├── RoofModel
│   ├── PanelLayout
│   ├── SolarEstimate
│   └── ProviderMetadata
├── Endpoints
├── Persistence
├── Services
│   ├── Analysis
│   │   ├── IAnalysisProcessor
│   │   └── AnalysisProcessor
│   ├── Footprints
│   │   ├── IBuildingFootprintProvider
│   │   ├── MicrosoftFootprintProvider
│   │   ├── FootprintSelector
│   │   └── MicrosoftFootprintImporter
│   ├── Geometry
│   │   ├── GeometryValidator
│   │   ├── AreaCalculator
│   │   └── ProjectionService
│   ├── Roofs
│   │   └── IRoofModelEstimator
│   ├── Panels
│   │   ├── IPanelLayoutEngine
│   │   └── PolygonPanelLayoutEngine
│   ├── Solar
│   │   ├── ISolarProvider
│   │   └── PvgisSolarProvider
│   └── Imagery
│       ├── IImageryProvider
│       └── MapboxImageryProvider
├── Workers
└── Options
```

### Interface-t e rekomanduara

```csharp
public interface IBuildingFootprintProvider
{
    Task<FootprintLookupResult> FindAsync(
        double latitude,
        double longitude,
        CancellationToken cancellationToken);
}

public interface IPanelLayoutEngine
{
    Task<PanelLayoutResult> CreateLayoutAsync(
        RoofUsableGeometry roof,
        PanelSpecification panel,
        CancellationToken cancellationToken);
}

public interface ISolarProvider
{
    Task<SolarYieldResult> EstimateAsync(
        SolarYieldRequest request,
        CancellationToken cancellationToken);
}
```

`ISolarProvider` nuk duhet të kthejë panel count. Panel count është përgjegjësi e panel layout engine. Solar provider duhet të marrë konfigurimin e sistemit dhe të kthejë prodhimin solar.

---

## 8. Gjendja aktuale e kodit në ZIP

Projekti aktual është një backend fillestar me:

- ASP.NET Core Minimal API;
- target framework `net10.0`;
- Entity Framework Core;
- MySQL përmes Pomelo;
- `Analysis`, `RoofSegment` dhe `SolarSummary` entities;
- endpoints për create, list, get, delete, retry, imagery dhe recalculate solar;
- një queue in-memory me `System.Threading.Channels`;
- një `BackgroundService` që i proceson analizat;
- statuset `Pending`, `Processing`, `Completed` dhe `Failed`;
- local/fake imagery provider;
- fake solar provider;
- hardcoded mock roof polygons;
- llogaritje heuristic për panel count dhe kWh.

Kjo bazë mund të ruhet, por provider-at mock duhet të zëvendësohen.

### Probleme dhe borxhe teknike të dukshme

1. `MockAnalysisProcessor` krijon dy poligone hardcoded dhe nuk analizon koordinatën reale.
2. `FakeSolarProvider` kthen numra statikë.
3. Formula solar dhe panel count janë të dublikuara në processor dhe endpoint-in `recalculate-solar`.
4. Konfigurimi `SolarEstimation` ekziston në `appsettings`, por kodi përdor konstante hardcoded.
5. `IImageryProvider` regjistrohet dy herë; kur injektohet një instance e vetme, regjistrimi i fundit fiton.
6. GeoJSON ruhet si string dhe nuk ka spatial index.
7. Queue është in-memory; analizat humbin në restart dhe nuk përkrahet horizontal scaling.
8. Statuset ruhen si string pa enum ose state machine të centralizuar.
9. Nuk ruhet versioni i dataset-it, parametrat e provider-it ose assumptions.
10. Connection information nuk duhet të ruhet në source-controlled `appsettings.json`; duhet kaluar në environment variables ose secret store.
11. `RoofSegment` aktualisht përdoret edhe pse sistemi real ende nuk ka roof segment detection.
12. Duhet kontrolluar përputhja e versioneve të .NET, EF Core dhe Pomelo para implementimeve të reja.

---

## 9. Ndryshimet e para që Claude Code duhet të bëjë

### Faza 1 — Pastrimi i domain-it

1. Shto `BuildingFootprint` si koncept të veçantë nga `RoofSegment`.
2. Shto provider metadata, assumptions dhe warnings.
3. Krijo enums për statuset dhe metodat e llogaritjes.
4. Centralizo panel specifications dhe solar options përmes `IOptions`.
5. Nxirr panel calculation nga endpoint-i në service të dedikuar.

### Faza 2 — Microsoft footprint ingestion dhe lookup

1. Krijo importer për partition-et e Microsoft.
2. Lexo stream-et e kompresuara pa i ngarkuar të gjitha në memory.
3. Parse line-delimited GeoJSON.
4. Valido dhe ruaj poligonet.
5. Krijo spatial index.
6. Implemento point-in-polygon dhe nearest-building query.
7. Kthe metadata dhe confidence.
8. Shto fixtures lokale për teste, që test suite të mos varet nga interneti.

Për storage:

- Nëse ruhet MySQL, përdor geometry column me SRID të saktë dhe spatial index.
- Nëse lejohet ndryshim infrastrukture, PostGIS është alternativë më e fuqishme për query gjeohapësinore.
- Mos bëj remote download të dataset-it për çdo analizë.

### Faza 3 — PVGIS provider real

1. Implemento typed `HttpClient`.
2. Krijo request model me kWp, losses, tilt dhe aspect.
3. Konverto azimutin nga domain convention në PVGIS convention.
4. Parse annual energy dhe monthly values.
5. Implemento timeout, retry dhe cache.
6. Largo numrat statikë të `FakeSolarProvider` nga production path.
7. Mbaj fake provider vetëm për development dhe tests.

### Faza 4 — Panel layout MVP

1. Gjenero usable polygon me inward buffer.
2. Provo portrait dhe landscape.
3. Kthe panel geometries.
4. Mbaj area heuristic vetëm si fallback të deklaruar.

### Faza 5 — Mapbox integration

1. Implemento `MapboxImageryProvider`.
2. Përdor bbox/zoom konsistent.
3. Lejo overlay të footprint-it dhe panel layout-it.
4. Ruaj source dhe attribution.
5. Mos ruaj imazhe pa kontrolluar kushtet e licencimit dhe caching-ut.

### Faza 6 — Përmirësime të mëvonshme

- roof plane segmentation;
- obstacle detection;
- local shadow analysis;
- digital surface models/LiDAR;
- user correction workflow;
- economic analysis, payback dhe tariff models;
- batch analysis për lagje ose komuna.

---

## 10. Statuset dhe trajtimi i gabimeve

Statuset e rekomanduara:

```text
Pending
Processing
NeedsReview
Completed
CompletedWithWarnings
Failed
Cancelled
```

Failure dhe warning codes duhet të jenë machine-readable:

```text
BuildingNotFound
MultipleBuildingsFound
InvalidFootprintGeometry
FootprintDatasetUnavailable
ImageryUnavailable
PvgisUnavailable
PvgisInvalidResponse
PanelLayoutFailed
UnsupportedLocation
AnalysisTimedOut
```

Mos e shfaq vetëm `ex.Message` si kontratë API. Ruaj:

- error code;
- safe public message;
- internal diagnostic message/log;
- retryable flag.

---

## 11. Queue dhe reliability

Queue aktuale me `Channel<Guid>` është e pranueshme vetëm për development dhe një instance të vetme.

Në production duhet planifikuar:

- durable queue;
- idempotent processing;
- lease/lock për një analizë;
- retry me backoff;
- dead-letter handling;
- recovery e analizave që kanë mbetur `Processing` pas restart-it;
- unique constraints që parandalojnë duplikimin e rezultateve.

Procesori duhet të jetë idempotent: nëse analiza ekzekutohet dy herë, rezultati nuk duhet të krijojë segmente ose summary të dyfishta.

---

## 12. Siguria dhe privatësia

1. Mos commit-o connection strings, API tokens ose secrets.
2. Përdor environment variables, user secrets ose secret manager.
3. Valido input-et dhe vendos rate limiting për endpoint-et publike.
4. Vendos limite për koordinatat dhe numrin e analizave.
5. Log-et nuk duhet të përmbajnë tokens.
6. Koordinatat e shtëpisë mund të konsiderohen të dhëna sensitive në kontekst përdoruesi; cakto retention policy.
7. Për çdo provider ruaj vetëm metadata të nevojshme.

---

## 13. Testet e domosdoshme

### Footprint tests

- koordinata brenda një poligoni e zgjedh atë poligon;
- koordinata pak jashtë e zgjedh ndërtesën më të afërt brenda threshold-it;
- koordinata pa ndërtesë kthen `BuildingNotFound`;
- disa kandidatë kthejnë `NeedsReview` ose zgjedhje deterministe;
- MultiPolygon dhe invalid geometry trajtohen;
- area në m² llogaritet me tolerancë të njohur.

### Panel layout tests

- panelet nuk dalin jashtë usable polygon;
- respektohen setback dhe spacing;
- portrait/landscape japin rezultat determinist;
- poligonet e vogla kthejnë zero panele;
- holes dhe concave polygons trajtohen.

### PVGIS tests

- azimuth conversion është korrekt;
- request-i ka parametrat e duhur;
- annual energy parse-ohet saktë;
- timeout dhe 429 trajtohen;
- cache key ndryshon me tilt, aspect, loss dhe kWp;
- testet përdorin mocked HTTP responses.

### Pipeline tests

- `Pending → Processing → Completed`;
- provider failure jep `Failed` ose `CompletedWithWarnings` sipas rastit;
- retry nuk krijon rezultate të dyfishta;
- restart recovery funksionon kur të shtohet durable queue.

---

## 14. Definition of Done për MVP-në e parë reale

MVP-ja konsiderohet funksionale kur:

1. Pranon latitude/longitude në Kosovë.
2. Gjen footprint-in real të ndërtesës nga të dhënat e Microsoft.
3. Kthen poligonin dhe sipërfaqen metrike.
4. Llogarit usable area me metodë të deklaruar.
5. Kthen panel count dhe system kWp.
6. Merr annual kWh nga PVGIS, jo nga numra fake.
7. Kthen assumptions, warnings dhe confidence.
8. Frontend-i mund ta vizatojë footprint-in mbi Mapbox.
9. Nuk ka gjeometri ose rezultate hardcoded në production.
10. Testet kryesore kalojnë pa varësi nga shërbime të jashtme.
11. Secrets nuk janë në repository.
12. Kur të dhënat mungojnë, sistemi kthen rezultat të sinqertë dhe të strukturuar, jo një vlerësim të sajuar.

---

## 15. Udhëzim i drejtpërdrejtë për Claude Code

Kur punon në këtë repository:

- Ruaje arkitekturën asinkrone `API → queue → worker`, por bëje të zëvendësueshme me durable queue.
- Mos e lidh domain-in direkt me Microsoft, Mapbox ose PVGIS; përdor interfaces dhe adapters.
- Zëvendëso mock-at në hapa të vegjël dhe të testueshëm.
- Mos e quaj footprint-in 2D “roof segment” pa metadata që sqaron burimin dhe metodën.
- Mos shpik tilt, azimuth, pengesa ose roof planes.
- Çdo heuristic duhet të ketë `method`, `assumptions`, `confidence` dhe `warnings`.
- Përdor PVGIS si burimin kryesor për annual solar yield.
- Panel count duhet të ndahet nga solar provider.
- Llogarit sipërfaqet vetëm në një sistem koordinativ metrik ose me metodë gjeodezike.
- Mbaj kontratat API backward-compatible kur është e arsyeshme, por prefero domain të saktë ndaj emërtimeve të vjetra mashtruese.
- Shto teste para ose së bashku me çdo provider real.
- Mos bëj refactor të panevojshëm jashtë fushës së hapit aktual.
- Për çdo ndryshim, dokumento se cilin hap të pipeline-it e bën real dhe cilat kufizime mbeten.

### Prioriteti i menjëhershëm

Prioriteti i parë i implementimit është:

```text
Microsoft footprint data ingestion
→ spatial lookup nga latitude/longitude
→ ruajtje e footprint-it real
→ PVGIS provider real
→ rezultat transparent me area, panel count, kWp dhe annual kWh
```

Roof segmentation me Computer Vision nuk është kusht për MVP-në e parë dhe nuk duhet të bllokojë implementimin e footprint + PVGIS pipeline.

---

## 16. Referenca teknike të verifikuara

Dokumentacioni që duhet përdorur si burim autoritativ:

- Microsoft `GlobalMLBuildingFootprints` repository dhe dataset-links aktual.
- Licenca `CDLA Permissive 2.0` e dataset-it të Microsoft.
- Dokumentacioni zyrtar i JRC/European Commission për PVGIS API.
- Dokumentacioni zyrtar i Mapbox Static Images API dhe Mapbox Satellite tileset.

Faktet e provider-ëve në këtë dokument janë kontrolluar më **31 korrik 2026**. Implementimi duhet të fiksojë versionin e dataset-it dhe të mos supozojë se URL-të, formatet ose versionet mbeten përgjithmonë të pandryshuara.
