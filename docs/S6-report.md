# Slice S6: hardening and deployment readiness

State: **generated, compiled, tested. Waiting for your approval.** Nothing was deployed.

## 1. What changed

| Area | Before | Now | Evidence |
|---|---|---|---|
| Content Security Policy | none | Sent on every response. Scripts only from this site and the TripAdvisor widget hosts (`www.jscache.com`, `www.tripadvisor.com`, `static.tacdn.com`). No inline scripts or handlers. Frames only from YouTube, Google, Facebook and TripAdvisor (the same list the HTML sanitizer allows). `object-src 'none'`, `base-uri 'self'`, `form-action 'self'`, `frame-ancestors 'self'` | `Infrastructure/Infrastructure.cs` |
| Booking page | — | Same policy plus `'unsafe-eval'`: the legacy date picker (`jquery.datetimepicker.js`) builds its formatters with `eval()` | browser check |
| CSP switch | — | `Security:CspMode` = `Enforce` (default), `ReportOnly` or `Off` | test |
| Admin Back buttons | inline `onclick` (blocked by CSP) | `data-href` plus `/admin/admin.js`. Same look. | 18 buttons |
| Gallery stylesheet | imported a Google font over plain `http://` | `https://` (an http import would be blocked on the https site) | `wwwroot/gallery_files/vlb_files1/visuallightbox.css` line 1 |
| Reverse proxy | not handled | `UseForwardedHeaders`. Only loopback plus `ForwardedHeaders:KnownProxies` / `KnownNetworks` are trusted. Needed for the S3 rate limit and https detection behind nginx. | `Program.cs` |
| Server header | `Server: Kestrel` | removed | `Program.cs` |
| Sign-in and form keys | default location (can be lost on restart) | `DataProtection:KeysPath` keeps them in a fixed folder, app name `JeepAngkor` | production run created the key file |
| Tests touching MySQL | could run at the same time and miscount rows | run one after another (`[Collection("MySql")]`) | 3 runs in a row all passed |

Unchanged from earlier slices and re-checked: HSTS (one year, production only), https redirect, generic error page with no stack traces, `/health`, `no-store` and `noindex` on admin pages, rate limit on form posts.

## 2. Known effect of the CSP

The TripAdvisor widget writes its own `onclick` tracking into its links. The CSP blocks that tracking, which shows up as console errors. The links still open TripAdvisor. Allowing it would mean `'unsafe-inline'` for scripts on every page, which removes most of the protection against injected script. **Recommendation: keep it blocked.** If you want the tracking back, use `ReportOnly` mode, not `'unsafe-inline'`.

## 3. Tests and results

| Check | Result |
|---|---|
| `dotnet build JeepAngkor.slnx -c Release` | PASS, 0 warnings, 0 errors |
| Unit tests | PASS, 99 passed |
| Integration tests with throwaway MySQL | PASS, 121 passed, 0 skipped. New: CSP and headers on public, admin and 404 pages; only `/booking` allows eval; no inline scripts or handlers in rendered pages or in any `.cshtml`; ReportOnly mode |
| Integration tests without MySQL | PASS, 114 passed, 7 skipped (the MySQL tests) |
| Reconcile Access vs MySQL after the tests | PASS, 0 differences, admin_users still 4 rows |
| CSP in the browser on home, tour, tour detail, booking, contact, video, our family, photo gallery | PASS. Embeds per page match the policy. The only remaining console error is TripAdvisor tracking (section 2). |
| `dotnet publish` and run in Production mode | PASS: home 200, `/health` 200 "Healthy", unknown page 404, key file written to `DataProtection:KeysPath` |
| Screenshots vs live site, home page, at 375, 768, 1024, 1440, 1920 px | PASS by eye: same layout, menu, slider, header and text at every width. Only the slider frame and the video poster differ (timing). Other pages were NOT compared. |
| Forwarded headers behind a real proxy | NOT RUN (no proxy here) |
| Deployment to a server | NOT RUN (needs your approval) |

## 4. Deployment notes

See `docs/deployment.md`. It covers database order, web user rights (SELECT, INSERT, UPDATE, DELETE only), every config key, folder permissions, IIS and Linux setup, post-deploy checks and rollback.

## 5. Old SHA-1 password hashes (plan approved 2026-12-14, not run)

An account's SHA-1 hash and salt are already replaced by PBKDF2 the first time it signs in. Hashes remain only for accounts that never sign in.

My proposal: 30 days after go-live, disable any account still on `legacy_sha1` (`is_approved = 0`) and give it a new password through the account page or SQL. This deletes no data, and it can be undone by setting `is_approved = 1`. I need your approval before running it, and it ties into the open account decisions below.

## 6. Open decisions

1. Approve S6.
2. The three S4 questions are still open, and account management waits on them:
   - Should account 49 stay active or be disabled?
   - Which account-management option: (a) rebuild the old pages, (b) one simple add/remove page (recommended), or (c) SQL only?
   - Keep or drop "Remember Me" and "Forget Password"?
3. The SHA-1 proposal in section 5.
4. Deployment target (IIS like today, or Linux) and the newest live `ASPNetDB.mdb` for the final data load.
5. Production SMTP settings for the enquiry e-mails.
