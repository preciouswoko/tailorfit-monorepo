# TailorFit engineering standards

Every change in this repo, by any person or coding agent (Claude Code, Google Antigravity, OpenCode), follows these documents. Read this page and the standard for the stack you are touching **before** writing or reviewing code. For work that crosses stacks, read 04 as well.

| Doc | Applies to |
|-----|-----------|
| [00 Clean code and SOLID](00-clean-code-solid.md) | All code, every stack |
| [01 ASP.NET Core](01-aspnet-core.md) | `backend-dotnet/` |
| [02 Python AI and processing](02-python-ai.md) | `services-python/` |
| [03 Microservices](03-microservices.md) | Any proposal to split a service out of the backend |
| [04 End-to-end architecture](04-end-to-end.md) | Cross-stack features, contracts, deployment |
| [05 Flutter](05-flutter.md) | `mobile-flutter/` |

## How the standards apply to this repo today

The standards describe the target. The repo started before them, so some parts don't match yet. These gaps are known and are closed by planned tasks; don't "fix" them inside an unrelated task.

| Standard says | Repo today | Closed by |
|---|---|---|
| Backend modules as separate projects per layer | Modular monolith in **one project**: each module is a folder with Domain / Application / Infrastructure / Contracts / Api, and architecture tests enforce the boundaries (T02d) | Split a module into its own projects when it needs independent deployment, scaling or ownership |
| Flutter is feature-first with data / domain / presentation layers, GoRouter, Dio | A few files in `lib/services`, `lib/theme`, `lib/widgets` | Planner task T05 (Flutter foundation) builds the structure from 05 |
| Python AI service uses FastAPI | Modal web endpoint in `modal_body_scan.py` | Keep Modal as the host. Modal serves FastAPI apps (`@modal.asgi_app`), so new Python endpoints use FastAPI + Pydantic inside Modal |
| Decisions recorded as ADRs | None yet | Add to [`docs/adr/`](../adr/README.md) before the task that needs the decision |

Already decided by the existing repo (record as ADRs when first touched): ASP.NET Core 8, PostgreSQL, Redis, React + Vite admin portal, Flutter with Riverpod, Cloudflare R2 object storage, Firebase Cloud Messaging, Resend email, Modal for AI jobs.

## Review checklist (every PR)

The reviewing agent checks, and the PR template asks for, each of these:

1. **Right place:** code sits in the owning module/feature and the correct layer; no business logic in controllers, widgets, EF entities or Modal handlers.
2. **Dependencies point inward:** Domain depends on nothing; no circular references; other modules are used only through their public contracts.
3. **SOLID and clean code:** see doc 00. Small focused classes and functions, clear names, no duplication, no dead code or debug prints.
4. **Contracts:** API payload changes are in `contracts/openapi.yaml`; DTOs, never entities, cross the API boundary.
5. **Security:** auth and role checks on every endpoint; ownership checked server-side; no secrets, tokens, measurements or personal data in logs.
6. **Tests:** new behaviour has tests at the right level; the agent reports the commands it actually ran.
7. **Standard conflicts:** any deviation is explained in the PR and approved by Precious (or recorded as an ADR), never silent.
