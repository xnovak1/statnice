# nginx frontend container proxies `/api` to an internal backend

The frontend runs in its own nginx container that serves the built SPA and proxies `/api` to the backend over the internal Docker network; it is the only service exposed by Coolify. The backend, Postgres and Gotenberg are not reachable from the internet. This keeps one origin (no CORS, simple same-site admin cookie) instead of a public API subdomain; nginx must disable response buffering on the SSE chat endpoint so answers stream.
