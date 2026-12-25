# CLAUDE.md — lexoje para se me prek kodin

Burimi i vertete per qellimin, arkitekturen edhe prioritetet osht
[`SOLARROOFAI_CLAUDE_CODE_CONTEXT.md`](SOLARROOFAI_CLAUDE_CODE_CONTEXT.md).
Ky file mbulon veq ato qe te kushtojne para ose kohe nese s'i din.

---

## ⚠️ Kuotat e provider-eve — lexoji PARA se me shkru ndonje cikel

### Mapbox Static Images — 50,000 kerkesa/muaj FALAS

| Kerkesa ne muaj | Kosto per 1,000 |
|---|---|
| deri 50,000 | **falas** |
| 50,001 – 500,000 | $1.00 |
| 500,001 – 1,000,000 | $0.80 |
| 1,000,001+ | $0.60 |

*(Cmimet e kontrolluara me 31 korrik 2026 — [mapbox.com/pricing](https://www.mapbox.com/pricing). Verifikoji perseri.)*

**Nje analize = nje kerkese Mapbox.** Prandaj:

- **Mos bo batch ose loop mbi adresa pa nje kufi eksplicit.** Nje cikel mbi
  737,149 gjurmet e Kosoves do ta digjte kuoten 14 here brenda pak minutash.
- Karta e lidhur me llogarine osht **bosh me qellim**. Tejkalimi s'faturon —
  po as s'sherben imazheri. Mbi 50k, sistemi mbetet pa imazhe.
- Testet perdorin `StubHandler`; **mos i lidh me API-n e vertete**.
- Nese te duhet me provu imazheri, provoje me nje-dy koordinata, jo me nje liste.

### PVGIS — falas, pa API key, po osht sherbim publik

Sherbim i Komisionit Evropian (JRC). S'ka faturim, po ka kufij te arsyeshem sjelljeje:

- Cache-i osht **30 dite** per qelize ~110 m. **Mos e fike** ne cikle ose teste.
- Retry osht i kufizuar (3 prova, backoff). Mos e ngrit pa arsye.
- Mos i bombardo me kerkesa paralele per te njejtin rajon.

### Microsoft Building Footprints — falas, po i rende

CDLA-Permissive-2.0: ruajtja, perdorimi komercial edhe ML-ja jane te lejuara.

- Importi osht **~57 MB i kompresuar / 737,149 rreshta** per Kosoven.
- Ekzekutohet **nje here**, me `dotnet run --project SolarRoofAI.Api -- import-footprints`.
- **Kurre per kerkese.** Nese nderpritet, ekzekutoje perseri: i shkarkon skedaret prape
  (~57 MB) edhe shton veq rreshtat qe mungojne. S'fshin asgje.
- Tile-at me version tjeter te dataset-it i le si jane, me nje warning ne log.

### Cloudflare R2

Cdo analize shkruan nje imazh (~70 KB). Fshirja e analizes e fshin edhe objektin.
Pa credentials, imazhet shkojne ne disk brenda container-it — dhe humben.

---

## Gracka qe i kane kushtu kohe dikujt tashme

- **Serveri osht MariaDB 10.2, jo MySQL 8.** Sintaksa `GEOMETRY ... SRID 0` s'pranohet,
  edhe skanimi i indeksit hapesinor te InnoDB deshton me *"Update locks cannot be
  acquired during a READ UNCOMMITTED transaction"* edhe kur sesioni osht REPEATABLE-READ.
  Prandaj gjurmet perdorin kolona bounding-box me indeks B-tree, jo `GEOMETRY`.
  `Database:ServerVersion` ende i thote Pomelo-s "MySQL 8.0.36" — mospërputhje e njohur.

- **Mos perdor `--no-build` me `dotnet ef`** pas ndryshimeve ne kod. Ka gjeneruar
  nje migrim krejt bosh edhe ka aplikuar hicgje, te dyja pa asnje gabim.

- **DDL ne MariaDB s'osht transaksional.** Nje migrim qe deshton ne mes le kolona
  gjysme te krijuara; pastroji me dore para se ta provosh perseri.

- **Nje entitet i ri i lidhur permes navigation property** me celes `Guid` te vendosur
  nga klienti trajtohet si UPDATE, jo INSERT. Shtoje shprehimisht me `db.X.Add(...)`.

- **`dotnet test` s'e kap nje app qe s'boot-on.** Nje celes koment brenda
  `Logging:LogLevel` e rrezoi startup-in edhe kaloi build-in e testet. Prandaj CI-ja
  e ngre app-in edhe godet `/`.

- **Auth osht i fikur ne Development, i detyrueshem ne Production.** Pa
  `Auth__ApiKeys__0`, app-i **refuzon me u ngritur** ne Production. Me qellim.

---

## Imazheria: mos e ngrit zoom-in

Imazheria e Mapbox/Maxar per Kosoven rurale osht **~0.2–0.4 m/px** (native ~zoom 18).
Mbi te, serveri interpolon. Provë mbi te njejten catie ne Skenderaj:

| zoom | madhesia e file-it | m/px |
|---|---|---|
| 17 | 206 KB | 0.439 |
| 18 | 118 KB | 0.219 |
| 19 | 90 KB | 0.110 |
| 20 | 73 KB | 0.055 |

Madhesia **bie** kur zoom-i rritet — s'ka detaj te ri, veq zbutje. Default-i osht
**19**; zoom 20 jep nje njolle qe s'lejon as vizatim dore te catise, as segmentim.

## Rregulla qe s'duhen thyer

- Secrets ne user-secrets ose environment variables. **Kurre ne repo.**
- CI s'perdor as secrets, as DB, as thirrje reale te provider-eve.
- Mos e quaj gjurmen 2D "roof segment" — shih `BuildingFootprint` kunder `RoofSegment`.
- Mos shpik tilt, azimut, pengesa ose faqe catie. Cdo heuristike duhet me pas
  `method`, `assumptions`, `confidence` edhe `warnings`.
- **`UsableAreaFactor = 0.25` osht kalibruar mbi NJE catie reale** ne Skenderaj
  (~13 panele, gjurme 129.6 m²). Vlerat e mehershme (0.65, 0.45) e mbivleresonin
  deri ne 2.2x. Mos e ngrit pa matje te reja.
