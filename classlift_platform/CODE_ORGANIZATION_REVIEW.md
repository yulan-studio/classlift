# ClassLift Billing Code Organization Review

## Purpose

This document records the current file arrangement and identifies a safe path
to make the application easier to understand and maintain. It is an analysis
document only. No files should be moved until the proposed boundaries are
reviewed and the current tests are rebuilt around the active billing flows.

## Current high level layout

```text
Billing/
├── Controllers/       MVC endpoints and webhook endpoints
├── Data/              EF Core context and persistence configuration
├── Models/            Persisted entities and domain records
├── ViewModels/        Data shaped for MVC/Razor views
├── Services/
│   ├── Billing/       Local billing rules and workflows
│   ├── Integrations/  Stripe and OpenAI integrations
│   ├── Jobs/          Background jobs
│   ├── Notifications/ Email, SMS, and webhook notifications
│   └── Provisioning/  Organizations, tenants, and database setup
├── Views/             MVC Razor views grouped by controller
├── Migrations/        EF Core migration history and model snapshot
├── Configuration/     Options and external service settings
├── Constants/         Shared keys and authorization constants
├── Interfaces/        Infrastructure contracts
├── Filters/           MVC filters
├── TenantScripts/     SQL scripts for tenant databases
└── wwwroot/           Shared frontend assets
```

## Controllers

### Account and application entry points

| Controller | Current responsibility | Assessment |
|---|---|---|
| `AccountController` | Login, logout, and access denied | Clear and appropriately scoped |
| `HomeController` | Public or default home page | Small; keep unless no route uses it |
| `DashboardController` | ClassLift administrator dashboard | Clear, but dashboard queries may grow over time |
| `AiTestController` | AI test or diagnostic endpoints | Looks like development/support code; verify whether it is still needed |
| `TenantTestController` | Tenant diagnostic endpoints | Looks like development/support code; verify before production use |

### Organization and plan management

| Controller | Current responsibility | Assessment |
|---|---|---|
| `OrganizationsController` | ClassLift administrator organization CRUD and review | Clear; may become large as organization operations grow |
| `OrganizationAdminsController` | Assign and manage organization administrators | Clear and appropriately scoped |
| `OrganizationPortalController` | Organization administrator billing portal, Plan page, invoices, and cancellation actions | The largest mixed-responsibility controller; highest-priority future cleanup candidate |
| `OrganizationAddOnController` | Add-on API status and checkout endpoints | Clear API boundary |
| `OrganizationAddOnPageController` | Add-on pages | Clear page boundary |
| `PlansController` | ClassLift administrator Plan management | Clear |
| `FeatureAccessController` | Organization feature access page | Clear |
| `FeatureAccessAdminController` | ClassLift administrator feature access management | Clear, although the two feature-access controllers should be documented as separate admin and organization roles |

### Billing operations

| Controller | Current responsibility | Assessment |
|---|---|---|
| `InvoicesController` | ClassLift administrator invoice management | Clear |
| `PaymentsController` | ClassLift administrator payment management | Clear |
| `BillingController` | Billing job or billing operation endpoints | Review whether this overlaps with `BillingRunsController` |
| `BillingRunsController` | Billing run history and operations | Potential naming overlap with `BillingController` |
| `DunningController` | Dunning and overdue invoice operations | Clear |
| `SubscriptionEventsController` | Subscription event history | Clear |
| `SubscriptionsController` | Subscription administration | Review overlap with `OrganizationPortalController` and `OrganizationsController` |

### Webhooks

| Controller | Current responsibility | Assessment |
|---|---|---|
| `StripeWebhookController` | Stripe checkout, invoice, and subscription webhooks | Important integration boundary; keep separate from MVC billing pages |
| `OpenAIWebhookController` | OpenAI webhook endpoint | Keep separate from billing controllers |
| `RailwayWebhookController` | Railway deployment or provisioning webhook endpoint | Keep separate from billing controllers |

## Services

### Billing services

| Service | Current responsibility | Assessment |
|---|---|---|
| `OrganizationService` | Organization subscription cancellation, add-on cancellation, and organization lifecycle | Mixed organization and subscription workflows; future split candidate |
| `InvoiceService` | Local invoice creation and invoice-related operations | Appropriate boundary |
| `PaymentService` | Local payment recording and payment rules | Appropriate boundary |
| `BillingRunService` | Recurring billing runs | Appropriate boundary |
| `DunningService` | Overdue payment handling | Appropriate boundary |
| `FeatureAccessService` | Effective organization feature access | Appropriate boundary |
| `PromotionService` | Promotion rules | Appropriate boundary |
| `RefundService` | Refund operations | Appropriate boundary |

### Integration services

| Service | Current responsibility | Assessment |
|---|---|---|
| `StripeService` | Stripe checkout, subscriptions, invoices, payments, and webhook synchronization | Very large responsibility; highest-priority future service split, but only after workflow tests exist |
| `OpenAIService` | OpenAI integration | Separate and clear |

### Provisioning services

These services cover organization signup, tenant database creation, tenant schema,
tenant identity, tenant seed data, connection creation, and cleanup. They are
logically related and should remain grouped under `Provisioning`.

## Main organization issues

The current layout is not fundamentally wrong. The main difficulty is that some
files have grown across multiple responsibilities rather than that every folder
is misplaced.

The most important areas are:

1. `OrganizationPortalController` combines many organization-admin pages and
   billing actions.
2. `OrganizationService` combines organization lifecycle actions with Plan and
   Add-on cancellation workflows.
3. `StripeService` combines outbound Stripe API calls with inbound webhook
   reconciliation and local invoice/payment synchronization.
4. `BillingController` and `BillingRunsController` may overlap in naming and
   purpose.
5. `SubscriptionsController` may overlap with organization subscription actions.
6. `AiTestController` and `TenantTestController` should be verified as
   development-only or support-only endpoints.

## Recommended target arrangement

Do not move files immediately. The safest future target is feature-oriented
grouping inside the existing MVC structure:

```text
Controllers/
├── Admin/
├── Organization/
├── Billing/
└── Webhooks/

Services/
├── Billing/
├── Integrations/Stripe/
├── Provisioning/
└── Notifications/
```

This target should be implemented only after namespaces, routes, view discovery,
dependency injection, and tests are ready. A namespace or folder move can break
MVC view lookup, routing, migration discovery, or service registration even when
the code itself still compiles.

## Safe step-by-step recommendation

### Step 1 Current baseline

Keep the current structure document and this review. Confirm the application
builds and record the current test baseline.

### Step 2 Remove only confirmed unused development endpoints

Review `AiTestController` and `TenantTestController`. Disable or remove them only
after confirming they are not used by deployment checks, support workflows, or
external callers.

### Step 3 Clarify controller boundaries without moving files

Document which actions belong to administrator, organization administrator, API,
and webhook roles. This can be done with comments and route conventions first.

### Step 4 Split the largest service by behavior

After tests exist, split `StripeService` into narrowly defined services such as:

- `StripeCheckoutService`
- `StripeSubscriptionService`
- `StripeInvoiceService`
- `StripeWebhookService`

Keep the public behavior and Stripe Subscription IDs unchanged.

### Step 5 Split `OrganizationPortalController`

Only after the billing workflows are covered, separate page concerns from
subscription actions and invoice display. Preserve routes while moving action
implementations behind services.

### Step 6 Move folders last

Folder and namespace changes should be the final step, performed in small batches
with a build, route check, migration check, and targeted test run after each batch.

## Recommendation

The application does not need a wholesale rearrangement immediately. The highest
value improvement is to make the boundaries around `StripeService`,
`OrganizationPortalController`, and the webhook flow clearer. Those areas affect
payments and subscriptions, so they should be reorganized only after the new
test baseline covers their current behavior.
