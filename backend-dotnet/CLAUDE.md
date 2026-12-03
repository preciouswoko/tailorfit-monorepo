# backend-dotnet (ASP.NET Core 8 + EF Core + JWT + SignalR)
- Keep endpoints aligned with `../contracts/openapi.yaml`.
- All endpoints (except `/health`, `/api/auth/register`, `/api/auth/login`, and HMAC-verified `/api/scans/{id}/complete`) require `[Authorize]`.
- Admin actions require `[Authorize(Roles = "Admin")]`.
- `TailorFitHub` derives `userId` and `role` from JWT claims in `OnConnectedAsync`.
- Run `dotnet test TailorFit.sln` after changes.

## Upgrading a database created before migrations
A local database created by `EnsureCreated()` has the tables but no `__EFMigrationsHistory`, so `Migrate()` fails. Local only: reset it with `docker compose down -v` (or drop the Postgres volume) and start again.
