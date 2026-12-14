# Slice S2: tours (`/tour`, `/tour-detail`, related tours)

State: **generated, compiled, tested. Waiting for acceptance.**

## 1. Behavior table

| Trigger | Behavior | Evidence | Status |
|---|---|---|---|
| GET `tour.aspx?id=N` | Category = Db_tour_SelectOne(N). Title "{category} - {Title2}", H1 = category | `App_Web_tour.aspx.*` Page_Init, lines 188–200 | Converted |
| same | List = Db_Tourlist_SelectID(N): every item of the category, **random order** (`ORDER BY Rnd(...)`) | queries.txt `Db_Tourlist_SelectID`; tour Page_Init | Converted (`ORDER BY RAND()`) |
| same, list card | Link `tour-detail.aspx?id={item}&tid={page category}&title={pkg(category)}-{pkg(item)}.html`; image `{Title3}/images/{FileImage}`; "From: {TourPrice}"; H3 has `text-transform:capitalize`; "{TourTitle}: " + Tourday; Tourdes HTML; "View Details" | tour lines 200–282 | Converted |
| same, Related Tours | Db_Tourlist_SelectAll: **3 random items** from any category; link uses the row's own tour_id and TourTitle; H3 without style | tour `Display_Related`, lines 286–415 | Converted |
| GET `tour-detail.aspx?id=I&tid=T` | Standalone page (no master): header without slideshow, own inline CSS and JS, `slidetour/` slider, footer | `tour-detail.aspx` | Converted to `_TourLayout` |
| same | Title "{item} - {category}" (no brand). Breadcrumb link `tour.aspx?id=T&title={pkg(category)}.html` | tour-detail lines 568–577 | Converted |
| same | Slider: 5 images from FileImage, Tourstart, Tourend, Tourterm, Tourinexclude (these columns hold file names) | line 585 | Converted |
| same | Tourday as "tour code", Tourdes, "Start From: {TourPrice}", Tourdetail as itinerary | lines 578–583 | Converted (HTML sanitized) |
| same | Two "Book Now" buttons `booking.aspx?id=I&tid=T&title={pkg(category)}-{pkg(item)}.html`, title "Book - {item} - {category}" | lines 582, 584 | Converted (`/booking` arrives in S3) |
| same | Related Tours: 3 random, same card as tour.aspx Related | lines 586–711 | Converted |
| Missing id | `CInt(Nothing)` = 0 → empty page, HTTP 200 | Page_Init | **Changed: 404** (see 7.1) |
| Non-numeric id | `CInt("abc")` throws → error page, HTTP 500 | Page_Init | **Changed: 404** |
| Unknown id | Empty Db_Tour object → empty page " - Jeep Angkor Siem Reap", HTTP 200 | `Gettourone` returns `new Db_Tour()` | **Changed: 404** |
| tid that does not match the item's own category | Shown as-is (breadcrumb shows the tid category) | no check in Page_Init | Kept |
| ShareThis and Universal Analytics on tour-detail | Removed | D7 | Removed (approved) |

`pkg()` = `LegacySlug.ForPackage`: lowercase, " "→"-", "&"→"-", then "--" removed. The main menu uses the simpler `ForMenu` rule (no "&" handling), as in the legacy code.

## 2. Mapping

| Legacy | New |
|---|---|
| tour.aspx + `tour.Page_Init` + `Display_Related` | `Pages/Tour.cshtml`, `Pages/TourPageModels.cs` (`TourModel`) |
| tour-detail.aspx + `tour_detail.Page_Init` | `Pages/TourDetail.cshtml`, `TourDetailModel` |
| tour-detail.aspx page shell | `Pages/Shared/_TourLayout.cshtml`, `wwwroot/css/tour-detail.css`, `wwwroot/js/tour-detail-legacy.js` |
| t_box card string building | `Pages/Shared/_TourCard.cshtml` |
| Header/nav and footer (same in master and tour-detail) | `Pages/Shared/_SiteHeaderNav.cshtml`, `_SiteFooter.cshtml` (now used by `_Layout` too; markup unchanged) |
| Db_tour_SelectOne, Db_Tourlist_SelectOne/SelectID/SelectAll | `MySqlSiteContentRepository` (`ITourRepository`) |
| URL, title and slug rules | `JeepAngkor.Core/Content/Tours.cs` (`TourPageService`) |

## 3. Redirects and config

The S1 redirects already cover `/tour.aspx` and `/tour-detail.aspx` (query kept). No new config keys.

## 4. Tests and results (run 2026-12-14)

| Check | Result | Evidence |
|---|---|---|
| Release build (Web, Core, Data, tool, both test projects) | PASS | 0 warnings, 0 errors. Built per project, because the solution file was replaced (see 7.3) |
| Unit tests | PASS | 37 passed (7 new: links, slugs with "&", related rows, detail columns, unknown ids) |
| Integration tests, with MySQL | PASS | 24 passed, 0 skipped (new: tour markup, detail shell, 6 cases of 404, MySQL tour queries) |
| Site against throwaway MySQL | PASS | `/tour?id=58`, `/tour?id=67`, `/tour-detail?id=38&tid=58`, `/tour-detail?id=49&tid=67` = 200; `/tour?id=1` = 404 |
| Markup compared with live `tour.aspx?id=58` | PASS | Same tag count in the content area (145 vs 145); text differs only by the random order |
| Visual check | PARTIALLY VERIFIED | Side by side with live at 1440 px (tour, tour-detail) and 375 px (tour-detail): same layout. 768/1024/1920 not done |

## 5. Security notes

- All ids are bound as integers and passed as SQL parameters. No string from the URL reaches SQL or HTML.
- Tourdes and Tourdetail are sanitized with the S0 allowlist before `Html.Raw`.
- The `title` query value is ignored, as before.

## 6. Differences seen against the live site

- **The live database has newer content than the copy I migrated.** On tour-detail id 38, the live page lacks some sentences that my copy has (for example "Watch the stunning sunrise…"), and other text differs. `D:\WebServer\jeepangkor\App_Data\ASPNetDB.mdb` is therefore not the current production data.
- Some images and fonts fail to load on the live site, as found in S1.

## 7. Open issues and decisions

1. **404 for missing, bad or unknown ids** (legacy: empty page with 200, or a 500 error). I recommend 404, which is what I built. Say if you want the old empty page back.
2. **Before go-live, a fresh copy of the production `ASPNetDB.mdb` is needed** and the export and reconcile must be run again (point 6).
3. **`JeepAngkor.slnx` and a `Web.config` were overwritten/created at 23:03 your time**, apparently by opening the folder in Visual Studio as a "Web Site". The solution now points at a .NET Framework 4.8.1 website, so `dotnet build JeepAngkor.slnx` fails. I did not touch these files. I propose restoring the solution to the 6 projects and deleting that `Web.config`; open `JeepAngkor.slnx` with "Open a project or solution" afterwards, not "Open Web Site".
4. The tour-detail inline script and style now live in files, which keeps the later CSP free of `unsafe-inline`.

Next slice: S3 (contact form and booking, D3).
