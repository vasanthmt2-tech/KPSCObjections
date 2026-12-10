# KPSC Exam Portal: production deployment checklist

The Exam Portal (KPSCExamPortal) replaces the old portal as the IIS application
**`Objections`** at `https://kpsc.karnataka.gov.in/Objections/`.

Publish folder (Release build of commit c99dcfa): `C:\Vasanth\2026\ExamPortal_Prod_2026-12-10_3`.
It replaces the earlier `ExamPortal_Prod_2026-12-06_2`, `ExamPortal_Prod_2026-12-07`
to `_5`, `ExamPortal_Prod_2026-12-08`, `ExamPortal_Prod_2026-12-10` and `_2` folders.
Changes since 12-06: Master Q.No, Candidate Q.No and Candidate Answer in Objection Details and Candidate Wise Objections (with an Excel of the latter), paper
names in Uploaded Key Answer Documents, the menu order (ANSWER KEY OBJECTIONS), a
Sl. No. column in every list, and every admin Excel laid out as a bordered table with
Sl. No., dashboard shares under 1% shown with two decimals (no longer "0%"), an
alert in place of an empty zip when a question has no documents, the result page's
marks per paper, result totals with three decimals, the subject instead of the
paper code in Candidate Wise Objections, and no Close button in the result popup.
From `2026-12-10_2` only `bin\KPSCExamPortal.dll` changed. From `2026-12-10` to `_2` only `bin\KPSCExamPortal.dll` and `Admin\AnswerKey\AdminObjection.aspx`
changed. From `2026-12-08` to `2026-12-10` only `bin\KPSCExamPortal.dll` and `Web.config` changed (`Web.config`
gained `Marks.P1` and `Marks.P2`; without them the result page marks +2 / -0.5).
**Also run `Database/migrations/019_MarksObtDecimals.sql` on the server's database**,
then upload any P1 result file uploaded before it again.
It has no `connectionStrings.config` or `appSettings.secrets.config` (the project
publishes the laptop's copies; they were deleted from this folder). Its
`UploadedKeyAnswers` holds the two SAAD (HK) provisional key files the backup's
`dbo.UploadedKeyAnswerDocuments` points to, so they reach the server with step 5.

Database backup for the server: `C:\Vasanth\2026\KPSC_OBJECTIONS_for-server_2026-12-06_2.bak`
(6.5 MB, one copy-only backup, verified; taken after `Database/Clean-LaptopCopyBeforeBackup.sql`).
It holds 3 examinations, 6 papers, 2,340 SAAD (HK) candidates, the SAAD (HK)
provisional key (100 questions per paper) and the admin user; no objections or payments.

## Two ways to move the database

- **A. Restore the laptop copy** (the plan): it brings the examinations, papers,
  candidates and admin user, and already has every migration but 019 (run it after the
  restore). On the server, in SSMS,
  run `Database/Restore-LaptopBackupOnServer.sql` with the application pool stopped,
  in place of steps 3 and 8 below. It refuses to replace a database that holds
  objections, payments or marks objections, and backs up the one it replaces.
  The server's SQL Server must be 2014 or newer.
- **B. Update the server's database in place:** steps 3 and 8 below.

The Release build already has: HTTPS only (`RequireHttps=true`), debug off, both
`TestMode.*` switches off, error pages at `/Objections/...`, `Modules.KeyAnswerObjections=true`.

## Before the day

- [ ] SBI ePay: production merchant ID `1002198` is active, and SBI has the return URL
      `https://kpsc.karnataka.gov.in/Objections/Objections/PaymentResponse.aspx` registered
      (the portal is the IIS application `Objections`; SBI's server push, if used, goes to
      `.../Objections/Objections/PaymentPush.ashx`). These addresses stay as SBI has them:
      the payment pages are now in the `AnswerKey` folder, and the portal serves SBI's posts
      to the old `Objections/` addresses with them.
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
       Also run `015_KeyAnswerText.sql`: the provisional key can then hold GRACE and
       several answers (1/2). It is safe while the old build runs.
       And `018_RemoveResultWindow.sql`: it changes nothing here (it only removes a
       result window that production never had), so it is safe at any time. There is
       no 016: that script was withdrawn before release.
       And `019_MarksObtDecimals.sql`: result totals then keep three decimals (38.625).
       It is safe at any time.
       **Not 013, 014 and 017 yet:** the build running now still reads the mobile
       numbers 013 drops and the table name 014 changes, and 017 needs the table
       014 renames. They run in step 8, while the application pool is stopped.
4. [ ] Stop the site's application pool (or put `app_offline.htm` in the folder).
5. [ ] Copy the publish folder's contents into the `Objections` application folder.
       **Do not use the publish folder's `connectionStrings.config` and
       `appSettings.secrets.config`:** they hold this laptop's values
       (`LAPTOP-GMN21FCD`, `sa`). Create the production ones from the `.example`
       files, or keep the server's existing ones if they have the same keys.
       Then delete the `Objections` and `Admin\Objections` folders inside the application
       folder: they hold only the old answer key objection pages, which are now in
       `AnswerKey` and `Admin\AnswerKey` (`/Objections/AnswerKey/Objection`,
       `/Objections/Admin/AnswerKey/Dashboard`). Old addresses and bookmarks
       (`/Objections/Objections/...`, `/Objections/Admin/Objections/...`) are redirected there.
6. [ ] Copy back `UploadedKeyAnswers\` from step 2.
7. [ ] Give the application pool identity **write** access to `App_Data\logs` and
       `UploadedKeyAnswers`.
8. [ ] With the application pool still stopped, run in this order:
       - `Database/migrations/013_RemoveMobileNo.sql`: drops `MobileNo`, and the mobile
         numbers in it, from the candidate tables (only the backup brings them back).
       - `Database/migrations/014_Candidates.sql`: renames the candidate list
         `dbo.MarksCandidate` to `dbo.Candidates`, copies in any candidate found only in
         the old answer key portal's `dbo.Candidate`, drops `dbo.Candidate` and points
         both payment procedures at `dbo.Candidates`. Its first result lists registration
         numbers in both lists whose examination, name, date of birth or version codes
         differ (the `dbo.Candidates` row is kept): check them.
       - `Database/migrations/017_CandidateExamCode.sql`: makes the candidates'
         `ExamCode` `varchar(5) NOT NULL`, like `dbo.Exam`, and links it to `dbo.Exam`
         (`FK_Candidates_Exam`), so examination codes longer than one character can be
         uploaded. If any candidate has no examination code, or one not in `dbo.Exam`,
         it lists them and changes nothing: set their `ExamCode` (or delete them) and
         run it again.

       The new build fails until 014 has run, and the old build fails after it. If the
       marks objection or OMR result portal still runs separately on this database, give
       it its new build in the same stop.
9. [ ] Application pool: .NET CLR v4.0, Integrated pipeline. Start it.
       Admin > Upload Candidates lists the candidates.
10. [ ] Create an admin user if needed (`Database/New-AdminUser.ps1`).

## Check after going live

- [ ] `http://kpsc.karnataka.gov.in/Objections/` redirects to `https://`.
- [ ] `https://kpsc.karnataka.gov.in/Objections/` opens the candidate login page; after
      sign-in the home page shows Key Answer Objections, Marks Objections and Results.
- [ ] `https://kpsc.karnataka.gov.in/Objections/Objections/Objection.aspx` (the old address)
      opens `https://kpsc.karnataka.gov.in/Objections/AnswerKey/Objection` (or the login page),
      and `.../Objections/Admin/Objections/Dashboard.aspx` opens `.../Objections/Admin/AnswerKey/Dashboard`
      (or the admin login page).
- [ ] A missing page shows the portal's Not Found page.
- [ ] Candidate login with registration number and date of birth works; a wrong date of birth
      is refused, and 5 wrong ones in a row lock that registration number for 30 minutes.
- [ ] Admin login works; Objection Window page shows the answer key objection and marks
      objection windows with the right dates.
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
app pool. Once step 8 has run, the old build also needs the database backup from
step 1 (it uses `dbo.MarksCandidate` and the mobile numbers); restore it too,
knowing that anything saved since the backup is lost.
