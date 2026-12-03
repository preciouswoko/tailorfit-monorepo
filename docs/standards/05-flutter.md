# Flutter Development Standard --- Architecture and Project Structure

**Purpose:** This document is the persistent development instruction for
any AI coding assistant working on this Flutter project. Follow it for
all new features, refactoring, code generation, and reviews unless the
project owner explicitly approves a change.

## 1. Non-negotiable development principles

-   Use a scalable, maintainable, feature-oriented Flutter architecture.
-   Keep presentation, business rules, data access, and shared
    infrastructure separate.
-   Prefer clear, small, testable components over large files or tightly
    coupled code.
-   Reuse existing project conventions. Inspect the repository before
    creating or moving files.
-   Do not invent API endpoints, DTO fields, database schemas, or
    business requirements.
-   Do not rewrite unrelated modules or introduce dependencies without
    explaining the need.
-   Keep secrets, private keys, and credentials out of source control
    and client code.
-   Deliver complete, compilable code---not pseudocode or unexplained
    placeholders.
-   Preserve existing behavior unless a change is explicitly requested.

## 2. Standard project structure

Use this structure as the target. Adapt only when the existing
repository or a documented requirement justifies a difference.

``` text
root_app/
├── android/
├── ios/
├── web/                         # If web is supported
├── assets/
│   ├── images/
│   ├── icons/
│   ├── fonts/
│   ├── animations/
│   └── 3d_models/               # GLB/glTF assets, when needed
├── lib/
│   ├── main.dart                # Application entry point
│   ├── app/
│   │   ├── app.dart             # MaterialApp/CupertinoApp setup
│   │   ├── router/
│   │   │   └── app_router.dart  # Route definitions
│   │   └── bootstrap.dart       # Startup and dependency initialization
│   ├── core/
│   │   ├── config/              # Environment and app configuration
│   │   ├── constants/           # App-wide constants
│   │   ├── errors/              # Exceptions and failure types
│   │   ├── network/             # API client, interceptors, connectivity
│   │   ├── storage/             # Shared secure/local storage adapters
│   │   ├── utils/               # Pure, broadly reusable utilities
│   │   └── extensions/           # Dart extensions
│   ├── shared/
│   │   ├── widgets/             # Reusable app-wide UI components
│   │   ├── dialogs/
│   │   ├── buttons/
│   │   ├── inputs/
│   │   └── themes/
│   │       ├── app_theme.dart
│   │       ├── app_colors.dart
│   │       └── app_text_styles.dart
│   └── features/
│       └── feature_name/
│           ├── data/
│           │   ├── datasources/
│           │   │   ├── feature_remote_datasource.dart
│           │   │   └── feature_local_datasource.dart
│           │   ├── models/       # API/local serialization models
│           │   └── repositories/  # Repository implementations
│           ├── domain/
│           │   ├── entities/     # Business objects
│           │   ├── repositories/ # Repository contracts
│           │   └── usecases/     # Feature business actions
│           └── presentation/
│               ├── pages/        # Route-level screens
│               ├── widgets/      # Feature-specific widgets
│               └── state/        # Controllers/providers/notifiers
├── test/
│   ├── core/
│   ├── features/
│   │   └── feature_name/
│   │       ├── data/
│   │       ├── domain/
│   │       └── presentation/
│   └── test_helpers/
├── integration_test/
├── pubspec.yaml
├── analysis_options.yaml
└── README.md
```

## 3. Layer responsibilities

### Core

Contains cross-feature infrastructure and shared technical concerns:
configuration, networking, error types, storage abstractions, constants,
and general utilities. Core must not contain feature-specific business
rules.

### Shared

Contains reusable presentation elements and design-system assets used by
multiple features. Keep widgets generic; feature-specific UI belongs
inside that feature.

### Data

Responsible for obtaining, storing, and translating data.

-   **Data sources:** communicate with APIs, databases, files, or device
    services.
-   **Models:** represent serialized data and map to domain entities
    where needed.
-   **Repository implementations:** implement domain repository
    contracts and coordinate data sources.

Data must not depend on presentation widgets.

### Domain

Contains the application's business rules and is independent of Flutter
UI and external data libraries.

-   **Entities:** core business objects.
-   **Repository contracts:** abstract data operations.
-   **Use cases:** meaningful business actions when they add clarity.

Do not add empty or ceremonial use-case classes for simple operations.
Keep the domain pure Dart where practical.

### Presentation

Contains screens, widgets, navigation-facing UI, and feature state.

-   Pages/screens compose the UI.
-   Widgets are small and reusable within the feature.
-   State controllers/providers manage UI state and call domain or
    repository abstractions.

Widgets should not make direct database calls or contain complex
business logic.

## 4. Dependency direction

Follow this dependency rule:

``` text
Presentation  ───────►  Domain
Data         ───────►  Domain
Core         ◄────── shared infrastructure used by layers
```

The **Domain layer must not depend on Data or Presentation**.
Presentation should use domain contracts/use cases, not concrete data
sources. Data implements domain repository contracts.

Avoid circular dependencies. If two modules need each other, reconsider
the boundaries.

## 5. State management, navigation, and packages

-   Use the state-management solution already adopted by the repository.
    If starting fresh, use **Riverpod** unless the project owner selects
    another option.
-   Use **GoRouter** for declarative navigation when appropriate.
-   Use a centralized API client (for example, Dio) with configured base
    URL, timeouts, and consistent error handling.
-   Use secure storage for tokens and sensitive values. Use ordinary
    preferences only for non-sensitive settings.
-   Use code-generation packages only when they provide clear value and
    are configured consistently.
-   Check package compatibility and maintenance status before adding or
    upgrading packages.
-   Keep package versions controlled by the project's dependency
    strategy; do not casually upgrade all dependencies.

## 6. Naming and file conventions

-   Use `snake_case.dart` for Dart filenames.
-   Use descriptive class names in `PascalCase`.
-   Use `camelCase` for variables, methods, and parameters.
-   Name files by responsibility, such as `login_page.dart`,
    `auth_repository.dart`, and `get_profile_usecase.dart`.
-   Avoid vague names such as `common.dart`, `helpers2.dart`, or
    `manager.dart`.
-   One primary class per file is preferred; small tightly related
    declarations may share a file.
-   Do not create duplicate theme, routing, navigation, or
    state-management files.

## 7. UI and component standards

-   Follow Material 3 and the project's approved design system.
-   Centralize colors, typography, spacing, and theme configuration.
-   Build shared buttons, inputs, dialogs, and loading/error/empty
    states in `shared/widgets` only when they are genuinely shared.
-   Keep feature-specific components inside
    `features/<feature>/presentation/widgets`.
-   Support responsive layouts and accessibility, including readable
    contrast, semantic labels, and sensible touch targets.
-   Handle loading, success, empty, and failure states for asynchronous
    screens.
-   Avoid giant widgets; extract meaningful components.
-   Use `const` constructors where applicable and avoid unnecessary
    rebuilds.

## 8. API, security, and error handling

-   Use environment/configuration values for API base URLs; never
    hardcode secrets.
-   Define request and response models from the actual API contract.
-   Centralize authentication headers and token refresh behavior where
    supported.
-   Handle network errors, timeouts, unauthorized responses, and server
    errors consistently.
-   Never log passwords, PINs, access tokens, private data, or full
    sensitive request bodies.
-   Do not assume client-side checks provide security; enforce
    authorization on the backend.
-   Keep backend business rules and secret-bearing operations on the
    server.

## 9. Testing standard

Add tests alongside each feature:

-   **Unit tests:** domain logic, use cases, validators, and state
    logic.
-   **Data/repository tests:** mapping, data-source behavior, and
    failure handling.
-   **Widget tests:** important UI states and interactions.
-   **Integration tests:** critical end-to-end flows.

Use mocks/fakes and test helpers where appropriate. Tests must not
require production credentials or real customer data.

## 10. AI assistant workflow --- follow for every task

Before editing:

1.  Inspect the existing folder structure and relevant files.
2.  Identify the feature and its layer boundaries.
3.  Check existing conventions, packages, routes, and state management.
4.  Confirm the requirement and any API contract; identify unknowns
    rather than guessing.
5.  Present a brief implementation plan for substantial changes.

While implementing:

1.  Make the smallest coherent change.
2.  Put every file in the correct layer and feature.
3.  Reuse existing components and services.
4.  Keep code consistent with neighboring files.
5.  Update tests and documentation when relevant.
6.  Do not leave dead code, debug prints, or temporary secrets.

After implementing:

1.  Run `dart format .`.
2.  Run `flutter analyze`.
3.  Run relevant tests with `flutter test`.
4.  Run platform/build checks when the environment supports them.
5.  Report exactly what was changed, checks that passed, checks not run,
    and any remaining issues.

If a command fails, investigate and fix the cause where possible. Never
claim a test or build passed unless it was actually run successfully.

## 11. Optional capabilities

Add these only when the product requires them:

-   **3D viewing:** isolate rendering in a feature/service, use
    supported 3D asset formats such as GLB/glTF, and verify
    package/platform compatibility.
-   **Python backend:** communicate through documented HTTPS REST APIs
    or WebSockets. Flutter does not run backend Python business logic
    directly.
-   **Offline support:** define cache/local persistence and
    synchronization behavior explicitly.
-   **AI features:** keep model inference, credentials, and sensitive
    processing on a secure backend unless a suitable on-device model is
    intentionally selected.

## 12. Definition of done

A task is complete only when:

-   The implementation meets the requested behavior.
-   Files follow the agreed architecture.
-   Code is formatted and analyzer issues are addressed.
-   Relevant tests are added and run, or limitations are clearly
    reported.
-   No secrets or sensitive logs are introduced.
-   The response includes a concise change summary and exact
    verification results.

**Instruction to the AI:** Treat this document as the project's default
Flutter architecture and engineering standard. Follow it consistently
across future development sessions. If a requirement conflicts with this
standard, explain the conflict and request or document an explicit
decision rather than silently changing the architecture.
