# The production frontend (ADR-0005): build the SPA with Node, serve it with nginx, which also proxies
# /api to the backend. Built by .github/workflows/deploy.yml (pushed to GHCR) or, from source, by
# deploy/docker-compose.build.yml.
FROM node:22.23.5-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
RUN npm run build

FROM nginx:1.30.8-alpine
# Where nginx sends /api (no trailing slash, so the path is kept) and the largest request body it accepts.
ENV BACKEND_URL=http://backend:8080 \
    CLIENT_MAX_BODY_SIZE=55m
COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY --from=build /app/dist /usr/share/nginx/html
