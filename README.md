# Workflow Service Desk

A secure internal workflow application for Work Completion Forms (WCFs) and invoice approvals. It replaces email approval threads with searchable tickets, controlled transitions, department-aware access, manager decisions, protected attachments, notifications, reporting, and an immutable audit history.

> This repository contains source code and credential-free configuration templates only. Runtime databases, uploaded files, local `.env` values, certificates, and backups are excluded from Git.

## Highlights

- Jira-style ticket table and workflow board.
- WCF, invoice, and combined request types.
- Controlled workflow from draft through review, approval, work, and completion.
- Approval, rejection, and information-request paths.
- Role and department-based authorization enforced by the API.
- Microsoft Entra ID employee sign-in with company Conditional Access/MFA.
- Protected emergency local administrator account.
- Assignments, comments, mentions, internal notes, attachments, and timelines.
- In-app and SignalR notifications with optional Microsoft Graph email and Teams delivery.
- Daily manager summaries and overdue-ticket alerts.
- Dashboards, reports, and bilingual CSV/XLSX exports.
- English and Arabic interface support with right-to-left layouts.
- Administrative user, department, permission, and status management.
- Append-only audit records protected by PostgreSQL.
- Private attachment storage with file validation and optional ClamAV scanning.
- Docker Compose development and hardened HTTPS production profiles.

## Workflow

```text
Draft
  → Submitted
  → Under Review
  → Pending IT Approval
      ├─ Approved → In Progress → Completed
      ├─ Rejected
      └─ More Information Required → Under Review
```

Due dates create an overdue indicator without changing the workflow status. Completed, rejected, and cancelled records remain searchable and auditable.

## Technology stack

| Area | Technologies |
| --- | --- |
| Web client | React 19, TypeScript, Vite 8, Material UI, TanStack Query/Table, React Hook Form, Recharts |
| API | ASP.NET Core 10 Minimal APIs, ASP.NET Core Identity, OpenID Connect, SignalR, OpenAPI/Swagger |
| Data | Entity Framework Core 10, PostgreSQL 18, UUID keys, UTC timestamps |
| Security | Entra ID, secure cookies, antiforgery, rate limiting, server-side authorization, optimistic concurrency |
| Files | Protected local-volume storage, SHA-256 hashes, signature/MIME validation, ClamAV production scanning |
| Operations | Docker Compose, Nginx, Caddy automatic HTTPS, scheduled PostgreSQL and attachment backups |
| Testing | Vitest, Testing Library, xUnit, ASP.NET Core integration tests |

## Repository structure

```text
client/                         React application
server/Wcf.Api/                 HTTP API, authentication, SignalR, endpoints
server/Wcf.Core/                Domain entities, workflow and extension interfaces
server/Wcf.Infrastructure/      EF Core, PostgreSQL, Identity and file storage
tests/                          Backend unit and integration tests
database/                       Generated initial PostgreSQL schema
deploy/                         Production reverse-proxy configuration
docs/                           Architecture and production guidance
docker-compose.yml              Local Docker environment
docker-compose.production.yml   HTTPS, antivirus and backup production profile
```

## Requirements

The recommended setup requires:

- Docker Desktop with Docker Compose v2.
- At least 4 GB of free memory for the development stack.
- A modern browser.

Direct development additionally requires .NET 10 SDK, Node.js 24, pnpm, and PostgreSQL 18.

## Quick start with Docker

1. Clone or download the repository.
2. Open PowerShell in the project directory.
3. Create your private local configuration:

   ```powershell
   Copy-Item .env.example .env
   notepad .env
   ```

4. Replace every `REPLACE_*` value in `.env`. Use unique random passwords and do not commit this file.
5. Start the stack:

   ```powershell
   docker compose up -d --build
   ```

6. Open [http://localhost:8080](http://localhost:8080).

The emergency administrator uses the username `admin` and the private `SEED_DEMO_PASSWORD` value from your `.env` file. Employee password login is disabled by default; employees use Microsoft Entra after it is configured.

Check container status:

```powershell
docker compose ps
```

Stop safely without deleting data:

```powershell
docker compose down
```

PostgreSQL records and uploaded files remain in Docker volumes. Do not add `--volumes` unless you intentionally want to erase all local application data.

## Configuration

The safe template is [.env.example](.env.example). Production uses [.env.production.example](.env.production.example). Both contain placeholders only.

| Variable | Purpose |
| --- | --- |
| `POSTGRES_PASSWORD` | PostgreSQL application-account password |
| `SEED_DEMO_PASSWORD` | Development seed and emergency-admin recovery password |
| `ENTRA_ONLY_EMPLOYEES` | Blocks employee password login when `true` |
| `ENTRA_ENABLED` | Enables Microsoft Entra OpenID Connect |
| `ENTRA_TENANT_ID` | Company Entra directory ID |
| `ENTRA_CLIENT_ID` | Entra application/client ID |
| `ENTRA_CLIENT_SECRET` | Entra application secret value |
| `PUBLIC_URL` | Browser-visible application URL used in notifications |
| `GRAPH_EMAIL_*` | Optional Microsoft Graph email delivery settings |
| `TEAMS_WEBHOOK_URL` | Optional restricted Teams Workflow webhook |
| `MANAGER_DIGEST_*` | Daily manager summary schedule |
| `ANTIVIRUS_*` | ClamAV connection used by production uploads |

Never put real credentials in `appsettings.json`, Compose files, source files, documentation, issues, or commits. Use `.env` locally and an approved company secret manager in production.

## Microsoft Entra ID setup

1. Register a single-tenant Web application in Microsoft Entra ID.
2. Add `http://localhost:8080/signin-oidc` for local development.
3. For production, add the exact HTTPS callback, such as `https://service-desk.example.invalid/signin-oidc`.
4. Add the tenant ID, client ID, and secret value to your private `.env`.
5. Apply an Entra Conditional Access policy requiring company MFA for the application.
6. Start the application and sign in as `admin`.
7. Pre-provision each employee under **Administration → Users** using their exact company email.
8. Assign application roles and departments. Entra role/group claims do not grant WCF permissions.

Only pre-provisioned, active users can complete Microsoft sign-in.

## Local development without Docker

Restore backend packages and set a private connection string:

```powershell
dotnet restore Wcf.slnx --configfile NuGet.Config
$env:ConnectionStrings__Default = "Host=localhost;Port=5432;Database=wcf;Username=wcf;Password=YOUR_LOCAL_PASSWORD"
$env:WCF_DESIGN_CONNECTION = $env:ConnectionStrings__Default
dotnet ef database update --project server/Wcf.Infrastructure --startup-project server/Wcf.Api
dotnet run --project server/Wcf.Api
```

Run the web client in a second terminal:

```powershell
Set-Location client
pnpm install --frozen-lockfile
pnpm dev
```

Vite serves the client at `http://localhost:5173` and proxies API, health, and SignalR traffic to `http://localhost:5080`.

## Tests and builds

Backend:

```powershell
dotnet restore Wcf.slnx --configfile NuGet.Config
dotnet test Wcf.slnx --no-restore
```

Frontend:

```powershell
Set-Location client
pnpm install --frozen-lockfile
pnpm test
pnpm build
```

Development API documentation is available at `http://localhost:8080/swagger/`.

## Production deployment

Production requires a real domain, HTTPS, Entra-only employee access, strong unique secrets, demo-account removal, ClamAV, persistent data-protection keys, and off-server encrypted backups.

```powershell
Copy-Item .env.production.example .env
# Replace every placeholder before continuing.
docker compose -f docker-compose.yml -f docker-compose.production.yml up -d --build
```

Caddy obtains and renews public TLS certificates. The production profile also starts ClamAV and a scheduled backup service. Follow the complete [production deployment guide](docs/production-deployment.md) before using company data.

## Security and data handling

- The API enforces permissions and department access for every record.
- Employee local-password login is blocked when Entra-only mode is enabled.
- Cookies are HTTP-only, production-only secure, and protected by antiforgery tokens.
- Uploads are private, use generated storage names, and are validated before storage.
- Request mutations use concurrency versions to reject stale updates.
- Audit records cannot be edited or deleted through normal application/database flows.
- `.env`, runtime files, uploads, database volumes, backups, keys, and certificates are ignored by Git.

If a secret has ever been committed, removing it from the current file is not enough. Revoke or rotate the secret and clean the Git history before publishing.

## Additional documentation

- [Architecture and authorization model](docs/architecture.md)
- [Production deployment and recovery](docs/production-deployment.md)

## License

No open-source license has been selected for this application code. Add a company-approved license before making the repository public. Without a license, normal copyright restrictions apply.
