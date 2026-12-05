# KPSC Exam Portal: production deployment checklist

The Exam Portal (KPSCExamPortal) replaces the old portal as the IIS application
**`Objections`** at `https://kpsc.karnataka.gov.in/Objections/`.

Publish folder (Release build): `C:\Vasanth\2026\ExamPortal_Prod_2026-12-04`

The Release build already has: HTTPS only (`RequireHttps=true`), debug off, both
`TestMode.*` switches off, error pages at `/Objections/...`, `Modules.KeyAnswerObjections=true`.

## Before the day

- [ ] SBI ePay: production merchant ID `1002198` is active, and SBI has the return URL
      `https://kpsc.karnataka.gov.in/Objections/Objections/PaymentResponse.aspx` registered
      (the portal is the IIS application `Objections` and the page is in its `Objections` folder;
      SBI's server push, if used, goes to `.../Objections/Objections/PaymentPush.ashx`).
- [ ] Confirm the SBI production addresses in Web.config with SBI's documents
      (`SBIPaymentUrl` must end in `AggregatorHostedListener`; the misspelling `Listner`
      gives "HTTP method POST is not supported by this URL").
- [ ] Production `SBIEncryptionKey` (goes in `appSettings.secrets.config` on the server): the
      **original** Merchant Encryption Key, 24 characters. The key on SBI's "View / Display
      Merchant Key" page is encrypted; decrypt it as SBI's "Steps to get the merchant encryption
      key" describe (AES-128-ECB with their base64-decoded key-encryption key).
- [ ] Candidates are uploaded with their Date of Birth: candidates log in with registration
      number, examination and date of birth (no OTP or SMS).
- [ ] Server has .NET Framework 4.8 and a valid HTTPS certificate on the site.

## On the server

1. [ ] **Back up** the production database `KPSC_OBJECTIONS` and the current
       `Objections` application folder (zip the whole folder).
2. [ ] **Keep from the old folder:** `UploadedKeyAnswers\` (uploaded key answer files)
       and `App_Data\logs\` if you want the old logs.
3. [ ] **Database migrations:** check which of `Database/migrations/001`–`012` are
       already applied in production, and run the missing ones in order
       (011 adds the marks objection window and is safe to run again).
       **Not 013 and 014 yet:** 013 drops the candidates' mobile numbers, which
       the build running before this deployment still reads, and 014 drops
       `dbo.Candidate`. Run them after step 8 (step 10).
4. [ ] Stop the site's application pool (or put `app_offline.htm` in the folder).
5. [ ] Copy the publish folder's contents into the `Objections` application folder.
       **Do not use the publish folder's `connectionStrings.config` and
       `appSettings.secrets.config`:** they hold this laptop's values
       (`LAPTOP-GMN21FCD`, `sa`). Create the production ones from the `.example`
       files, or keep the server's existing ones if they have the same keys.
6. [ ] Copy back `UploadedKeyAnswers\` from step 2.
7. [ ] Give the application pool identity **write** access to `App_Data\logs` and
       `UploadedKeyAnswers`.
8. [ ] Application pool: .NET CLR v4.0, Integrated pipeline. Start it.
9. [ ] Create an admin user if needed (`Database/New-AdminUser.ps1`).
10. [ ] Run `Database/migrations/013_RemoveMobileNo.sql` (drops `MobileNo`, and the
        mobile numbers in it, from `MarksCandidate` and `Candidate`; only a backup
        brings them back). Then Admin > Upload Candidates lists candidates without error.
11. [ ] Run `Database/migrations/014_DropCandidate.sql`: it copies any candidate found
        only in the old answer key portal's `dbo.Candidate` into `dbo.MarksCandidate`
        (the portal's one candidate list), points `dbo.PaymentCreate` at it and drops
        `dbo.Candidate`. Its first result lists registration numbers in both lists whose
        examination, name, date of birth or version codes differ (the `MarksCandidate` row is kept):
        check them. The portal does not use `dbo.Candidate`, so candidates see no change.

## Check after going live

- [ ] `http://kpsc.karnataka.gov.in/Objections/` redirects to `https://`.
- [ ] Home page shows Key Answer Objections, Marks Objections and Results.
- [ ] A missing page shows the portal's Not Found page.
- [ ] Candidate login with registration number and date of birth works; a wrong date of birth
      is refused, and 5 wrong ones in a row lock that registration number for 30 minutes.
- [ ] Admin login works; Objection Window page shows both windows with the right dates.
- [ ] Admin home > **SBI ePay Connection Check** > Run check: the summary is green
      ("The server can reach SBI ePay"). If not, the rows marked Problem say whether
      the data centre (DNS, port 443, firewall/proxy) or Windows TLS settings block SBI.
- [ ] **One real ₹50 test payment:** it returns to the portal and shows as paid
      (not left pending). If it stays pending, check `SBIDoubleVerificationUrl`.
- [ ] SBI's server push arrives: after the test payment, `App_Data\logs` has a line
      `INFO SBI ePay push for order <order> from <SBI's address> (SBI says ...)`. No such
      line means SBI has not registered `.../Objections/Objections/PaymentPush.ashx` for
      the push (payments still complete through the browser return and the 5-minute re-check).
- [ ] `App_Data\logs`: no errors.

## If something goes wrong

Stop the app pool, restore the zipped `Objections` folder from step 1, start the
app pool. Restore the database backup only if a migration caused the problem.
