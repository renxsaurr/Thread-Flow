# Tenant B demo data seeder

This one-shot utility adds synthetic demo records to a Small-plan Tenant B database. By
default it targets the sample `TENANT-B` database. To seed an approved company assigned to
the Small/Tenant B hosting group, pass its tenant code:

```powershell
dotnet run --project scripts/SeedTenantBDemoData/SeedTenantBDemoData.csproj -- --tenant-code TF-EAD54681C2EE
```

It does not run the application, apply migrations, or write to the master database.

From the repository root, first preview the target and record counts:

```powershell
dotnet run --project scripts/SeedTenantBDemoData/SeedTenantBDemoData.csproj
```

Apply the records after reviewing the preview:

```powershell
dotnet run --project scripts/SeedTenantBDemoData/SeedTenantBDemoData.csproj -- --tenant-code TF-EAD54681C2EE --apply
```

The runner checks the master tenant mapping and the actual SQL database name, then wraps all
tenant inserts in one transaction. Stable IDs and an anchor sale make a second run a no-op.
Synthetic staff references intentionally have no matching master account; the UI will display
the generic “Staff account” label for those records.
