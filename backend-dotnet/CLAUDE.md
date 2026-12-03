# backend-dotnet (ASP.NET Core 8 + EF Core + JWT + SignalR)
- Keep endpoints aligned with `../contracts/openapi.yaml`.
- All endpoints (except `/health`, `/api/auth/register`, `/api/auth/login`, and HMAC-verified `/api/scans/{id}/complete`) require `[Authorize]`.
- Admin actions require `[Authorize(Roles = "Admin")]`.
- `TailorFitHub` derives `userId` and `role` from JWT claims in `OnConnectedAsync`.
- Run `dotnet test TailorFit.sln` after changes.

## Upgrading a database created before migrations
A local database created by `EnsureCreated()` has the tables but no `__EFMigrationsHistory`, so `Migrate()` fails. Local only: reset it with `docker compose down -v` (or drop the Postgres volume) and start again.

## Layout (modular monolith, see docs/standards/01-aspnet-core.md)
```
Program.cs                      host: wires building blocks and modules
BuildingBlocks/                 shared, knows no module
  Application/                  Result/Error, IObjectStorage
  Infrastructure/               TailorFitDbContext (applies each module's entity configurations), R2 storage
  Api/                          Error -> HTTP mapping, claim helpers
Modules/<Name>/
  Domain/                       entities and rules; no EF Core, no ASP.NET
  Application/                  one class per use case + the abstractions it needs
  Infrastructure/               EF configurations, repositories, external clients
  Contracts/                    request/response records and interfaces other modules may use
  Api/                          thin controllers: read the request, call a use case, map the result
  <Name>Module.cs               DI registration
Migrations/                     one shared migration history
Tests/Architecture/             fail the build on layer or module boundary violations
```
Modules today: Identity (users, auth, seeding), Measurement (scans), Notification (in-app, SignalR, FCM, email, device tokens), Support (tickets).

Adding a feature: put it in the owning module; add a use-case class in `Application/`, a repository method or client behind an interface, register both in `<Name>Module.cs`, and keep the controller to request/response mapping. Another module is reached only through its `Contracts/`.
