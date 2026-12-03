---
applyTo: "<component-path>/**"
---

# Instructions - Critical Rules (<component>, `<profile-id>`)

These rules add to `core.instructions.md` with stack-specific detail. They never relax a core rule.

## 🚨 MANDATORY RULES - NEVER VIOLATE THESE

### 1. Framework Version Compatibility
[Where versions live; APIs that differ across recent major versions]

### 2. Async / Concurrency
[How async works in this stack; what blocks or leaks; what's forbidden]

### 3. Security - Authentication & Authorization
[Default-deny setup, where identity comes from, resource-level authorization, input validation, injection risks specific to the data store]

### 4. Dates and Timestamps
[Types for timestamps and calendar dates, injectable clock, storage format]

### 5. Data Access (if the component owns data)
[Typed, bounded, indexed queries; migrations; concurrency]

### 6. Outbound Calls & Resilience (if the component calls others)
[Client creation, timeouts, retries, circuit breaker, error mapping]

### 7. Code Organization
[Feature or module layout; where business logic, data access, and HTTP details go]

### 8. Logging, Errors & Secrets
[Structured logging API, forbidden content, generic 5xx, secret sources]

## 🔍 Code Review Checklist

- ❌ [Violation]
