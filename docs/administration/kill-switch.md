# Kill switch

For when something has gone badly wrong (an account that got out, data that is being taken) and the site has to be down now. Admins have a power button left of their user name (shortcut Ctrl+Alt+Shift+Delete). After confirming, the app:

1. answers every request with a page that only says the site has been shut down (status 503), for everyone, the admin included,
2. writes the marker file `killed` to the `notes-keys` volume, so that this stays so after a restart,
3. cancels every storage operation that runs and starts no new one, as with [their own switch](#the-switch-for-storage-operations),
4. disables the `notes` realm in Keycloak, so that nobody can log in or renew a session.

The page doesn't say why the site is down. Who pulled the kill switch, and whatever couldn't be done (the marker or the realm), is only in the app's log (`docker compose logs notes`). Keycloak keeps running, so that the realm can be enabled again from its admin console.

## Bringing the site back

On the server:

```bash
docker compose exec notes rm /keys/killed
docker compose restart notes
```

Then the realm is enabled again in the admin console: *Realm settings* → *Enabled*.

## The switch for storage operations

The same dialog has a switch, **Storage operations**, which is on by default. It is for when only the long work on the storage is to stop (something is being zipped that shouldn't be, a disk has to be left alone, the server is about to be restarted), while the site stays up. It takes effect at once, without confirming.

**Switched off:**

- Every [storage operation](../development/storage-operations.md) that runs or waits is cancelled, whoever started it. Everything is then as it was before the operation. One that is past the step that can't be undone finishes, which takes a moment, as stopping there would leave something half done.
- No new one is started, neither by users (also admins) nor by the app itself: no zipping, unzipping, copying, moving, renaming or deleting (also of single files), no preparing of downloads, no turning on or off of archiving. Whoever asks for one is told why it isn't done.
- **Zipped directories can't be opened.** Their page says why. Those that are unzipped can be used as always, and stay unzipped.
- Everything else goes on: reading, writing, creating files and directories, uploading, downloading single files. An uploaded archive that is to be unzipped stays a file for now.
- The hard drive button is shown to everyone who is logged in, with a mark, and its dialog says that storage operations are switched off.

**It stays off** until an admin switches it on again, also after a restart (the marker file `storage-operations-off` in the `notes-keys` volume). If the dialog can't be reached, deleting that file and restarting the app does the same.

**Switched on again,** what was left is caught up with: uploaded archives are unzipped, and directories are archived or not as the configurations say now. What users had started (a move, a download) was cancelled for good, and has to be started again.

An encrypted directory that is unzipped stays readable on the server's disk while the switch is off, also after the lock button was used.

## Keycloak

To disable the realm, the app logs in as the service account of its own client, which has the realm's `manage-realm` role. The realm file sets this up, and for a realm that was imported before, `keycloak/update-realm.sh` does (see [Deployment](deployment.md#a-realm-that-was-imported-before)). Or by hand: *Clients* → `notes-web` → *Capability config*: *Service accounts roles* on. Then, on its *Service accounts roles* tab, *Assign role* → filter by clients → `realm-management` `manage-realm`.

The same service account also keeps the [locked users](locked-users.md#keycloak), with `manage-users` and `view-users`.

Without it the kill switch still shuts the app down, and the log says that the realm could not be disabled.

`manage-realm` lets the app change the settings of the `notes` realm (not of the master realm). So someone who takes over the app could change them too.
