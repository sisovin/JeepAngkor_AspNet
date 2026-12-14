# Slice S3: contact and booking forms (D3)

State: **generated, compiled, tested. Waiting for acceptance.**

## 1. Behavior table

| Trigger | Legacy behavior | Evidence | New |
|---|---|---|---|
| GET `contact-us.aspx` | Title "Contact Us - {Title2}"; text = Db_Home 4 DesBody; map = Db_Home 4 DesBody1 | `App_Web_contact-us.aspx.*` lines 171–179 | Converted, same markup |
| Submit contact form | **Nothing happens.** The `<form>` was nested inside the master's server form, so browsers ignored it and posted the outer form to a page with no handler | `contact-us.aspx` line 28, `MasterPage.master` line 29; no handler in the decompiled code | **D3:** validated, stored in `enquiries`, optional e-mail, "thank you" box |
| GET `booking.aspx?id=I&tid=T` | Own page shell (like tour-detail) plus date picker. Title "{item} - {category}", H1 "Booking: {item}", breadcrumb, slider of **4** images (Tourstart, Tourend, Tourterm, Tourinexclude; no FileImage), tour code, description, price, 3 random Related Tours | `App_Web_booking.aspx.*` lines 493–689; `booking.aspx` | Converted, same markup |
| Submit booking form | **Nothing happens.** The "form" was a `<div>`; hidden fields always said "Angkor Complex & Sunrise" / "$140.00"; the reCAPTCHA div had no script | `booking.aspx` | **D3:** validated, stored with the real tour name and price **from the database**; hidden fields and dead reCAPTCHA removed |
| Missing/bad/unknown booking ids | Empty page (200) or error (500) | as tour-detail | 404, same rule as S2 |
| ShareThis, Universal Analytics on booking | Present, broken | `booking.aspx` | Removed (D7) |

## 2. Rules for the new form handling

| Field | Rule (server side; browser `required` kept as before) |
|---|---|
| Title | Required; must be one of the 6 legacy options |
| Full name | Required, max 100 |
| Email | Required, valid address, max 150 |
| Country | Required; must be one of the 228 legacy options |
| Subject (contact) | Required, max 150 |
| City (booking) | Required, max 100 |
| Arrival / departure (booking) | Optional as before; format dd/mm/yyyy (the legacy picker format); the empty picker mask is accepted as empty; arrival not in the past; departure on or after arrival |
| Persons (booking) | Required; whole number 1–99 (legacy: any text) |
| Detail / comment | Optional, max 4000 |

Protection: antiforgery token on both forms, Post/Redirect/Get, a hidden honeypot field (a filled honeypot looks successful but stores nothing), and at most 5 form posts per IP per 10 minutes (HTTP 429 above that; GET is never limited). Everything typed is stored as plain text and HTML-encoded on output.

## 3. Mapping

| Legacy | New |
|---|---|
| contact-us.aspx | `Pages/ContactUs.cshtml`, `Pages/EnquiryPageModels.cs` (`ContactUsModel`) |
| booking.aspx | `Pages/Booking.cshtml`, `BookingModel`; shell `_TourLayout` (now with `head`/`scripts` sections) |
| booking.aspx inline style / date-picker script | `wwwroot/css/message-box.css`, `wwwroot/js/booking-legacy.js` |
| Drop-down lists | `JeepAngkor.Core/Enquiries/EnquiryOptions.cs` (generated from the legacy markup, same order) |
| (new) | `Core/Enquiries/Enquiries.cs` (inputs, `EnquiryService`), `Data/MySqlEnquiryRepository.cs`, `Web/Infrastructure/SmtpEnquiryNotifier.cs`, `Pages/Shared/_EnquirySent.cshtml`, `_TitleOptions`, `_CountryOptions` |
| (new) | `database/03_enquiries.sql` |

## 4. Schema addition (approved under D3)

`database/03_enquiries.sql` creates one new table, `enquiries`. It changes no legacy table and can be run more than once (`CREATE TABLE IF NOT EXISTS`). It has CHECK constraints: a booking needs a tour and 1–99 persons, and departure ≥ arrival. The web user needs `INSERT` on it. Reading and handling enquiries belongs to the admin slices (S4/S5).

## 5. Configuration keys (no values committed)

| Key | Default | Notes |
|---|---|---|
| `Enquiries:PostsPer10Minutes` | 5 | Form posts per IP per 10 minutes |
| `Enquiries:Smtp:Host`, `Port` (587), `UseSsl` (true), `User`, `From`, `To` | not set | E-mail is **off** until Host, From and To are set |
| `Enquiries:Smtp:Password` | not set | user-secrets or environment variable `Enquiries__Smtp__Password` only |

The e-mail goes only to the business address (`To`), with the visitor's address as Reply-To. Nothing is sent to the visitor, so the form cannot be used to send mail to other people. If sending fails, the enquiry is still stored and the error is logged.

## 6. Tests and results (run 2026-12-14)

| Check | Result | Evidence |
|---|---|---|
| Release build (all 6 projects, built per project) | PASS | 0 warnings, 0 errors |
| Unit tests | PASS | 53 passed (16 new: lists, date/person rules, past dates, the empty mask, Khmer text, tour taken from the DB, a mail failure keeps the enquiry) |
| Integration tests, with MySQL | PASS | 35 passed, 0 skipped (new: contact markup, valid post → 302 + stored + thank-you box, no token → 400, invalid post → messages and encoded values, honeypot, booking ignores posted tour name/price, booking 404s, 3rd post → 429, MySQL insert with Khmer) |
| `03_enquiries.sql` on MySQL 9.1, run twice | PASS | Table and both CHECK constraints created; second run no error |
| Browser, booking form end to end | PASS | Invalid post showed "Departure date must be on or after the arrival date." and the persons message and kept the typed values; a valid post showed the thank-you box, which the close button hides; the row stored tour 38/58, "Angkor Jeep Tour", "$80.00" and the Khmer text. Test row deleted afterwards |
| Visual check of contact page against live (1440 px) | PARTIALLY VERIFIED | Same layout; 375/768/1024/1920 not done |
| Sending e-mail | NOT RUN | No SMTP server or credentials were given; it is off by default |

## 7. Security notes

- SQL: all values are parameters. XSS: stored as typed, encoded on output (tested with `<script>` and `<b>`).
- CSRF: antiforgery token checked; a post without it gets 400 and stores nothing.
- Over-posting: the forms bind only to `ContactInput`/`BookingInput`; the tour comes from the URL ids and the database.
- Rate limit: behind a reverse proxy the client IP must come from forwarded headers (S6), or all visitors share one limit.
- **Legacy vulnerability, still open:** `Db_EmailAddress.PasswordPort` holds the SMTP password in plain text in the database (and therefore in `database/02_data.sql`, which is git-ignored). The new code does not read it. I recommend changing that mailbox password after go-live and clearing the column in S5.

## 8. Open issues and decisions

1. **The thank-you text and the validation messages are new wording** (the legacy forms showed nothing). Change them if you prefer other words.
2. **No reCAPTCHA.** The legacy div had no script, so it never worked. I used a honeypot and a rate limit instead. A real CAPTCHA needs a secret key from you.
3. **E-mail is off** until you give an SMTP server, sender and recipient (password via user-secrets).
4. **Where enquiries are read:** for now only in the database. An admin list belongs to S4/S5.
5. `JeepAngkor.slnx` is still the Visual Studio "Web Site" version (S2 report, 7.3). I have not changed it.

Next slice: S4 (admin login, D4).
