# Slice S5: admin content and uploads (decision D5)

State: **generated, compiled, tested. Waiting for your approval.**

## 1. Behavior table

| Trigger | Legacy behavior | Evidence | New behavior | Status |
|---|---|---|---|---|
| 14 editor pages (HOME BODY … CONTACT MAP) | obout editor loads one `Db_Home` column; Save runs `Db_Home_Update_<Field>`; message "Your update is successfull"; empty text gives "Please Enter Valid Text" | `Home_Body.aspx`, decompiled `pages/*`, `queries.txt` | `/admin/content/{key}`: one page, allowlisted keys map to the same row and column (VIDEO BODY still edits DesLeft and VIDEO LEFT edits DesBody, as legacy). Textarea, sanitized preview, same messages | PASS |
| Editor "Upload image" button | Saves a file with the client's name into `/login/images` | `__vb_myImageUpload.aspx` | Upload box on the same page; it stores a checked image and shows the `<img>` tag to paste | PASS |
| HOME TOP | Logo (DesTop) and favicon (DesTop1) uploads, e-mail (DesTop4), tel (DesTop2) | `home_top.aspx` | `/admin/header`, same fields and messages | PASS |
| MAIN SEO PAGE | Tbl_Title 1, Db_Keyword 1, Db_Description 1 with one Save | `Homepageseo.aspx` | `/admin/seo` | PASS |
| MAIN CONTACT | Copyright (Tbl_Title 2), login link / image base (Tbl_Title 3), e-mail settings (Db_EmailAddress 1) | `Homecontact_show.aspx` | `/admin/main-contact`, same three Save buttons and messages | PASS (2 fixes, see 6) |
| MAIN CONTACT by role | User sent home, Customer sees read-only text, A1Angkor edits | `Homemaincontact.aspx` | Every signed-in admin edits, as for every other admin page | Decision needed (6.4) |
| HOME SLIDESHOW | List, insert (image + Title + Alt), update text, update image, delete with confirm | `Homeslide_*.aspx` | `/admin/slides`, `/new`, `/{id}/edit`, `/{id}/delete` | PASS |
| PHOTO GALLERY | 3-column list, insert (Title = Tbl_Title 2), replace image, delete | `photo_*.aspx` | `/admin/photos/...` | PASS |
| TOUR MENU | Menu rows with packages in 2 columns; insert menu with defaults "$0.00", "photo.png", "a", "a"; edit title, price, image; delete | `tour_*.aspx` | `/admin/tours/...`, same defaults | PASS (1 change, 6.3) |
| Packages | Insert with defaults (menu photo, "$0.00", sample highlight list, site description as itinerary); edit text and two HTML fields; 5 photos; delete | `tours_*.aspx` | `/admin/tours/{id}/packages/...`, same defaults | PASS |
| Delete of images | Files are never deleted from disk | decompiled delete pages | Same (files stay) | PASS |
| Public pages after an edit | No cache, change visible at once | — | Layout cache cleared after every save | PASS (checked in browser) |

## 2. Mapping

| Legacy | New |
|---|---|
| 14 editor pages | `Pages/Admin/Content.cshtml` + `ContentBlocks` allowlist |
| `home_top.aspx` | `Pages/Admin/Header.cshtml` |
| `Homepageseo.aspx` | `Pages/Admin/Seo.cshtml` |
| `Homemaincontact.aspx`, `Homecontact_show.aspx` | `Pages/Admin/MainContact.cshtml` |
| `Homeslide_show/insert/Update/Delete.aspx` | `Slides`, `SlideNew`, `SlideEdit`, `SlideDelete` |
| `photo_Show/Insert/Update/Delete.aspx` | `Photos`, `PhotoNew`, `PhotoEdit`, `PhotoDelete` |
| `tour_show/insert/Update/Delete.aspx` | `Tours`, `TourNew`, `TourEdit`, `TourDelete` |
| `tours_insert/Update/Update_photo/Delete.aspx` | `PackageNew`, `PackageEdit`, `PackagePhotos`, `PackageDelete` |
| TEMPLE.BOL classes + Access saved queries | `Core/Admin/AdminContentService.cs`, `Data/MySqlAdminContentRepository.cs` |
| Upload code in each page | `Core/Admin/ImageUploads.cs` (`ImageUploadRules`), `ImageStore` |

Page models: `Pages/Admin/ContentPageModels.cs`, `Pages/Admin/ListPageModels.cs`. No SQL in pages; every value is a parameter, and table and column names come from fixed lists.

## 3. Uploads

- Only .gif, .jpg, .png (legacy list). The first bytes must really be that image type, so a renamed script or HTML file is refused.
- Size limit 5 MB (config), request limit 8 MB.
- Generated names such as `my-photo-3f9a2c1d.png` (at most 50 characters to fit the legacy columns). No path parts, no collisions, no overwrites.
- Folder: `Uploads:ImagesPath`, empty = `wwwroot/login/images` (where legacy kept them, served at `/login/images`). Only static image files are served from it; nothing there runs as code.

## 4. Redirects and configuration

301 for GET only, from `/login/Administrator/<page>.aspx` to the new page. Examples: `Home_Body.aspx` → `/admin/content/home-body`, `Homeslide_Update.aspx?id=3` → `/admin/slides/3/edit`, `tours_Update_photo.aspx?id=5&tourid=10` → `/admin/tours/5/packages/10/photos`. A non-number id gets 404, not a redirect.

New keys (no secrets): `Uploads:ImagesPath`, `Uploads:MaxImageBytes`.
Database: the web user needs INSERT, UPDATE and DELETE on the legacy content tables (it already has them on the test DB). No schema change.

## 5. Tests and results

| Check | Result |
|---|---|
| `dotnet build JeepAngkor.slnx -c Release` | PASS, 0 warnings, 0 errors |
| Unit tests | PASS, 99 passed (30 new: upload rules, image store, content service) |
| Integration tests with throwaway MySQL | PASS, 110 passed, 0 skipped (new: every admin page needs sign-in and renders, 404 for wrong or mismatched ids, sanitized preview, antiforgery, real upload served as image/png, SMTP password never sent, redirects, MySQL round trips with Khmer text) |
| Reconcile Access vs MySQL after all tests | PASS, 28 tables, 333 rows, 2,172 cells, 0 differences |
| Browser on local site with a temporary account | PASS: sign-in, menu, tours list, editor page; footer edit showed on the home page at once and was put back; photo upload stored a generated name and was served. Test row, file and account removed (admin_users back to 4) |
| Visual comparison with the live legacy admin | NOT RUN: it needs a real admin sign-in on the live site |
| Screenshots at 375–1920 px | NOT RUN for admin pages (the legacy admin is a fixed-width desktop layout); planned in S6 |

## 6. Issues found and decisions for you

1. **SMTP password shown in plain text (legacy vulnerability, fixed).** Legacy put `PasswordPort` in a normal text box. The new page never sends it to the browser; the field is a password box, and leaving it empty keeps the stored value.
2. **CC and BCC swapped on every save (legacy bug, fixed).** Legacy showed CC from `EmailCustomers` but saved it into `Emailinfo`, and the reverse for BCC. Each field is now saved to the column it was read from. Note that S3 sends mail with configuration, not with these database values.
3. **Deleting a tour menu that still has packages (changed).** Legacy deleted it and left the packages without a menu. Now the delete is refused with "This tour menu still has packages. Delete its packages first." Say if you want the legacy behavior back.
4. **Roles.** Legacy MAIN CONTACT was the only page that checked roles; all other admin pages were open to every signed-in account. I kept one rule for all pages (any signed-in admin). This ties to the S4 question about account 49.
5. **Editor.** D5 replaced the obout editor with a textarea plus a cleaned preview. If you want a visual editor, I can add a self-hosted JS editor later (new dependency, needs your approval).
6. **Package ownership.** Package URLs now check that the package belongs to the menu in the URL (legacy did not).
7. **Still open from S4:** account 49, the account-management option (a/b/c), and Remember Me / Forget Password. Account management is the last S5 item and is not built yet.

Not in the menu and not rebuilt: `photo_Body.aspx` (Db_Home 8) and `Home_footer.aspx` (Db_HomeDesription 1), plus the older About/Attraction/Review/Services/Private pages. Say if any of them is still used.
