FROM node:24-bookworm-slim AS compilacion
WORKDIR /src
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY angular.json tsconfig*.json ./
COPY src/ ./src/
RUN npm run build

FROM nginx:stable-alpine
COPY nginx.demo.conf /etc/nginx/conf.d/default.conf
COPY --from=compilacion /src/dist/agromar/browser/ /usr/share/nginx/html/
