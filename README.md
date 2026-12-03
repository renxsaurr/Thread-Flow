# ThreadFlow

ThreadFlow is a multi-tenant ERP system with CRM capabilities, organized into the professor's four-project structure: Domain, Infrastructure, API, and Desktop.

## Projects

- `ThreadFlow.Domain` - business entities and rules
- `ThreadFlow.Infrastructure` - database contexts in `data`, plus separate Master and Tenant migrations
- `ThreadFlow.Api` - HTTP API, module workflows, and hosted background synchronization
- `ThreadFlow.WinForms` - Windows Forms user interface and shared theme

## Database plan

Each tenant has one business database containing both ERP and CRM data. A separate master database holds platform-level tenant and subscription information. Each tenant record stores the configuration-key names for its local and cloud SQL Server connections; actual endpoint values and credentials stay in backend configuration. Hosting groups provide defaults for newly approved tenants. The API uses `MasterErp` for the catalog and supports `TenantServerA`, `TenantServerB`, and `TenantServerC` for the local tenant databases, plus matching `TenantCloudServerA/B/C` keys for cloud. Set those keys with environment variables such as `ConnectionStrings__TenantServerB` when databases are hosted on separate servers. The checked-in local defaults keep all local aliases on the current SQL Server until separate servers are provisioned. Do not put cloud credentials in source-controlled settings.

See [docs/architecture.md](docs/architecture.md) for the current structure and decisions.
