# web-react (Admin & Support Portal)
- Built with Vite + React 18 + TypeScript + JWT-authenticated SignalR (`useTailorFitRealtime.ts`).
- Brand palette (`src/styles/brand.css`): Oxblood `#4A1424`, Ivory `#F6EFE4`, Champagne `#D9BC82`, Gold `#A47E3B`.
- Always use `<RingTLoader />` for loading states.
- Full visual prototype reference: `../assets/brand/tailorfit-ecosystem-design.html`.
- `/w/:shareToken` is the one public page: a customer's shared wishlist, where anyone can pay without an account. It sits outside `AuthProvider` and must never load admin code or data.
