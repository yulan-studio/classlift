# ClassLift Billing Code Structure

## Purpose

This document describes the current structure of the Billing application. It is
a reference for incremental cleanup. The first cleanup step does not move files
or change application behavior.

## Main application

```text
Billing/
├── Configuration/       Application and Stripe configuration objects
├── Constants/            Shared constants and authorization identifiers
├── Controllers/         HTTP endpoints and MVC request orchestration
├── Data/                EF Core DbContext and database configuration
├── Filters/             MVC filters
├── Interfaces/          Service and infrastructure contracts
├── Migrations/          EF Core database migrations and model snapshot
├── Models/              Database entities and domain records
├── Pages/               Razor Pages and shared page layout
├── Services/
│   ├── Billing/         Billing, invoice, payment, and organization rules
│   ├── Integrations/    Stripe and external integration code
│   ├── Jobs/            Background billing and scheduled jobs
│   ├── Notifications/   Notification services
│   ├── Provisioning/    Tenant and database provisioning
│   └── ...              Other application services
├── TenantScripts/       SQL scripts for tenant databases
├── ViewModels/          MVC/Razor view-specific data models
├── Views/               MVC Razor views grouped by controller/page area
└── wwwroot/             CSS, JavaScript, and frontend libraries
```

## Responsibility guidelines

- Controllers should coordinate requests, authorization, validation, service
  calls, and responses. Business rules should live in services.
- `Services/Billing` owns application billing rules and local persistence
  workflows.
- `Services/Integrations` owns Stripe API calls and webhook translation.
- `Models` should represent persisted data; `ViewModels` should represent data
  needed by a specific page or form.
- `Data` and `Migrations` define the EF Core persistence boundary.
- `Views` should contain presentation logic only. Reusable presentation pieces
  can later be extracted into partial views.
- `wwwroot/css/site.css` is the shared styling location. New page-specific
  styling should be added there or in a clearly scoped stylesheet.

## Current verification baseline

Checked on 2026-11-30:

- `dotnet build Billing --no-restore`: succeeds with two existing nullable
  reference warnings.
- EF Core recognizes the migration
  `20261130180200_AllowMultipleInvoicesPerBillingPeriod`.
- EF Core could not determine which migrations are applied because the current
  local database connection reports an empty database name on `localhost:3306`.
  No database migration was applied during this check.
- No files were moved and no runtime behavior was intentionally changed by this
  documentation step.

## Safe cleanup order

1. Keep this structure document and update it when boundaries change.
2. Move repeated CSS into the shared stylesheet.
3. Extract repeated Razor markup into partial views.
4. Reduce controller business logic by moving one workflow at a time into
   services.
5. Split large services only after tests cover the affected workflows.
6. Move files or namespaces only after each previous step builds and passes its
   targeted verification.
