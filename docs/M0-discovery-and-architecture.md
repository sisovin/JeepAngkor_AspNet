# Jeep Angkor: M0 discovery and architecture proposal

Status: **generated, awaiting approval**. No application code has been written yet.
Date: 2026-12-14. Legacy source was read only; the Access database was read from a copy in a scratch folder.

## 1. What the legacy site really is

| Item | Verified finding | Evidence |
|---|---|---|
| Folder named in the request | `D:\WebServer\jeepangkor.com` is a **stripped copy**: same `.aspx`/`.master` markup, but `bin`, `App_Data`, `css`, `js`, `fonts`, `images`, `gallery_files` are **empty**. | Directory listing; file hashes of all 12 root files equal those in `D:\WebServer\jeepangkor` except `web.config` (connection path and error-page paths only). |
| Complete copy | `D:\WebServer\jeepangkor` has the compiled DLLs, the Access database, all CSS/JS/fonts/images, and the admin area. `D:\website_backup\jeepangkor` is an identical backup. | `bin\` 13 DLLs, `App_Data\ASPNetDB.mdb` (5,115,904 bytes), same size/date in the backup. |
| Technology | ASP.NET Web Forms, VB.NET, **precompiled** (`PrecompiledApp.config`). No `.vb` source exists anywhere; page logic lives only in `bin\App_Web_*.dll` and `App_Code.dll`. | `PrecompiledApp.config:1`, `Default.aspx:1` `inherits="_Default, App_Web_default.aspx.cdcab7d2"`. |
| Database | **Microsoft Access (Jet 4) `.mdb`, not MySQL.** 29 tables, 148 saved queries, called by name from `App_Code.dll` with parameters. | `web.config:17` (Jet OLEDB), DAO export of query definitions. |
| Admin | `login/` is a separate app: Forms auth, Access membership/role/profile providers (`SampleAccessProviders.dll`), obout Editor and TreeView, ~115 admin pages, many from another site template. | `login\web.config:56-89,109-115`. |
| Prior conversion | `D:\WebServer\jeepangkor-php` holds an earlier PHP conversion (zip + README + AUDIT). I treated it as reference only and re-verified every claim used below against the DLLs and the `.mdb`. | `jeepangkor-php\AUDIT.md`. |

**Recovery method.** I wrote a small read-only IL dumper (System.Reflection.Metadata, no downloads) that lists, per method, every string literal, called member and constant ID argument. Saved query SQL was exported through DAO from the copied `.mdb`. This is enough for the public site. For full-fidelity C# of the admin pages I recommend a real decompiler (see decision D6).

## 2. Inventory

### Public pages (all `Page_Init`, no postback handling)

| Legacy file | Methods (from DLL) | Data read |
|---|---|---|
| `MasterPage.master` | `Page_Init`, `Display_slideshow`, `Display_tourmenu` | `Tbl_Title` 1,2,3; `Db_Keyword` 1; `Db_Description` 1; `Db_Header` 1; `Db_Home` 1; `Db_slideshow` all; `Db_Tour` all |
| `Default.aspx` | `Page_Init`, `Display_tours` | `Tbl_Title` 2,3; `Db_Home` 1; `Db_Tour` all |
| `our-family.aspx` | `Page_Init` | `Tbl_Title` 2; `Db_Home` 1, 2 |
| `video.aspx` | `Page_Init` | `Tbl_Title` 2; `Db_Home` 3 |
| `photo-gallery.aspx` | `Page_Init` | `Tbl_Title` 2,3; `Db_Home` 1; `Db_Photo` all |
| `contact-us.aspx` | `Page_Init` | `Tbl_Title` 2; `Db_Home` 4 |
| `tour.aspx?id=` | `Page_Init`, `Display_Related` | `Db_Tour` one; `Db_Tourlist` by tour (random order); 3 random related; `Db_Home` 3 |
| `tour-detail.aspx?id=&tid=` | `Page_Init`, `Display_tourmenu` | `Db_Tour` one; `Db_Tourlist` one; 3 random related. Does **not** use the master page (duplicates header/footer). |
| `booking.aspx?id=&tid=` | `Page_Init`, `Display_tourmenu` | Same as tour-detail. Does **not** use the master page. |

### Database tables used by the public site
`Tbl_Title` (row 1 site title, 2 brand name "Jeep Angkor Siem Reap", 3 image base URL `https://jeepangkor.com/login`), `Db_Keyword`, `Db_Description`, `Db_Header`, `Db_Home`, `Db_slideshow` (20), `Db_Tour` (5 categories), `Db_Tourlist` (9 packages; one itinerary is 135,754 characters), `Db_Photo` (70). Other tables (`Db_Tours`, `Db_Review`, `Db_aboutteam`, `Db_HomeDesription`, `Db_Photosub`, `Db_google`, `Tbl_Page*`) are only touched by admin template pages.

### Assets (in `D:\WebServer\jeepangkor`)
Bootstrap 3, font-awesome, animate.css, `nav.css`, `custom.css`, jQuery, Amazing Slider (`slider/`, `slidetour/`), Visual LightBox (`gallery_files/`), jquery.datetimepicker, theme images; uploaded content images in `login/images/`.

## 3. Behavior table (public site)

| # | Trigger | Behavior | Evidence | Status |
|---|---|---|---|---|
| B1 | Any master-page request | `<title>`, meta keywords/description from `Tbl_Title`/`Db_Keyword`/`Db_Description` row 1 | `MasterPage.master:11-12`; `App_Web_masterpage…dll` `MasterPage::Page_Init` → `Db_Keyword.GetHomeOne(1)`, `Db_Description.GetHomeOne(1)` | Verified |
| B2 | Any page | Logo `<a href='.'><img src='{Title3}/images/{Header.DesTop}'>`, favicon from `DesTop1`, phone `tel:` link from `DesTop2` with spaces and `+` removed, mailto from `DesTop4` | `MasterPage.master:13,37-38,49`; `MasterPage::Page_Init` string literals | Verified |
| B3 | Any page | Footer: visitor widget `Db_Home.DesTop1`, social `DesBody1`, address `DesFooter`, award `DesFooter1`, copyright `"Copyright © {year} {Title2}, All Rights Reserved."` | `MasterPage.master:126,135,141,150,160`; `Page_Init` literals | Verified |
| B4 | Any page | "Jeep package" dropdown lists every `Db_Tour` row as link `tour.aspx?id={ID}&title={slug}.html` | `MasterPage.master:72`; `Display_tourmenu` | Verified |
| B5 | Any master page | Desktop and mobile slideshows from `Db_slideshow` (all rows, no ORDER BY) | `MasterPage.master:101,110`; `Display_slideshow`; query `Db_slideshow_SelectAll` | Verified |
| B6 | Slug rule | `LCase(Replace(Replace(Replace(title," ","-"),"&","-"),"--",""))`; note `"--"` is replaced by empty string, not by `-` | `booking::Page_Init` literals | Verified, keep exactly |
| B7 | `Default.aspx` | H1 "Welcome to {Title2}", body `Db_Home(1).DesBody`, sidebar `DesLeft`/`DesLeft1`, tour cards from `Db_Tour` | `Default.aspx:11,13,21,33,37`; `_Default::Page_Init`, `Display_tours` | Verified |
| B8 | `tour.aspx?id=N` | H1 category title, all packages of the category in **random order** each request, 3 random related packages from all categories | `tour.aspx:9,13,21`; queries `Db_Tourlist_SelectID`, `Db_Tourlist_SelectAll` (`TOP 3 … ORDER BY Rnd(...)`) | Verified |
| B9 | Package card | `col-md-4 col-sm-6 > t_box`, image, `From: {price}`, title link, `tourtitle: tourday`, description, "View Details" button to `tour-detail.aspx?id=&tid=&title=` | `booking::Page_Init` literals (same template in tour/detail) | Verified |
| B10 | `tour-detail.aspx` | Breadcrumb, 4 photos (`Tourstart`, `Tourend`, `Tourterm`, `Tourinexclude` columns hold image file names), code/days, price, itinerary HTML, booking buttons, related tours | `tour-detail.aspx:106-181`; `tour_detail::Page_Init` | Verified |
| B11 | `photo-gallery.aspx` | Grid of `Db_Photo` ordered by ID with Visual LightBox | `photo-gallery.aspx:14`; query `Db_Photo_SelectAll` | Verified |
| B12 | `video.aspx` | Body + two YouTube embeds from `Db_Home(3)` | `video.aspx:10,20,28` | Verified |
| B13 | `contact-us.aspx` POST | **Does nothing.** Inner `<form>` is nested in the master `<form runat=server>`; browsers ignore it; there is no server handler, no mail, no DB write | `contact-us.aspx:28,299`; `MasterPage.master:29`; no `Request.Form`/`SmtpClient` in any public DLL | Verified (legacy bug) |
| B14 | `booking.aspx` POST | **Does nothing.** The "form" is a `<div>`; hidden fields are hard-coded `Angkor Complex & Sunrise` / `$140.00` for every tour; reCAPTCHA `<div>` has no script | `booking.aspx:192,458,462-463` | Verified (legacy bug) |
| B15 | Bad/missing `id` | `Conversions.ToInteger(Request.QueryString("id"))`: non-numeric throws; with `customErrors Off` + `debug=true` visitors see a stack trace | `booking::Page_Init`; `web.config:20,33` | Verified (legacy bug) |
| B16 | Third-party scripts | AdSense URL typo `htps://`; Analytics and ShareThis loaded from relative `../www.google-analytics.com/…` and `../w.sharethis.com/…` (404); Universal Analytics retired | `MasterPage.master:21,222`; `booking.aspx:607` | Verified (broken in legacy) |
| B17 | Images | All content image URLs are absolute to `https://jeepangkor.com/login/images/…` from `Tbl_Title` row 3, so a local copy shows production images | `Tbl_Title` ID 3 value; `GetTitle(3)` calls | Verified |
| B18 | HTTP→HTTPS | IIS rewrite rule redirects with **303** | `web.config:97-102` | Verified |
| B19 | Admin login | Forms auth, Access membership, salted SHA-1 (`PasswordFormat=1`, 28-char hash, 24-char salt), min length 4, 5-minute session | `login\web.config:56-68`; `web.config:21`; `aspnet_Membership` | Verified |
| B20 | Admin pages behavior | ~115 pages; exact logic not yet recovered | `login\bin\App_Web_*.3773e48f.dll` | **BLOCKED** on D6 |

## 4. Security and legacy-bug findings (report only, nothing changed)

1. `customErrors mode="Off"` and `compilation debug="true"` in production (`web.config:20,33`): stack traces shown to visitors.
2. **`Db_EmailAddress.PasswordPort` stores an SMTP password in plain text** (16 characters; value not displayed). Recommend rotating that mail password now, independent of the migration.
3. Admin passwords: salted SHA-1, minimum 4 characters, no lockout.
4. All HTML built by string concatenation without encoding (e.g. `"' alt='" & title & "'"`): XSS / broken markup if a title contains a quote.
5. Old site copy and older database reachable under the web root (`bin\Debug\Publish\App_Data\ASPNetDB.mdb`), plus `web.config-`, `index.html-`.
6. Contact and booking forms silently drop every enquiry (B13, B14). Customers may believe they booked.
7. Role cookie `cookieRequireSSL="false"`, anonymous identification cookie with `cookieProtection="None"` (`login\web.config:55,71`).
8. Uploads (admin) keep client file names inside the web root (to be confirmed in S5/S6 after decompiling).

## 5. Proposed architecture (M0)

```
D:\project-dev
  global.json                     pins SDK 10.0.400 (see note)
  JeepAngkor.slnx
  src/JeepAngkor.Web              Razor Pages, net10.0, C# 14
     Pages/                        public pages (one PageModel each)
     Areas/Admin/Pages/            admin, [Authorize] by folder convention
     Pages/Shared/_Layout.cshtml   from MasterPage.master
     Pages/Shared/_TourLayout.cshtml  from tour-detail/booking header+footer
     wwwroot/                     original css, js, fonts, images, slider, slidetour, gallery_files (unchanged)
  src/JeepAngkor.Core             services, DTOs, repository interfaces, slug rule, HTML sanitizer policy
  src/JeepAngkor.Data             MySqlConnector (async) repositories, parameterized SQL only
  tools/JeepAngkor.AccessExport   one-time Access → MySQL export + cell-by-cell reconciliation (Windows, ODBC)
  tests/JeepAngkor.UnitTests      xUnit: slug, rendering of cards, VB semantics
  tests/JeepAngkor.IntegrationTests  repositories against a local MySQL test database; WebApplicationFactory page tests
  docs/                           this file, per-slice reports
```

- **Rendering:** Razor reproduces the exact legacy HTML and CSS classes. CMS HTML blocks (`Db_Home`, `Tourdes`, `Tourdetail`, embeds) are admin-authored HTML; they are output with `Html.Raw` only after an allowlist sanitizer (HtmlSanitizer package, iframes limited to YouTube/TripAdvisor/Facebook/Google Maps). Plain fields (titles, prices) are encoded.
- **Data:** MySQL `utf8mb4`, legacy table and column names kept so data stays recognizable; `MEDIUMTEXT` for memo fields. Random ordering moves to `ORDER BY RAND()`.
- **Caching:** site-wide settings (title, header, footer, menu) in `IMemoryCache`, invalidated on admin save.
- **Security baseline:** HTTPS + HSTS, antiforgery everywhere (Razor Pages default; `AutoValidateAntiforgeryToken` for any controller), security headers, generic error page, structured logging, no secrets in files (user-secrets / environment variables).
- **No new heavy dependencies:** MySqlConnector, HtmlSanitizer, xUnit. No EF Core (the schema is small and legacy-named; plain parameterized SQL is simpler to verify).

**Environment note:** `C:\Users\sisov\global.json` pins SDK `9.0.302`, which is not installed, so `dotnet` fails in any folder under your profile without its own `global.json`. I did not change it. The project gets its own `global.json` pinning `10.0.400`.

## 6. Slice plan (stop for approval after each)

| Slice | Scope | Needs |
|---|---|---|
| S0 Foundation + data | Solution skeleton, layouts, static assets, settings service, Access → MySQL export with reconciliation report, health check, CI-style build/test script | D1, D2, MySQL dev database |
| S1 Content pages | Home, Our Family, Video, Photo Gallery | S0 |
| S2 Tours | Category (`tour`), package detail (`tour-detail`), related tours, slug rule | S0 |
| S3 Contact + Booking | Depends on D3 | S2 |
| S4 Admin auth | Login, logout, lockout, legacy SHA-1 verify then rehash | D4, D6 |
| S5 Admin content | Header/logo/favicon, home blocks, SEO, slideshow, gallery, tours, packages, safe uploads | D5, D6 |
| S6 Hardening + parity | 301 redirects, error pages, headers, screenshot comparison at 375/768/1024/1440/1920, deployment notes | — |

## 7. Decisions needed

| # | Decision | My recommendation |
|---|---|---|
| D1 | Authoritative source | Use `D:\WebServer\jeepangkor` (complete copy) as read-only source; `jeepangkor.com` is missing DLLs, DB and assets. |
| D2 | URLs | Clean URLs (`/tour?id=…`) with 301 redirects from every `.aspx` GET URL, preserving query values. Alternative: keep `.aspx` paths as Razor routes (no redirects). |
| D3 | Contact and booking forms | Legacy does nothing. Recommend: make them work (validate, store in new `enquiries` table, optional e-mail, real tour name/price from the database). This is a behavior change and a schema addition. |
| D4 | Admin passwords | Keep the 4 accounts; verify the legacy salted SHA-1 once, then rehash with ASP.NET Core `PasswordHasher` (PBKDF2); new minimum 10 characters; lockout after 5 failures. Requires a new `admin_users` table. |
| D5 | Admin scope | Rebuild only what jeepangkor.com's admin menu actually edits; drop the unused template pages (about, attraction, services, review, private, charity…). The obout WYSIWYG editor is .NET Framework only: replace with an HTML textarea plus sanitized preview (or a JS editor, your choice). |
| D6 | Decompiler | Allow installing `ilspycmd` (NuGet, ICSharpCode, ~10 MB, as a local tool; installed in S0 via `dotnet-tools.json` in `D:\project-dev\JeepAngkor`) to decompile the admin DLLs for exact behavior. Without it, admin slices stay BLOCKED or rely on the heuristic dump. |
| D7 | Broken third-party scripts | Remove the 404 Analytics/ShareThis tags and the `htps://` AdSense typo; optionally add GA4/AdSense IDs as configuration. |
| D8 | Image base URL | Keep data unchanged; add config `Site:ImageBaseUrl` that overrides `Tbl_Title` row 3 so dev and new hosts serve local images. |

## 8. Checks run

| Check | Result |
|---|---|
| Legacy inventory, file hashes, config read (secrets masked) | PASS |
| Access schema and saved query export from a copy | PASS |
| IL dump of 11 public DLLs | PASS (heuristic; constant arguments recovered for `GetTitle`/`GetHomeOne`) |
| Local MySQL reachable | BLOCKED: MySQL 9.1 service is running, `root` without password is refused. I need a dev database and user (you set the password; I will read it from user-secrets). |
| dotnet build / test | NOT RUN (no code yet) |

State: **generated** (discovery only). Not compiled, not tested, not accepted.
