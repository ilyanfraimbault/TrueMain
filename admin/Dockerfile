FROM node:26-alpine AS deps
WORKDIR /app

COPY package.json ./
COPY package-lock.json ./
RUN npm ci

FROM deps AS build
WORKDIR /app

COPY --from=web layers/nitro /web/layers/nitro
COPY --from=web layers/common/tsconfig.json /web/layers/common/tsconfig.json
COPY --from=web layers/common/fonts.ts /web/layers/common/fonts.ts
COPY --from=web layers/common/public/fonts /web/layers/common/public/fonts
COPY --from=web layers/common/app/assets/css/theme.css /web/layers/common/app/assets/css/theme.css
COPY --from=web shared /web/shared
COPY . ./
RUN npm run build

FROM node:26-alpine AS runner
WORKDIR /app

ENV NODE_ENV=production
ENV NITRO_HOST=0.0.0.0
ENV NITRO_PORT=3000

COPY --from=build /app/.output ./.output

USER node

EXPOSE 3000

HEALTHCHECK --interval=30s --timeout=20s --start-period=180s --retries=10 \
    CMD wget --quiet --tries=1 --spider http://127.0.0.1:3000/ || exit 1

CMD ["node", ".output/server/index.mjs"]
