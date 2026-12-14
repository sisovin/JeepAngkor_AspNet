# Jeep Angkor: deployment notes (S6)

These notes prepare a deployment. Nothing here has been deployed. Every production step needs your approval first.

## 1. What you deploy

- Build: `dotnet publish src/JeepAngkor.Web -c Release -o <folder>`. The output holds `JeepAngkor.Web.dll`, `web.config` (for IIS), `appsettings.json` and `wwwroot`.
- The server needs the **ASP.NET Core 10 Runtime** (on IIS: the **Hosting Bundle**).
- Database: MySQL 8 or later. Charset utf8mb4 (Khmer text).
- Do not copy `appsettings.Development.json` with real values, `database/02_data.sql` or any secret into the web folder.

## 2. Database, first time

Run the scripts in this order as a MySQL admin account:

1. `database/01_schema.sql`: the legacy tables.
2. `database/02_data.sql`: the data exported from Access. It contains the SMTP password and the admin password hashes. Run it from a safe place, never from the web folder, and delete the copy afterwards.
3. `database/03_enquiries.sql`: the enquiry table (S3).
4. `database/04_admin_users.sql`: the admin accounts (S4). It can be run twice safely.

Then check it with the reconcile tool against the newest `ASPNetDB.mdb` from the live server. The expected result is `differences: 0`:

```
dotnet run --project tools/JeepAngkor.AccessExport -c Release -- reconcile <path to ASPNetDB.mdb>
```

The newest .mdb from the live server is still needed. The copy I tested with may be older than the live data.

### Web user rights

Create one MySQL user for the site, with no admin rights:

```sql
CREATE USER 'jeepangkor_web'@'<web server host>' IDENTIFIED BY '<strong password>';
GRANT SELECT, INSERT, UPDATE, DELETE ON jeepangkor.* TO 'jeepangkor_web'@'<web server host>';
```

The site does not need CREATE, ALTER, DROP or GRANT.

## 3. Configuration

Set secrets as environment variables, or in the IIS application pool / `web.config` `<environmentVariables>`. Never put them in `appsettings.json`. A double underscore stands for `:` in variable names.

**`.env` file (simplest on IIS).** Copy `src/JeepAngkor.Web/.env.example` to `.env` in the published folder, next to `JeepAngkor.Web.dll`, and fill it in. Example:

```
ASPNETCORE_ENVIRONMENT=Production
DB_HOST=127.0.0.1
DB_PORT=3306
DB_NAME=jeepangkor
DB_USER=jeepangkor_web
DB_PASSWORD=...
DataProtection__KeysPath=C:\JeepAngkor\keys
```

- `DB_*` values build the MySQL connection string when `ConnectionStrings__JeepAngkor` is not set. Any other key in the table below can also go in `.env`.
- Real environment variables (app pool, `web.config`) win over `.env`.
- `.env` is not copied by `dotnet publish` and is never served to visitors (only `wwwroot` is). Give the file read access to the app pool identity and administrators only. Do not commit it or send it by chat or e-mail.

| Key | Required | Meaning |
|---|---|---|
| `ConnectionStrings__JeepAngkor` | yes (secret) | `Server=...;Database=jeepangkor;User ID=jeepangkor_web;Password=...` |
| `ASPNETCORE_ENVIRONMENT` | yes | `Production` |
| `Site__ImageBaseUrl` | yes | Where images are served from. Empty = `/login` paths on this site (D8). |
| `Enquiries__Smtp__Host`, `__Port`, `__UseSsl`, `__User`, `__Password` (secret), `__From`, `__To` | no | Optional override. Normally the SMTP settings are entered on the admin page **Settings > E-mail server (SMTP)** (stored in `Db_EmailAddress`, password encrypted with the Data Protection keys). If `Enquiries__Smtp__Host` is set, these values are used instead of the page. |
| `Enquiries__PostsPer10Minutes` | no (5) | Form posts allowed per visitor IP per 10 minutes |
| `Admin__MaxFailedAttempts`, `Admin__LockoutMinutes`, `Admin__MinPasswordLength` | no (5, 15, 10) | Admin sign-in rules (D4) |
| `Admin__RememberMeDays`, `Admin__ResetLinkMinutes` | no (14, 60) | How long "Remember Me" keeps a sign-in, and how long a "Forget Password" link works |
| `Uploads__ImagesPath` | recommended | Folder for admin image uploads. Empty = `wwwroot/login/images`. Use a folder outside the deploy folder so a redeploy does not delete uploads. |
| `Uploads__MaxImageBytes` | no (5 MB) | Upload size limit |
| `DataProtection__KeysPath` | recommended | Folder for the keys that protect the admin sign-in cookie and the form tokens. Without it, a restart can sign admins out and break open forms. |
| `Security__CspMode` | no (`Enforce`) | `Enforce`, `ReportOnly` (browsers only log violations) or `Off` |
| `ForwardedHeaders__KnownProxies__0`, `ForwardedHeaders__KnownNetworks__0` | only behind nginx / a load balancer not on the same machine | The proxy IPs or CIDR ranges to trust for the client IP and https. Not needed on IIS. |

`AllowedHosts` in `appsettings.json` is `jeepangkor.com;www.jeepangkor.com;localhost`. Add any other host name the site answers to.

## 4. Folders and permissions

| Folder | App pool / service user needs | Notes |
|---|---|---|
| Deploy folder | read | |
| `Uploads:ImagesPath` | read + write | Only images are written here, under generated names. Do not allow script execution in it. On IIS, if this folder is inside the site, remove the handler mappings for it, or keep it outside the site. |
| `DataProtection:KeysPath` | read + write | Keep it private. Back it up with the server. |
| Existing images | read | Copy the legacy `login/images` folder (about 216 files) into the uploads folder, so old and new images are in one place. |

## 5. IIS (Windows, like the legacy site; confirmed as the live server 2026-12-14)

1. Install the ASP.NET Core 10 Hosting Bundle, then restart IIS.
2. Create an application pool with **No Managed Code** and an integrated pipeline.
3. Point the site at the publish folder. The generated `web.config` uses the ASP.NET Core Module.
4. Set the configuration from section 3 (environment variables for the pool, or `<environmentVariables>` in `web.config`).
5. Bind https with a valid certificate for `jeepangkor.com` and `www.jeepangkor.com`. The site redirects http to https and sends HSTS (one year).
6. The legacy `/login` application must not stay mapped as a separate IIS application, or it will catch `/login/...` before the new site can redirect it.

## 6. Linux (alternative)

Run `dotnet JeepAngkor.Web.dll` as a systemd service behind nginx. nginx terminates https and passes `X-Forwarded-For` and `X-Forwarded-Proto`. On the same machine nothing extra is needed. On another machine, set `ForwardedHeaders__KnownProxies__0`. Set the request body limit in nginx to at least 8 MB (`client_max_body_size 8m;`).

## 7. After deployment, check

- "Forget Password" sends an e-mail to a real admin address, and its link opens on the public host name (`AllowedHosts` must list only the site's own names, as in `appsettings.json`). `DataProtection:KeysPath` must be set, or reset links and "Remember Me" sign-ins stop working after every restart.

- `https://jeepangkor.com/health` returns `Healthy`.
- The home page, a tour page, contact and booking pages load, and the browser console shows no CSP errors apart from TripAdvisor click tracking.
- Old URLs answer with 301: `/Default.aspx`, `/tour.aspx?id=58`, `/login/`, `/login/Administrator/Home_Body.aspx`.
- Admin sign-in works with a real account. After its first sign-in, the account's hash is upgraded from SHA-1 to PBKDF2.
- Send one test enquiry and confirm the e-mail arrives.

To start more cautiously, deploy with `Security__CspMode=ReportOnly` for a few days, then switch to `Enforce`.

## 8. Rollback

Keep the legacy site and its Access database untouched until the new site is accepted. To roll back, point IIS back at the legacy folder. Enquiries and admin edits made on the new site in the meantime exist only in MySQL.
