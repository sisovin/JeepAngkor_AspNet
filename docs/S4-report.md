# Slice S4: admin login (D4)

State: **generated, compiled, tested. Waiting for acceptance.**

## 1. Behavior table

| Trigger | Legacy behavior | Evidence | New |
|---|---|---|---|
| GET `/login/Default.aspx` | Bootstrap 3 login box "Administator Login", fields E-mail / Password, "Remember Me", "Forget Password", footer "Powered by {Tbl_Title 2} All rights reserved." | `login/Default.aspx`; `App_Web_default.aspx.cdcab7d2` `Page_Init` | `/admin/login`, same markup and CSS |
| Submit login | `Membership.ValidateUser`, then a session cookie (not persistent) and redirect to `Administrator/Default.aspx`. ReturnUrl ignored | `Login1_Authenticate` | Same: session cookie, always to `/admin`, ReturnUrl ignored (no open redirect) |
| Password check | Access provider: trims user name and password; name max 255, password max 128; Base64(SHA1(salt ‖ UTF-16LE password)); the account must be approved | `SampleAccessProviders` `ValidateParameter`, `EncodePassword`, `CheckPassword` | Same check once, then the password is rehashed with ASP.NET Core `PasswordHasher` (PBKDF2) |
| Wrong password | "Your login attempt was not successful. Please try again." No limit on attempts | asp:Login default text; no lockout columns in `aspnet_Membership` | Same text. **New (D4):** 5 wrong passwords lock the account for 15 minutes; 5 login posts per IP per 10 minutes |
| User name comparison | Ignores case (Access) | `GetUserID` | Ignores case (`utf8mb4_unicode_ci`) |
| `/login/Administrator/*` | Any signed-in account, whatever its role | `web.config` `<location path="Administrator"><deny users="?"/>` | `/admin/*` needs a signed-in account (Razor Pages folder policy) |
| Admin page shell | Sign Out link, "Hi. {Tbl_Title 2}. ", title = Tbl_Title 1, left menu | `Administrator/MasterPage.master`, `Display_Title` | Same shell (`_AdminLayout`). Menu items for S5 pages are shown but not links yet |
| Sign Out | `asp:LoginStatus` postback | master page | POST with antiforgery token; a GET does not sign out |
| Change password | Fields Password / New Password / Confirm, legacy messages, "Your password has been changed!" **Only the Customer role could open it**: A1Angkor and User were redirected away | `MemberShip_ChangePassword.aspx`; `Page_Init` | Same page and messages, open to every signed-in account; new password at least 10 characters (D4); other sessions of that account end |
| Account lists, new user, delete user | Role-dependent pages (`Display_MemberShip`, `Display_AdminMembership`, `MemberShip*_New`) | decompiled | **Not in S4** (see decision 2) |

## 2. Accounts found (names and hashes not shown)

| Legacy id | Role | Approved | Last login (legacy) |
|---|---|---|---|
| 38 | A1Angkor | yes | 2025-03-23 |
| 49 | User (2-character name) | yes | 2013-09-19 |
| 51 | A1Angkor | yes | 2024-12-06 |
| 53 | Customer | yes | 2025-02-03 |

All 4 use the hashed format and were imported. The import copies hashes unchanged (checked: 4 of 4 equal).

## 3. Mapping

| Legacy | New |
|---|---|
| login/Default.aspx | `Pages/Admin/Login.cshtml`, `LoginModel` (`Pages/Admin/AdminPageModels.cs`); inline style → `wwwroot/admin/login.css` |
| Administrator/MasterPage.master | `Pages/Shared/_AdminLayout.cshtml`; `StyleSheet.css`, `bg/bg-menu-l.jpg`, `css/bootstrap.min.css` → `wwwroot/admin/` |
| Administrator/Default.aspx | `Pages/Admin/Index.cshtml` (`/admin`) |
| MemberShip_ChangePassword.aspx | `Pages/Admin/ChangePassword.cshtml` (`/admin/change-password`) |
| LoginStatus Sign Out | `Pages/Admin/Logout.cshtml` (POST `/admin/logout`) |
| SampleAccessProviders (membership) | `Core/Admin/AdminAuth.cs` (`AdminAuthService`, `LegacyPasswordHash`), `Data/MySqlAdminUserRepository.cs` |
| Forms authentication | `Web/Infrastructure/AdminAuthentication.cs` (cookie scheme "Admin", policy "Admin") |
| (new) | `database/04_admin_users.sql` |

## 4. Schema addition (approved under D4)

`database/04_admin_users.sql` creates `admin_users` and copies the 4 legacy accounts into it. It only reads the `aspnet_*` tables and can be run more than once (already-imported accounts are skipped). The web user needs `SELECT, UPDATE` on `admin_users`. Each account keeps its legacy SHA-1 hash until its first successful sign-in, when it is replaced by a PBKDF2 hash.

## 5. Redirects and configuration

301 for GET/HEAD only (case ignored): `/login`, `/login/`, `/login/Default.aspx` → `/admin/login`; `/login/Administrator`, `/login/Administrator/`, `/login/Administrator/Default.aspx` → `/admin`; `/login/Administrator/MemberShip_ChangePassword.aspx` → `/admin/change-password`. A POST is never redirected.

| Key | Default |
|---|---|
| `Admin:MaxFailedAttempts` | 5 |
| `Admin:LockoutMinutes` | 15 |
| `Admin:MinPasswordLength` | 10 |

Cookie `__Host-JeepAngkor.Admin`: Secure, HttpOnly, SameSite=Strict, ends when the browser closes, 30-minute sliding timeout (the legacy Forms default). On every admin request the account must still exist, still be approved, and have the same password stamp. Admin pages send `Cache-Control: no-store` and `X-Robots-Tag: noindex, nofollow`. Signed-in admins are not counted by the form-post limit; the login form is.

## 6. Tests and results (run 2026-12-14)

| Check | Result | Evidence |
|---|---|---|
| Release build, whole solution (`JeepAngkor.slnx`) | PASS | 0 warnings, 0 errors |
| Unit tests | PASS | 69 passed (16 new: legacy hash against 2 vectors computed separately in Python, including a Khmer password; rehash; trimming; empty and too-long values; unknown and unapproved users; lockout at 5, still locked at 14:59, open at 15:00; change password; old sessions end) |
| Integration tests with MySQL | PASS | 50 passed, 0 skipped (new: pages need sign-in, login markup, no token → 400, wrong password, secure cookie, lockout, sign-out only by POST, change-password messages and other session ended, 4 legacy redirects, POST not redirected, signed-in posts not rate-limited; MySQL: lockout SQL, case-insensitive name, rehash, Khmer password) |
| `04_admin_users.sql` on MySQL 9.1, run twice | PASS | 4 accounts imported once; CHECK constraints present |
| Legacy tables unchanged | PASS | Reconcile Access ↔ MySQL: 28 tables, 333 rows, 2,172 cells, 0 differences |
| Browser end to end (temporary local test account, deleted afterwards) | PASS | 301 from `/login/Default.aspx`; wrong password shows the legacy text; correct password opens `/admin`; short new password refused; password changed; stored as PBKDF2; Sign Out returns to login and `/admin` then asks to sign in |
| Login page against live at 1440 px | PASS | Screenshots look the same |
| Sign-in with the 4 real accounts | NOT RUN | I don't know their passwords, and I did not try any |
| Other widths (375–1920) | NOT RUN | Planned for S6 |

## 7. Security notes

- **Legacy vulnerabilities, now fixed:** no limit on password guesses; fast salted SHA-1 hashes (cheap to crack if the table leaks); cookie not limited to HTTPS (`requireSSL` off); no `machineKey`. The SHA-1 hashes **still exist in the legacy `aspnet_Membership` table** and in `database/02_data.sql`. Recommendation: after go-live, once every account has signed in, clear `aspnet_Membership.Password`/`PasswordSalt` (needs your approval; S6).
- A locked account shows the same message as a wrong password, so the page does not reveal which names exist. An unknown name takes as long as a wrong password.
- CSRF: login, sign-out and change-password need the antiforgery token.
- Passwords are never echoed back into the page or written to the log; the log records only the account id.

## 8. Open issues and decisions for you

1. **Who may use the admin?** As before, every account (including "Customer" and the "User" account with a 2-character name, last used in 2013) can edit everything. I kept that. I recommend disabling account 49 if nobody uses it. Should I?
2. **Account management** (list, add and delete users) depended on legacy roles, and the roles behaved oddly: A1Angkor accounts could not change their own password. Options for S5: (a) rebuild the legacy pages as they were, (b) one simple page where any admin can add or remove admins, or (c) leave it out and manage accounts with SQL. I recommend (b).
3. "Remember Me" and "Forget Password" are shown but did nothing in the legacy site, and still do nothing. Remove them, or keep them for the same look?
4. Small markup fix: the legacy login footer showed a stray `/center>` text. It is gone.
5. Each person should sign in once soon after go-live, so their password is moved to PBKDF2.

Next slice: S5 (admin content and uploads).
