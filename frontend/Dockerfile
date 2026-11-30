# Web (React Router, SSR) для Docker Compose. Контекст сборки — frontend/.
FROM node:26-alpine AS development-dependencies-env
ARG NPM_NODE_OPTIONS=""
COPY . /app
WORKDIR /app
RUN NODE_OPTIONS="$NPM_NODE_OPTIONS" npm ci

FROM node:26-alpine AS production-dependencies-env
ARG NPM_NODE_OPTIONS=""
COPY ./package.json package-lock.json /app/
WORKDIR /app
RUN NODE_OPTIONS="$NPM_NODE_OPTIONS" npm ci --omit=dev

FROM node:26-alpine AS build-env
COPY . /app/
COPY --from=development-dependencies-env /app/node_modules /app/node_modules
WORKDIR /app
RUN npm run build

FROM node:26-alpine
ENV NODE_ENV=production
COPY ./package.json package-lock.json /app/
COPY --from=production-dependencies-env /app/node_modules /app/node_modules
COPY --from=build-env /app/build /app/build
WORKDIR /app
USER node
EXPOSE 3000
CMD ["npm", "run", "start"]
