# Workflow Service Desk architecture

## Business boundary

Workflow Service Desk is a modular monolith. The browser communicates with one ASP.NET Core API; PostgreSQL is the authoritative record store and a protected local volume contains attachment bytes. The web container provides the same origin for the React application, API, downloads, and SignalR connections.

The initial workflow is intentionally fixed:

`Draft → Submitted → Under Review → Pending IT Approval → Approved → In Progress → Completed`

Manager alternatives are `Rejected` and `More Information Required`; supplied information returns the request to `Under Review`. Active nonterminal requests may be cancelled by their creator or an administrator. `Pending Department Approval` is reserved for a later workflow engine.

## Projects

- `client`: responsive React/TypeScript interface, session handling, query cache, forms, charts, live notifications, and administration.
- `server/Wcf.Api`: HTTP and SignalR endpoints, authentication, antiforgery, rate limiting, Problem Details, external notifications, and workflow orchestration.
- `server/Wcf.Core`: domain entities, stable role/permission/status codes, workflow rules, and extension interfaces.
- `server/Wcf.Infrastructure`: Identity, EF Core/PostgreSQL mappings, seeding, migrations, local attachment storage, and ClamAV integration.
- `tests`: workflow unit coverage and hosted API smoke coverage.

## Data model

All business entities use UUID primary keys and UTC `timestamptz` timestamps. Monetary values use `numeric(18,2)` and a three-character ISO currency.

| Table | Important fields and relationships |
| --- | --- |
| `AspNetUsers`, `AspNetRoles`, Identity tables | Emergency local administrator and pre-provisioned Entra employee identities, lockout, roles, claims, tokens, and external logins. |
| `Departments` | Unique code, name, description, active state. |
| `UserDepartments` | Composite key joining users to every department they may access; marks the primary department. |
| `Permissions`, `RolePermissions` | Stable permission codes assigned to application roles. |
| `RequestStatuses` | Immutable workflow code plus editable label, color, order, active and core flags. |
| `Requests` | Ticket/WCF/invoice references, vendor, exact amount, departments, creator, assignee, approver, priority, status, dates, and concurrency version. |
| `RequestAssignments` | Complete assignment history with assigning user, target user, department, reason, and start/end timestamps. |
| `Approvals` | Approver, pending/final decision, comment, previous/new status, request and decision timestamps. |
| `Comments` | Append-only threaded public comments or internal notes. |
| `CommentMentions`, `CommentVisibleDepartments`, `CommentVisibleRoles` | Mentions and explicit internal-note visibility. |
| `Attachments` | Private storage key, original name, media type, size, SHA-256, request/comment, uploader, timestamp. |
| `Notifications` | Durable user inbox with type, request link, title/body, and read timestamp. |
| `ActivityEntries` | Human-readable request timeline. |
| `AuditEntries` | Actor, action, entity, JSON before/after values, network context, correlation ID, and timestamp. |

Foreign-key deletes are restricted for historical entities. Configuration records are deactivated instead of deleted. The migration includes indexes for request numbers, WCF/invoice references, status/due date, assigned department/status, approver/status, creator/date, chronological child collections, unread notifications, audit searches, and case-insensitive vendor/title search.

## Authorization model

The API resolves the signed-in user from the Identity cookie, then applies both role permissions and record scope:

- Administrator and Auditor can query all requests; only Administrator can mutate administration records.
- Other users can query requests they created or non-draft requests belonging to a permitted requesting/assigned department.
- Drafts remain private to their creator and administrators.
- Approval decisions require the current required approver or an administrator.
- IT actions require the IT role/permission and assigned department; approval routing validates that the selected manager is active and belongs to IT.
- Internal notes require the permission and are returned only to their author, administrators, auditors, or explicitly visible roles/departments.
- Attachment download repeats request authorization and never exposes storage paths.

## API map

- `/api/v1/auth`: CSRF initialization, emergency-administrator login, logout, current session, and Entra challenge/callback.
- `/api/v1/requests`: filtered/paginated request list, draft CRUD, submit, claim, assign, approval routing and decision actions, information supplied, start, complete, cancel.
- `/api/v1/requests/{id}/comments|attachments|timeline`: communication, files, and history.
- `/api/v1/lookups`: permission-safe departments, statuses, managers, employees, users, and roles used by forms.
- `/api/v1/dashboard`: authorization-filtered operational metrics.
- `/api/v1/notifications`: durable inbox, unread count, and read actions.
- `/api/v1/reports`: summary and CSV/XLSX export.
- `/api/v1/departments|users|roles|permissions|statuses`: administrator management.
- `/api/v1/audit-logs`: administrator/auditor history.
- `/hubs/notifications`: authenticated live notification delivery.
- `/health`, `/openapi/v1.json`, `/swagger`: service health and development documentation.

All unsafe requests require the antiforgery header. Validation failures use RFC Problem Details, list endpoints are capped at 100 records per page, and request mutations compare a client-supplied concurrency version.

## Extension boundaries

- Replace `WorkflowService` with database-backed definitions when multiple approval templates are required.
- Add another `INotificationChannel` implementation beside Microsoft Graph email and Teams Workflow delivery; in-app notifications remain the durable source of truth.
- Replace `LocalFileStorage` with MinIO/S3, Azure Blob, or SharePoint while retaining attachment metadata and authorization in PostgreSQL.
- Expand the existing English/Arabic message catalog when new screens are introduced; the document and Material UI theme switch between LTR and RTL.
- Replace `ClamAvFileScanner` with another `IFileScanner` implementation if the company standard changes.

## Operational defaults

The default Docker environment is Development and exposes Swagger. The production Compose profile disables demonstration users, requires Entra-only employees and antivirus scanning, terminates HTTPS through Caddy, persists data-protection keys, and schedules database/application-data backups. Completed environment files and runtime data remain outside Git.
