# Copilot Instructions

## Project Guidelines
- For CtrlEat Aspire work, preserve service boundaries and API/auth contracts, keep legacy projects/tests and SQLite intact unless separately approved, inject distinct client secrets with per-resource Aspire parameters, and never switch/create branches automatically.
- For production Razor Pages OIDC behind Azure Container Apps, use an explicit Azure HTTPS ingress mode with a validated canonical HTTPS origin and strict host matching; do not trust arbitrary forwarded headers, but retain trusted-proxy configuration for other production hosting and preserve Development/Testing behavior.

## Testing Guidelines
- For EF Core provider-selection tests, do not assert DbContextOptionsExtensionInfo.ProviderName; construct the DbContext and assert context.Database.ProviderName or use EF provider-checking extensions.
- Avoid `exit $result` in PowerShell command sequences.