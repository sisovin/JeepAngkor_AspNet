# Slice S0: foundation and data — report

State: **generated and compiled; unit and in-memory integration tests pass; MySQL load and reconciliation BLOCKED; not accepted.**
Date: 2026-12-14. Decisions D1–D8 approved by the owner on 2026-12-14.

## 1. Behavior covered in this slice

| # | Legacy behavior | Evidence | New location | Status |
|---|---|---|---|---|
| B1 | `<title>` = `Tbl_Title` 1; meta keywords/description = `Db_Keyword` 1 / `Db_Description` 1 | `MasterPage.master:11-12`; decompiled `MasterPage.Page_Init` | `SiteLayoutService.BuildAsync`, `_Layout.cshtml` head | Converted, tested (fake data) |
| B2 | Logo, favicon, `tel:` (spaces and `+` removed, `/` kept), `mailto:` from `Db_Header` 1 | `MasterPage.master:13,37-38,49` | `SiteLayoutService`, `_Layout.cshtml` | Converted, tested |
| B3 | Footer blocks from `Db_Home` 1 and `Copyright © {year} {Tbl_Title 2}, All Rights Reserved.` | `MasterPage.master:126-160` | `_Layout.cshtml` footer | Converted, tested |
| B4 | "Jeep package" menu: every `Db_Tour`, slug `LCase(title).Replace(" ","-")` + `.html` | `MasterPage.Display_tourmenu` | `LegacySlug.ForMenu`, `_Layout.cshtml` | Converted, tested |
| B5 | Desktop and mobile Amazing Slider lists from `Db_slideshow` | `MasterPage.Display_slideshow` | `_Layout.cshtml` | Converted, tested |
| B6 | Package slug `LCase.Replace(" ","-").Replace("&","-").Replace("--","")` | decompiled `booking`/`tour` | `LegacySlug.ForPackage` (used from S2) | Rule converted and tested |
| B15 | Errors showed stack traces | `web.config:20,33` | `/Error` page (standalone, no DB), `UseExceptionHandler`, status pages | Fixed (approved D-scope), tested for 404 |
| B16 | Broken AdSense/Analytics tags | `MasterPage.master:21,222` | removed from layout (D7) | Done, tested |
| B17 | Image base URL = production | `Tbl_Title` 3 | `Site:ImageBaseUrl` (D8); `/login` in Development | Done, tested |

VB semantics checked: `LCase(Nothing)` = `""` (null-safe slugs); the late-bound `LCase` ByRef copy-back in the decompiled code writes back the **unchanged** value (VB `LCase` takes `ByVal`), so titles are not lowercased in link text; `Conversions.ToString(Now.Year)` is culture-neutral.

## 2. Mapping

| Legacy | New |
|---|---|
| `MasterPage.master` + `App_Web_masterpage…dll` | `src/JeepAngkor.Web/Pages/Shared/_Layout.cshtml`, `src/JeepAngkor.Core/Layout/SiteLayout.cs` |
| inline `<script>` blocks of the master page | `wwwroot/js/site-legacy.js` (code unchanged) |
| `App_Code` `Db_Title/Db_Header/Db_Home/Db_Keyword/Db_Description/Db_slideshow/Db_Tour` + Access saved queries | `src/JeepAngkor.Data/MySqlSiteContentRepository.cs` (parameterized, async) |
| `App_Data/ASPNetDB.mdb` | `database/01_schema.sql`, `database/02_data.sql` via `tools/JeepAngkor.AccessExport` |
| `css/ js/ fonts/ images/ slider/ slidetour/ gallery_files/ login/images/` | `src/JeepAngkor.Web/wwwroot/…` (byte copies, Thumbs.db excluded) |
| `web.config` customErrors/debug | `Program.cs` exception handler, `Pages/Error.cshtml` |

## 3. Markup differences from the legacy master page (all visual-neutral)
1. `<form id="form1" runat="server">` → `<div id="form1">`. No CSS or JS references `form1`, `ctl00_` or `__doPostBack` (searched all css/js). Nested forms in S3 will now work.
2. Nav links: `our-family.aspx` → `/our-family` etc. (D2). The pages themselves arrive in S1/S2; until then those links return the 404 page.
3. Attribute quotes are `"` instead of `'`; text is HTML-encoded (the legacy code concatenated raw strings).
4. A stray `</b>` in the dropdown toggle and the missing `</li>` in the desktop slideshow were not reproduced (browsers already auto-correct both, same DOM).
5. CMS HTML blocks pass an allowlist sanitizer before `Html.Raw`. Checked against all 32 real `Db_Home` cells: **every tag count and all visible text identical**; the only removals are 3 `onclick` and 1 `onload` attributes inside the TripAdvisor widget (tracking handlers). YouTube/Google Maps iframes and TripAdvisor scripts are kept.

## 4. Configuration keys (no secret values)

| Key | Where | Purpose |
|---|---|---|
| `ConnectionStrings:JeepAngkor` | user-secrets (dev), env `ConnectionStrings__JeepAngkor` (prod) | MySQL connection. Not in any file. |
| `Site:ImageBaseUrl` | appsettings | Overrides `Tbl_Title` 3. `/login` in Development, empty (use DB) in production. |
| `Site:LayoutCacheDuration` | appsettings | Default 5 minutes. |
| `AllowedHosts` | appsettings | `jeepangkor.com;www.jeepangkor.com;localhost` |
| `JEEPANGKOR_MIGRATION_CS`, `JEEPANGKOR_TEST_CS` | environment only | MySQL for the reconcile tool / repository tests. |

## 5. Commands run and real results

| Check | Command | Result |
|---|---|---|
| Release build | `dotnet build JeepAngkor.slnx -c Release` | **PASS**: 0 warnings, 0 errors (warnings are errors in Release) |
| Unit tests | `dotnet test -c Release` | **PASS**: 26 passed, 0 failed |
| Integration tests (real pipeline, in-memory data) | same | **PASS**: 4 passed (layout structure, security headers incl. HSTS, 404 page, /health) |
| MySQL repository tests | same | **NOT RUN**: 2 skipped, `JEEPANGKOR_TEST_CS` not set |
| Access export | `dotnet run --project tools/JeepAngkor.AccessExport -c Release -- export …\ASPNetDB.mdb database` | **PASS**: 28 tables, row counts match the source (e.g. Db_Photo 70, Db_slideshow 20, Db_Tourlist 9); legacy `App_Data` unchanged (timestamp 06/24/2025) |
| Load into MySQL + cell-by-cell reconcile | `reconcile` mode | **BLOCKED**: no MySQL credentials yet |
| Sanitizer vs real CMS data | scratch script over all `Db_Home` cells | **PASS** (see §3.5) |
| Running site, screenshots 375–1920 px | — | **NOT RUN**: needs the MySQL database |

## 6. Security notes for this slice
- SQL injection: all values are `MySqlParameter`s; identifiers are constants. XSS: Razor encoding plus sanitizer for CMS HTML. Headers: nosniff, X-Frame-Options SAMEORIGIN, Referrer-Policy, Permissions-Policy, HSTS (365 days, non-localhost). CSP is deferred until S1–S3 have listed every widget host.
- **`database/02_data.sql` contains the plain-text SMTP password and the admin password hashes** copied from the legacy DB. It is in `.gitignore`; do not share it. Rotating the SMTP password is still recommended.
- `legacy-decompiled/` (ilspycmd output, reference only) is in `.gitignore`.

## 7. Open issues
1. **MySQL dev database** (blocks reconcile, repository tests, running the site): create a database and user, then run:
   - `mysql -u <admin> -p -e "CREATE DATABASE jeepangkor_dev CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci"`
   - `mysql -u <admin> -p jeepangkor_dev < database/01_schema.sql` and `… < database/02_data.sql`
   - `dotnet user-secrets set ConnectionStrings:JeepAngkor "<connection string>" --project src/JeepAngkor.Web`
2. Access returns rows of `Db_slideshow_SelectAll` / `Db_tour_SelectAll` without ORDER BY; I order by `ID`. To be confirmed against the live site in the S1 screenshot comparison.
3. `C:\Users\sisov\global.json` (SDK 9.0.302, not installed) still breaks `dotnet` outside folders with their own `global.json`.
