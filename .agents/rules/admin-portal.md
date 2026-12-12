---
trigger: glob
globs: web-react/**
---

# web-react rules (Admin and Support portal)

Read `docs/standards/00-clean-code-solid.md`, `docs/standards/04-end-to-end.md` and `.agents/rules/design-tokens.md` before changing anything here.

- Vite + React + TypeScript. Design source: `assets/brand/tailorfit-ecosystem-design.html` (Admin screens).
- Every call goes through the authenticated API client; the portal never stores tokens in `localStorage` beyond what the existing auth code does.
- Colours from the `--tf-*` variables in `src/styles/brand.css`. Don't add raw hex values in `portal.css` or components; add a variable.
- Headings use Bodoni Moda, everything else Inter.
- Types for API payloads follow `contracts/openapi.yaml`. If a payload changes, the contract changes first, in the same PR.
- CI runs `npm install` and `npm run build` in `web-react/`. Run both before you push.
