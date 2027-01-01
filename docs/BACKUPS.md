# Backups

**Platform → Backups** saves the whole database (every company, every record) as a password-protected zip. Only
EAS platform admins can open this page.

- **Daily backup:** runs at a set time (Pakistan time). If the computer is off at that time, the backup runs when
  the app next starts.
- **Backup now:** takes a backup at once. The progress window sits in the bottom-left corner, so you can keep
  working on other screens.
- **One zip per backup:** named like `EAS-backup-2027-01-01_18-00-00.zip`. Each zip holds one `.bak` file and is
  locked with AES-256.
  - Open it with **7-Zip or WinRAR**. Windows' built-in zip opener can't open AES zips.
- **Old backups are deleted automatically.** The app keeps:
  - the newest backup of each of the last 7 days;
  - the newest backup of each of the last 4 weeks;
  - the newest backup of each of the last 12 months;
  - manual backups for 90 days;
  - backups marked **Keep forever**, with no limit;
  - always the newest backup.
- **The password:** if you lose it, no one can open the backups, EAS included. Write it down and keep it somewhere
  safe.

SQL Server must run on the same computer as the app, and the app's database login needs the right to back up (`db_owner` or `db_backupoperator`). The app gives SQL Server write access to the `.work` subfolder
of the backup folder by itself.

## Get a copy off the computer

A backup that sits only on the server computer is lost if that disk dies. Use one of these two ways, or both.

### Way A: the Google Drive app (no setup in EAS)

1. Install **Google Drive for desktop** on the server computer and sign in with the Google account that should keep
   the backups.
2. In Platform → Backups, set **Backup folder** to a folder inside Drive, for example `G:\My Drive\EAS Backups`.
   Then click **Save**.

Drive uploads every new zip. When the app deletes an old backup, Drive moves its copy to Drive's trash.

### Way B: Connect Google Drive inside EAS (no Drive app needed)

The app uploads each zip straight into the **EAS Backups** folder of your Google Drive. In the progress window this
is step 4.

The app asks only for the `drive.file` permission. It can see only the files it created, never the rest of your
Drive.

**One-time setup in Google Cloud**

Use your own Google account for all of these steps. The Google Cloud project is free.

1. Open https://console.cloud.google.com and create a project, for example "EAS Backups".
2. Turn on the Drive API: **APIs & Services → Library → Google Drive API → Enable**.
3. Set up sign-in: **Google Auth Platform**.
   - **Branding:** enter an app name (for example "EAS Backups") and your email.
   - **Audience:** choose **External**. Then click **Publish app**, so the status says **In production**.
     - If you leave it in "Testing", Google ends the connection every 7 days.
     - The `drive.file` permission needs no review from Google.
   - **Data Access:** add the scope `https://www.googleapis.com/auth/drive.file`.
4. Make the login client: **Clients → Create client**, type **Web application**.
   - Under **Authorized redirect URIs**, add `http://localhost:5185/api/auth/google-drive/callback`.
5. Copy the **Client ID** and **Client secret** into the server settings. Never put them in git.
   - Development: add them to `secrets.json` (user-secrets):
     ```json
     "GoogleDrive": { "ClientId": "…", "ClientSecret": "…" }
     ```
   - Server: set the environment variables `GoogleDrive__ClientId` and `GoogleDrive__ClientSecret`.
6. Restart the app.

**Connect**

1. Sign in as platform admin **on the server computer**, at `http://localhost:5185`.
   - Google accepts plain `http` only for `localhost`.
   - If the app later gets an `https` address, add that address's `/api/auth/google-drive/callback` to the client
     in Google Cloud. Then set `GoogleDrive__RedirectUri` to it.
2. Go to **Platform → Backups → Connect Google Drive**. Choose the Google account and click **Allow**.
3. The page says **Connected as …**. From now on, every backup is also uploaded to Drive.

**How Drive behaves after that**

- **Retention:** when the app deletes an old backup, it deletes the Drive copy too.
- **Failed upload:** if the upload fails (no internet, Drive full), the local zip is still saved. The backup shows a
  **Drive failed** badge and the reason.
- **Disconnect:** the app stops uploading. Backups already in Drive stay there.

## Restore a backup by hand

For now this is a manual step.

1. Stop the app. A restore replaces the whole database.
2. Open the zip with 7-Zip, enter the password, and take out the `.bak` file.
3. In SQL Server Management Studio, right-click **Databases → Restore Database…**.
   - Choose **Device** and pick the `.bak` file.
   - Pick the database name, tick **Overwrite**, and restore.
4. Start the app.

To bring back only some deleted records, don't restore over the live database. Restore into a new database with
another name, and copy just those records across.
