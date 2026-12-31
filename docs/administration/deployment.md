# Deployment

The stack in `compose.yaml` is: the app, Keycloak (+ Postgres), Caddy and `cloudflared`. Visitors reach it over HTTPS through a Cloudflare tunnel, so the machine needs no public IP and no open port.

```
browser --HTTPS--> Cloudflare --tunnel--> cloudflared --> caddy --> notes     (NOTES_HOST)
                                                                \-> keycloak  (AUTH_HOST, only /realms/notes and /resources)
```

## One-time setup

1. **Cloudflare tunnel:** the domain is on Cloudflare, with a tunnel (Zero Trust > Networks > Tunnels > Cloudflared > Docker). Its token is needed in step 3.
2. **Hostnames:** the tunnel gets two public hostnames, both with service `HTTP` and URL `caddy:80`: the one of the app (e.g. `notes.example.com`) and the one of Keycloak (e.g. `auth.example.com`). Cloudflare creates their DNS records.
3. **Settings:** `.env.example` is copied to `.env` and filled in (`NOTES_HOST`, `AUTH_HOST`, `CLOUDFLARE_TUNNEL_TOKEN`, secrets). What only this site has beyond that, such as [bridges](bridges.md) and the folders they need, goes into `compose.override.yaml` (from `compose.override.example.yaml`). Neither file is part of the repository.
4. **Start:** `docker compose up -d --build`
5. **Keycloak's admin console** is not reachable through the proxy, only at <http://localhost:8080/admin> on the host. Because the public hostname is fixed, the master realm needs to use the local address once (the console would otherwise load parts of itself from the blocked public URL):

   ```bash
   docker compose exec keycloak /opt/keycloak/bin/kcadm.sh config credentials --server http://localhost:8080 --realm master --user <KEYCLOAK_ADMIN_USER>
   docker compose exec keycloak /opt/keycloak/bin/kcadm.sh update realms/master -s attributes.frontendUrl=http://localhost:8080
   ```
6. **The first admin:** in the `notes` realm, a user is created, given the `admin` realm role and a password.

Who may see and change what is configured per directory, by admins, in the app (the gear button): see [Permissions](permissions.md).

## A realm that was imported before

The realm file (`keycloak/notes-realm.json`) is only imported when the realm does not exist yet. What it has gained since has to be added to the realm.

The service account of the app (for the [kill switch](kill-switch.md) and [locking users](locked-users.md)) and the role of locked users are set up by a script, which changes nothing that is already set, so it can be run again after every update:

```bash
docker compose up -d keycloak    # once, so that Keycloak has the script (compose.yaml mounts it)
docker compose exec keycloak bash /opt/keycloak/update-realm.sh
```

It logs in as the admin from `.env` (`KEYCLOAK_ADMIN_USER`), and asks for another admin of the master realm if that one doesn't work. Whether it is needed shows in the app's log at startup: a missing service account or role is named there, with this script.

The rest is set by hand in the admin console:

- The redirect URIs of the `notes-web` client: `https://<NOTES_HOST>/signin-oidc` as a valid redirect URI and `https://<NOTES_HOST>/signout-callback-oidc` as a valid post logout redirect URI.
- The groups mapper and the access token lifespan: see [Permissions](permissions.md#keycloak).
- The session lifetimes and "Remember me": see [Sessions](sessions.md#keycloak).

## While the app starts

Before the app answers its first request it gets the entries ready: it commits what changed while it didn't run to the [history](history.md), migrates configuration files and reads the titles. With many entries on a slow disk that takes minutes. Until then every address shows a page that says that the app is starting and what it is doing, with the status 503. The page loads what was asked for by itself once the app is there.

The page is shown to everyone, as nobody can be logged in yet. It says only the title of the site and the step, nothing of the entries. The setting `StartingPage` set to `false` (`StartingPage=false` in the environment) switches it off.

The log says the same steps, with how long each took: `docker compose logs notes`.

## Running it

- **Updates:** `docker compose up -d --build` builds the app again with the newest .NET images of its version (`pull: true` in `compose.yaml`), which is how security fixes of .NET get in: also worth doing now and then without a new version of the app. `docker compose exec notes dotnet --list-runtimes` shows which one runs.
- The entries live in `NOTES_DIR` (default `./data/notes`). On Linux the folder must be writable by uid 1654.
- A backup consists of `NOTES_DIR` and the `keycloak-db-data` volume (`docker compose exec keycloak-db pg_dump -U keycloak keycloak`). The data directory holds everything of the app besides the logins: the entries, their configuration, and the app's own data in `_`, their [history](history.md) among it. The physical folder of each [bridge](bridges.md) is part of the backup too, as it is not inside the data directory.
- Anything but the `notes` realm on `AUTH_HOST` answers 404 in Caddy. Cloudflare rules (WAF, rate limiting) add to that and are not part of this repository.
