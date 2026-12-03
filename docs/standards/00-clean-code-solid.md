# Clean code and SOLID

Applies to C#, Dart, Python and TypeScript in this repo. The stack standards (01 to 05) say *where* code goes; this page says *how* it is written.

## SOLID

- **Single responsibility.** A class, widget or module has one reason to change. A controller maps HTTP to a use case; it does not also price an order or send email. Split a file when you can't describe it in one sentence without "and".
- **Open/closed.** Add behaviour by adding code, not by editing a growing `switch`. Example: each payment provider or notification channel implements one interface; adding Paystack Transfers doesn't edit the FCM sender.
- **Liskov substitution.** Any implementation of an interface must honour its contract, including errors and nulls. A fake repository in tests behaves like the real one.
- **Interface segregation.** Keep interfaces small and named for the caller's need (`IOrderReader`, `IOrderWriter`), not one `IOrderService` with 20 methods.
- **Dependency inversion.** Domain and application code depend on abstractions they own (`IPaymentGateway`, `AuthRepository`); infrastructure implements them and is wired in at the edge (DI in `Program.cs` / Riverpod providers).

## Clean code rules

- **Names say what, not how:** `IssueCompletionDate`, `measurementSetVersion`, `get_profile_usecase.dart`. No `Helper`, `Manager`, `Utils2`, `data`, `tmp`.
- **Small functions:** one level of abstraction each; aim for under ~30 lines. Return early instead of nesting.
- **No magic values:** money in kobo as `long` with a currency, statuses as enums, limits as named constants or config.
- **Make illegal states unrepresentable:** order state changes only through the state machine; value objects for money, measurements and coordinates validate themselves.
- **Fail loudly and safely:** validate at the boundary, throw specific errors, map them to Problem Details (API) or a typed failure (Flutter). Never swallow exceptions.
- **No duplication:** extract on the second real copy, not the first guess.
- **Comments explain why,** not what the code already says. Delete commented-out code.
- **Immutability by default:** C# `record` and `init`, Dart `final` and `const`, Python frozen dataclasses / Pydantic models.
- **Async all the way** where I/O happens; pass `CancellationToken` in C#.
- **Tests are code too:** Arrange / Act / Assert, one behaviour per test, descriptive names (`Accept_fails_when_order_is_not_paid`).

## Formatting and analysis (run before every PR)

| Stack | Commands |
|---|---|
| C# | `dotnet format`, `dotnet build`, `dotnet test` |
| Dart | `dart format .`, `flutter analyze`, `flutter test` |
| Python | `ruff check` / `ruff format` (once added), `pytest` |
| TypeScript | `npm run build` (type-check), lint once configured |

Report the commands you ran and their results in the PR. Never claim a check passed that you didn't run.
