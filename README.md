# Jeep Angkor (ASP.NET Core)

The Jeep Angkor Siem Reap tour website, migrated from the legacy ASP.NET Web Forms (VB.NET) site with an Access
database to **ASP.NET Core 10 Razor Pages**, **C# 14** and **MySQL**. The public pages keep the legacy look,
URLs redirect permanently from the old `.aspx` addresses, and the admin area has been rebuilt.

## Features

- **Public site:** home, tours and tour details, booking and contact forms (stored in MySQL and e-mailed), video,
  photo gallery and "Our family". The legacy pages, CSS and images are kept.
- **Admin dashboard (`/admin`):**
  - page text blocks with a cleaned HTML preview
  - slideshow, photos, tour menus and packages, with image uploads
  - SEO and main contact settings
  - e-mail server (SMTP) settings with a test button
  - admin accounts
- **Security:**
  - PBKDF2 passwords: legacy SHA-1 hashes are upgraded at first sign-in.
  - Sign-in: lockout after 5 failures, "Remember Me", and "Forget Password" with signed one-time links.
  - Requests: antiforgery tokens on every form, a rate limit on public posts, and a strict Content Security Policy.
  - Content: HTML from the CMS is sanitized, and uploads are checked by type, content and size.
- **Old URLs:** they return 301 redirects to the new clean URLs.

## Solution layout

| Path | What it is |
|---|---|
| `src/JeepAngkor.Web` | Razor Pages site, admin pages, middleware, `Program.cs` |
| `src/JeepAngkor.Core` | Business rules and services (no SQL, no web code) |
| `src/JeepAngkor.Data` | MySQL repositories (MySqlConnector, async, parameterized SQL) |
| `tools/JeepAngkor.AccessExport` | One-time export of the legacy Access database, and a reconcile check |
| `tests/JeepAngkor.UnitTests` | Unit tests for the business rules |
| `tests/JeepAngkor.IntegrationTests` | Tests that run the full site in memory, plus MySQL tests |
| `database/` | MySQL scripts, run in order: `01_schema.sql`, `02_data.sql` (generated, not in git), `03_enquiries.sql`, `04_admin_users.sql` |
| `docs/` | Discovery notes, a report for each slice, and the deployment notes |

## Requirements

- .NET SDK 10.0.400 or later (see `global.json`)
- MySQL 8 or later, with utf8mb4 (for Khmer text)

## Run locally

1. Create the database, then run the scripts in `database/` in order. `02_data.sql` is created by the export tool
   from the legacy `ASPNetDB.mdb` (Windows only, needs the Access ODBC driver). It contains real data and is never committed:

   ```
   dotnet run --project tools/JeepAngkor.AccessExport -c Release -- export <path-to-ASPNetDB.mdb> database
   ```

2. Copy `src/JeepAngkor.Web/.env.example` to `src/JeepAngkor.Web/.env` and fill in the database settings:

   ```
   ASPNETCORE_ENVIRONMENT=Development
   DB_HOST=127.0.0.1
   DB_PORT=3306
   DB_NAME=jeepangkor
   DB_USER=jeepangkor_web
   DB_PASSWORD=...
   ```

   Real environment variables and `dotnet user-secrets` (`ConnectionStrings:JeepAngkor`) also work, and take priority over `.env`.

3. Start the site:

   ```
   dotnet run --project src/JeepAngkor.Web --launch-profile https
   ```

   Open https://localhost:7015, and https://localhost:7015/admin for the admin area.

## Tests

```
dotnet build JeepAngkor.slnx -c Release
dotnet test JeepAngkor.slnx -c Release
```

The MySQL tests run only when `JEEPANGKOR_TEST_CS` points to a test database. Without it they are skipped.

## Deployment

See [`docs/deployment.md`](docs/deployment.md). It covers IIS with the ASP.NET Core Hosting Bundle, the database user
rights, every configuration key, the `.env` file, folder permissions, the checks to run after deployment, and rollback.

## Secrets

The following are kept out of this repository:

- **Never committed:** `.env` and `database/02_data.sql`. The SQL export contains the legacy membership hashes and the SMTP password.
- **Not shared:** the decompiled legacy code (`legacy-decompiled/`) and user-secrets.
- **Where secrets go instead:** `.env`, user-secrets, or environment variables on the server.
- **SMTP password:** entered on the admin SMTP page and stored encrypted with the Data Protection keys.
