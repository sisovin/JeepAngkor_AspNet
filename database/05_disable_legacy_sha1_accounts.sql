-- S6 decision (approved 2026-12-14): 30 days after go-live, disable admin accounts that still have the
-- legacy SHA-1 password hash (they never signed in to the new site, so their hash was never upgraded).
-- Nothing is deleted. To re-enable one account: UPDATE admin_users SET is_approved = 1 WHERE id = <id>;
-- That account then signs in with its old password once, and the hash is upgraded to PBKDF2.
--
-- DO NOT RUN BEFORE GO-LIVE + 30 DAYS. Check first which accounts it affects:
SELECT id, legacy_role, last_login_utc FROM admin_users WHERE password_format = 'legacy_sha1' AND is_approved = 1;

-- Then:
-- UPDATE admin_users SET is_approved = 0 WHERE password_format = 'legacy_sha1' AND is_approved = 1;
