# Marketplace frontend

Next.js 16 app with the storefront, the seller workspace and the admin panel. Project overview: [root README](../README.md).

## Run locally

You need Node.js and the API running on `http://localhost:8080` (see the [root README](../README.md#quick-start)).

```bash
cp .env.example .env
npm ci
npm run dev
```

Open http://localhost:3000.

## Scripts

| Command | Purpose |
| --- | --- |
| `npm run dev` | Development server |
| `npm run build` / `npm start` | Production build and server |
| `npm run lint` | ESLint |
| `npm run test:e2e` | Playwright tests |
| `npm run storybook` | Component catalogue on port 6006 |

## Structure

```text
src/
  app/        routes
  features/   feature modules (catalog, cart, checkout, workspace, admin, ...)
  shared/     API client and common UI
tests/e2e/    Playwright tests
```
