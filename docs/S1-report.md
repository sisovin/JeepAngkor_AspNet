# Slice S1: content pages (Home, Our Family, Video, Photo Gallery)

State: **generated, compiled, tested. Waiting for acceptance.**

## 1. Behavior table

| Trigger | Behavior | Evidence | Status |
|---|---|---|---|
| GET `/` (Default.aspx) | Title stays Tbl_Title 1 (page sets none). H1 "Welcome to {Title2}". Body = Db_Home 1 DesBody, TripAdvisor box = DesLeft, side box = DesLeft1 | `legacy-decompiled/public/App_Web_default.aspx.*.decompiled.cs` Page_Init | Converted |
| GET `/` tour cards | One card per Db_Tour row (key order). Link `tour?id={ID}&title={lcase, spaces→-}.html`, image `{Title3}/images/{tourshow}`, "From {tourdes}", H3 = UCase(title) | same file, `Display_tours` (lines ~250–295) | Converted |
| GET `/our-family` | Title "Our Family - {Title2}". Body = Db_Home 2 DesBody, TripAdvisor = Db_Home **1** DesLeft, side = Db_Home 2 DesLeft | `App_Web_our-family.aspx.*` Page_Init | Converted |
| GET `/video` | Title "Video - {Title2}". Intro = Db_Home 3 DesLeft, left video = DesBody, right video = DesBody1 | `App_Web_video.aspx.*` Page_Init | Converted |
| GET `/photo-gallery` | Title "Photo Gallery - {Title2}". Every Db_Photo ORDER BY ID; link and img = `{Title3}/images/{fileimage}`; title/alt = brand name (Db_Photo.Title is not used) | `App_Web_photo-gallery.aspx.*` Page_Init | Converted |
| CMS HTML in all four pages | Legacy wrote raw HTML. Now HTML-sanitized with the S0 allowlist (YouTube/Google Maps/TripAdvisor iframes and scripts kept) | `src/JeepAngkor.Core/Html/CmsHtml.cs` | Converted |
| GET old `*.aspx` URLs | 301 to clean URL, query kept, case-insensitive; POST not redirected | D2 | New (approved) |

## 2. Mapping

| Legacy | New |
|---|---|
| Default.aspx + `_Default.Display_tours` | `Pages/Index.cshtml`, `Index.cshtml.cs` |
| our-family.aspx | `Pages/OurFamily.cshtml` |
| video.aspx | `Pages/Video.cshtml` |
| photo-gallery.aspx | `Pages/PhotoGallery.cshtml` |
| Page_Init code of the four pages | `JeepAngkor.Core/Content/ContentPages.cs` (`ContentPageService`) |
| Db_Photo_SelectAll | `MySqlSiteContentRepository.GetPhotosAsync` |
| (none) | `Pages/ContentPageModels.cs`, `Infrastructure/LegacyRedirects.cs` |

No SQL or business logic is in the pages or PageModels.

## 3. Redirects (D2)

`/Default.aspx`, `/index.aspx` → `/`; `/our-family.aspx`, `/video.aspx`, `/photo-gallery.aspx`, `/contact-us.aspx`, `/tour.aspx`, `/tour-detail.aspx`, `/booking.aspx` → same name without `.aspx`. GET/HEAD only, query string unchanged. `/tour`, `/tour-detail`, `/contact-us`, `/booking` give 404 until S2/S3.

Config: no new keys.

## 4. Changes to S0 files

- `_Layout.cshtml`: legacy scripts now use plain `/…` paths instead of `~/…`. The fingerprinted file names broke `initslider-*.js`, which finds its own folder by matching its exact file name (the slider bullets 404'd).
- `Program.cs`: registers `ContentPageService` and `LegacyRedirectMiddleware`.

## 5. Tests and results (run 2026-12-14)

| Check | Result | Evidence |
|---|---|---|
| `dotnet build JeepAngkor.slnx -c Release` | PASS | 0 warnings, 0 errors |
| Unit tests | PASS | 30 passed (4 new: row/column mapping per page) |
| Integration tests, with MySQL | PASS | 15 passed, 0 skipped (new: page markup, 6 redirect cases, POST not redirected) |
| Load `01_schema.sql` + `02_data.sql` into MySQL | PASS | 28 tables; Db_Photo 70 rows |
| Reconcile Access vs MySQL | PASS | `Tables: 28, rows: 333, cells: 2172, differences: 0` |
| Site running against MySQL | PASS | `/`, `/our-family`, `/video`, `/photo-gallery`, `/health` = 200; `/Default.aspx` = 301 |
| Visual comparison with live site | PARTIALLY VERIFIED | Compared in the browser at 1440 px (home, our-family, video) and 375 px (gallery): same structure, slider, columns and footer. Not done at 768/1024/1920, and no screenshot files saved (Playwright is not installed; installing it needs a download) |

MySQL used for these checks was a **throwaway server** I started on 127.0.0.1:3317 with a data folder in my scratch area, with a test-only user. Your Laragon MySQL was not touched, and no user secret was set.

## 6. Differences seen against the live site

- Live site: Font Awesome icons show as boxes, the Lato font does not load, only 2 of 6 social icons show, and the gallery images were still not loaded after 3 s. The new site loads all of them. These look like missing or slow files on the live server, not a change I made.
- The Google Maps iframe is identical in both; on localhost it showed only "Open in Maps" while loading.
- Slider pictures differ between screenshots because the slider rotates.

## 7. Open issues and decisions

1. Db_Photo.Title is stored but the legacy gallery ignores it (uses the brand name). I kept that. Say if you want the photo's own title instead.
2. Legacy typo "package_toour" in an HTML comment is kept, as harmless markup.
3. Remaining BLOCKED for your own dev DB: create `jeepangkor_dev` on your MySQL and set `ConnectionStrings:JeepAngkor` with `dotnet user-secrets` in `D:\project-dev\JeepAngkor\src\JeepAngkor.Web`.
4. Full screenshot set (5 widths × 4 pages × 2 sites) planned for S6. Do you approve installing Playwright (npm, ~10 MB package; browsers already cached) for it?

Next slice: S2 (tour, tour-detail, related tours).
