# Google Solar API — pse s'osht perdorur

Solar API i Google-it bon pikerisht ate qe bon ky sistem: e gjen catine, e ndan ne
segmente, edhe e llogarit potencialin diellor. Ne leter osht zevendesim i drejtperdrejte
per `MockAnalysisProcessor` **edhe** per `PvgisSolarProvider`.

S'osht implementuar per nje arsye te vetme: **mbulimi ne Kosove osht praktikisht zero.**

---

## 1. Si do te funksiononte

### `buildingInsights:findClosest`

```
GET https://solar.googleapis.com/v1/buildingInsights:findClosest
      ?location.latitude=42.6629
      &location.longitude=21.1655
      &requiredQuality=HIGH
      &key=<API_KEY>
```

Kthen, nder te tjera:

| Fusha | Cka jep |
|---|---|
| `solarPotential.roofSegmentStats[]` | Segmentet e catise: `pitchDegrees`, `azimuthDegrees`, siperfaqja, `center`, `boundingBox` |
| `solarPotential.solarPanelConfigs[]` | Konfigurime panelesh: `panelsCount` + `yearlyEnergyDcKwh` |
| `solarPotential.maxArrayPanelsCount` | Sa panele hyjne maksimalisht |
| `solarPotential.maxSunshineHoursPerYear` | Oret vjetore te diellit |
| `imageryQuality` | HIGH / MEDIUM / BASE per ate nderrtese |
| `financialAnalyses[]` | Skenare kosto-perfitim |
| `detectedArrays` | Panele qe ekzistojne tashme (me `additionalInsights=DETECTED_ARRAYS`) |

### `dataLayers`

Kthen URL-a drejt GeoTIFF-ave per nje rreze `radiusMeters` rreth pikes: DSM, RGB,
mask, flux vjetor, flux mujor, edhe shade per ore. URL-at skadojne per nje ore edhe
kerkojne autentikim. Perpos RGB-se, TIFF-at duken bosh ne nje shikues normal imazhesh —
duhet QGIS ose dicka e ngjashme.

### Ku do te futej ne kod

| Sot | Me Solar API |
|---|---|
| `MockAnalysisProcessor` — dy poligone hardcoded | `roofSegmentStats[]` -> `RoofSegment` |
| `PvgisSolarProvider` + `SolarEstimator` | `solarPanelConfigs[].yearlyEnergyDcKwh` |
| `MapboxImageryProvider` | `dataLayers` RGB (opsionale) |

Do te implementohej si nje `IAnalysisProcessor` i ri — abstraksioni ekziston tashme,
keshtu qe `AnalysisWorker`, ruajtja ne R2 edhe endpoint-at s'do te preken.

Dy kujdese po qe se vjen dita:

- `roofSegmentStats` jep `center` edhe `boundingBox`, **jo** konturin e sakte te
  segmentit. `RoofSegment.GeoJson` do te ishte drejtkendesh perafrues, jo poligon i
  vertete, pervec nese nxirret prej rasterave te `dataLayers`.
- `yearlyEnergyDcKwh` osht **DC**. Duhet derate per AC para se me u shfaqe si prodhim.

---

## 2. Pse s'osht implementuar

Google i publikon kufijte e mbulimit si GeoJSON. Kontrolluar me daten **2026-05-06**:

**19 prej 20 qyteteve te Kosoves jane jashte mbulimit.**

```
  PO   Prishtine
    -  Prizren        -  Peje          -  Gjakove      -  Mitrovice
    -  Ferizaj        -  Gjilan        -  Podujeve     -  Vushtrri
    -  Obiliq         -  Fushe Kosove  -  Lipjan       -  Drenas
    -  Skenderaj      -  Malisheve     -  Rahovec      -  Suhareke
    -  Kacanik        -  Viti          -  Kamenice
```

Grid me hap ~1.1 km mbi kufijte e Kosoves:

| Niveli | Mbulimi |
|---|---|
| HIGH | **1.7%** — nje njolle rreth Prishtines, plus nje rrip i shkrete ne veri |
| MEDIUM | 0% |
| BASE | 0% |
| Detected Arrays | 0% |

Per nje produkt qe u drejtohet instaluesve ne mbare vendin, me mbulu veq kryeqytetin
s'osht opsion. Prandaj:

- **Imagery** vjen prej Mapbox (`MapboxImageryProvider`, ne `Services/Imagery/`).
- **Rrezatimi** vjen prej PVGIS (`PvgisSolarProvider`), qe e mbulon Kosoven te teren.
- **Segmentimi i catise** mbetet i pa-implementuar; `MockAnalysisProcessor` ende kthen
  poligone hardcoded.

Kosto s'ka qene faktor. Ne volumet e nje MVP-je te dyja rruget bien brenda kuotave
falas. (Shenim: krediti prej $200/muaj i Google Maps Platform osht hequr me
**1 mars 2025** edhe osht zevendesuar me kuota falas per SKU — Static Maps Essentials
ka 10,000 kerkesa falas ne muaj. Solar API osht ne nje kategori ma te shtrenjte;
verifikoje vec nese ndonjehere behet i perdorshem.)

---

## 3. Si me e rikontrollu mbulimin

Mbulimi zgjerohet me kohe, keshtu qe kjo ia vlen me u perseritur para cdo vendimi te
madh. Skedaret jane publike, s'duhet API key:

```bash
curl -O https://developers.google.com/maps/documentation/solar/coverage/20260506_HIGH.geojson
```

(Ndryshoje daten — lidhjet aktuale jane ne
<https://developers.google.com/maps/documentation/solar/coverage>.)

Pastaj nje test point-in-polygon mbi `MultiPolygon`-in e file-it. Metoda e perdorur
ketu ishte ray casting, e validuar me kontrolle: Berlini doli i mbuluar ne tri nivele,
Tirana edhe Beogradi ne HIGH, kurse Shkupi, Sahara edhe mesi i Paqesorit dolen jashte —
domethene testi ndan sakte.

Nese ndonjehere HIGH e mbulon pjesen ma te madhe te vendit, atehere `buildingInsights`
e zevendeson njeheresh edhe segmentimin edhe llogaritjen diellore, edhe kjo faqe duhet
rishikuar.
