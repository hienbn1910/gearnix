---
status: accepted
---

# One origin for both frontends and the API

The auth cookie is `SameSite=Strict` (ADR 0004), and the API grants no cross-origin access, which the CSRF protection depends on (ADR 0006). So the browser must load each frontend from the same origin as the API. We serve everything from one origin:

- **Development:** each Vite dev server proxies `/api` to the local API. The browser only talks to the dev server.
- **Deployment (W5-03):** one hostname. The storefront is at `/`, the admin app at `/admin/`, and the API at `/api/`. Caddy routes the paths.

The admin app is built with the base path `/admin/` from the start, so it works unchanged behind that route.

## Considered Options

- **CORS with credentials.** The API would allow the frontend origins and accept cookies from them. This weakens ADR 0006, because its custom-header layer relies on the API refusing cross-origin requests. It also forces `SameSite=None` or `Lax` once the hosts differ, and adds preflight requests.
- **A separate subdomain per app** (`shop.…`, `admin.…`, `api.…`). These are same-site but not same-origin, so they still need CORS for the API. They also need extra DNS entries and certificates.
- **One origin, routed by path (chosen).** There is no CORS, the cookie keeps `SameSite=Strict`, and the setup matches between development and deployment.

## Consequences

- **Both apps share one session.** A user signed in on the storefront is also signed in on the admin app. Every admin page relies on the server's role checks, not on the app being separate.
- **API paths must stay under `/api/`**, and frontend routes must never start with `/api`, so the routing stays unambiguous.
- **The admin app always uses `/admin/` URLs**, including in development.
- **Moving an app to its own host later** would mean revisiting ADR 0004 and ADR 0006.
