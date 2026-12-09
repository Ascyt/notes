# Locked users

An admin can lock a user who isn't an admin. A locked user can still read everything they may read otherwise, and see the history they may see, but they can't change anything: no saving, editing live, creating, uploading, copying or moving into a place, renaming, deleting, or zipping archived folders. Their pages mark them as locked next to their name.

## Locking and unlocking

In the app: the button of the open tabs in the navbar → the user's group → **Lock** (or **Unlock**). Only users who have a page open are listed there. The user's open pages are told right away, and offer to load again, which shows the page as it is for them now. A live edit or save they make after that is refused.

In Keycloak: the user has the realm role `locked`, given directly (*Users* → the user → *Role mapping* → *Assign role* → `locked`), not through a group. The app reads who has it at startup and again every minute, so a change made there holds within a minute. That is also how to unlock a user who has no page open. Admins can't be locked: the role does nothing for them.

If Keycloak can't be reached when someone is locked or unlocked, the change still holds in the app, but only until it restarts. The admin who made it is told, and the log says why: a service account that is off or lacks a role is named there, with the script that sets it up.

## Keycloak

The app keeps the locks as the realm role `locked`, through the service account of its own client (the same as the [kill switch](kill-switch.md#keycloak)). It needs `manage-users` and `view-users` on top of `manage-realm`. The realm file sets this up, and for a realm that was imported before, `keycloak/update-realm.sh` does (see [Deployment](deployment.md#a-realm-that-was-imported-before)). Or by hand: *Clients* → `notes-web` → *Settings* → *Capability config*: *Service accounts roles* on, and *Save* (the tab below only shows then). Then *Service accounts roles* tab → *Assign role* → filter by clients → `realm-management` `manage-users` and `view-users`. The role `locked` is made by the app the first time someone is locked, if the realm doesn't have it yet.

`manage-users` lets the app change the users of the `notes` realm (their roles, passwords, sessions). So someone who takes over the app could change them too.
