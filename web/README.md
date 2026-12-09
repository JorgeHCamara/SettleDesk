# SettleDesk web

Angular 22 app (standalone components, signals, strict TypeScript). Screens arrive from Phase 1 on.

```sh
npm ci
npx ng serve            # http://localhost:4200
npx ng build
npx ng test --watch=false
```

Needs Node `^22.22.3` or `^24.15.0`. Without it, run `make web-build-docker` from the repo root.
