# Production image: Angular build served by Caddy.
# Runtime settings: WEB_HOST (host name for automatic HTTPS; empty or ":80" = plain HTTP)
# and GOOGLE_CLIENT_ID (public Google OAuth client id, written to /runtime-config.js at start).

# Stage 1: build. Keep the Node version equal to .nvmrc (24.16.0).
FROM node:24.16.0-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build

# Stage 2: serve.
FROM caddy:2.11.4-alpine
COPY docker/Caddyfile /etc/caddy/Caddyfile
COPY docker/entrypoint.sh /usr/local/bin/entrypoint.sh
COPY --from=build /app/dist/happymeal/browser /srv
RUN chmod +x /usr/local/bin/entrypoint.sh && caddy validate --config /etc/caddy/Caddyfile --adapter caddyfile

# 80/443 serve the site; certificates are persisted under /data (declared by the base image).
EXPOSE 80 443
# Internal-only listener (not published) answered by Caddy itself; works in HTTP and HTTPS mode.
HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
  CMD wget -q -O /dev/null http://127.0.0.1:8081/healthz || exit 1
ENTRYPOINT ["/usr/local/bin/entrypoint.sh"]
CMD ["caddy", "run", "--config", "/etc/caddy/Caddyfile", "--adapter", "caddyfile"]
