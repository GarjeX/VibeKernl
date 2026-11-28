---
name: modular-monolith-slice
description: Use when creating or modifying a backend vertical slice module under Modules/<Name> with WolverineFX, FluentValidation, and NetArchTest isolation.
---

# Modular Monolith Vertical Slice SOP

## 1. Standard Module Folder Layout

```text
backend/src/Modules/<ModuleName>/
├── Contracts/        # Public DTOs, integration events, and module query interfaces (only layer other modules may reference)
├── Domain/           # Entities, ValueObjects, DomainEvents, domain invariants (no EF/HTTP dependencies)
├── Application/      # Commands, Queries, Wolverine Handlers, FluentValidation validators
├── Infrastructure/   # EF Core DbContext / EntityConfigurations, Repositories, external adapters
└── Endpoints/        # ASP.NET Core Minimal API route groups mapped to ProblemDetails
```

## 2. Handler & Validation Pattern

- Every command/query has a dedicated `AbstractValidator<TCommand>`.
- Handlers return `Result<TResponse>` from `SaaS.SharedKernel`.
- Side-effects (emails, audit logs, cross-module notifications) publish integration events via Wolverine's `IMessageBus` inside the same PostgreSQL transaction (durable outbox).

```csharp
public sealed record CreateWidgetCommand(Guid OrganizationId, string Name);

public sealed class CreateWidgetValidator : AbstractValidator<CreateWidgetCommand>
{
    public CreateWidgetValidator()
    {
        RuleFor(x => x.OrganizationId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
    }
}
```

## 3. Endpoint Mapping & RFC 9457 ProblemDetails

- Group routes under `/api/v1/organizations/{organizationId:guid}/...`.
- Require authorization policy + tenant membership verification filter.
- Map `Result.Failure` to `Results.Problem(...)` (RFC 9457).

## 4. NetArchTest Boundary Rules

Update `SaaS.ArchitectureTests` whenever adding a module:
1. `Domain` must NOT depend on `Infrastructure`, `Endpoints`, or `Microsoft.EntityFrameworkCore`.
2. Module `A` must NOT depend on Module `B`'s `Domain`, `Application`, `Infrastructure`, or `Endpoints` namespaces (only `Modules.<B>.Contracts` and `SaaS.SharedKernel`).
