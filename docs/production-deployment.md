# Workflow Service Desk production deployment

This guide prepares a company-managed Linux or Windows server running Docker. The application refuses to start in `Production` when Entra-only access, HTTPS, strong database credentials, persistent data-protection keys, demo-account removal, or antivirus scanning are missing.

## 1. Company DNS and HTTPS

1. Create a DNS `A` or `CNAME` record such as `service-desk.company.com` pointing to the server.
2. Allow inbound TCP ports 80 and 443. Allow UDP 443 when HTTP/3 is desired.
3. Copy `.env.production.example` to `.env` and set `APP_DOMAIN` and `PUBLIC_URL` to the exact HTTPS address.
4. Start with:

   ```powershell
   docker compose -f docker-compose.yml -f docker-compose.production.yml up -d --build
   ```

Caddy obtains and renews the public TLS certificate automatically. If the service is available only on a private network, replace Caddy’s automatic certificate flow with a certificate issued by the company PKI.

## 2. Microsoft Entra ID and company MFA

1. Use a single-tenant Entra application.
2. Register `https://service-desk.company.com/signin-oidc` as a Web redirect URI.
3. Put the tenant ID, client ID, and secret value in the company secret vault, then expose them to the server through the `.env` values.
4. In Entra Conditional Access, create a policy scoped to the Workflow Service Desk enterprise application and require multifactor authentication. Exclude only documented emergency or break-glass identities according to company policy.
5. Test with a pilot user before enabling the policy for everyone.

`ENTRA_REQUIRE_MFA_CLAIM=true` adds a strict check for an `amr=mfa` token claim. Some passwordless or federated tenant configurations do not emit that exact claim, so Conditional Access remains the authoritative MFA control.

Employees must be added in **Administration > Users** before their first sign-in. Their WCF roles and departments come only from this application, never from Entra role claims. The local password endpoint accepts only the protected `admin` emergency account.

## 3. Email and Teams notifications

For email, use an Entra application with Microsoft Graph application permission `Mail.Send`, grant administrator consent, and configure a dedicated sender mailbox. Set the `GRAPH_EMAIL_*` values and enable `GRAPH_EMAIL_ENABLED`.

For Teams, create a Teams Workflow webhook in a restricted service-desk channel, put its URL in the company secret vault, and enable `TEAMS_NOTIFICATIONS_ENABLED`. Teams cards deliberately contain only the ticket identifier and workflow message, not invoice values or attachments.

Assignments, approvals, rejections, completions, and overdue notices are delivered immediately to non-manager recipients. IT Managers and Department Managers receive one daily digest at the configured Riyadh time instead of individual external messages. All recipients continue to receive persisted in-app notifications.

## 4. Backups and recovery

The production Compose file creates a backup service. Every 24 hours it writes:

- a PostgreSQL custom-format database dump;
- a compressed archive containing attachments and data-protection keys;
- SHA-256 checksums for both files.

The default retention period is 30 days. Backups are stored in the `backup_data` Docker volume. Company operations must copy that volume to encrypted storage on another machine or approved backup platform. A backup that exists only on the application server is not sufficient.

Recovery must restore a matching database dump and application-data archive from the same timestamp. Restore into an isolated test environment first, verify the checksums, run `/health`, sign in, and download a sample attachment before replacing production.

Run a documented recovery exercise at least quarterly. Restrict access to backups because they contain company records, attachments, and authentication key material.

## 5. Antivirus and upload controls

The production profile runs ClamAV and the API sends every upload to it before storage. A scan error fails closed: the attachment is not accepted. Keep virus definitions updated and monitor the antivirus container health. Existing extension, MIME, signature, per-file, and per-request limits still apply.

## 6. Secret rotation

Store `.env` outside source control and limit it to server administrators.

- Rotate the database password during a maintenance window and update both PostgreSQL and the application configuration.
- Prefer an Entra certificate or managed identity when the hosting environment supports it. Otherwise rotate client secrets before expiry, overlap old and new credentials during testing, then revoke the old secret.
- Rotate the Teams webhook after staff changes or suspected disclosure.
- Rotate the emergency `admin` password after every use and store it in the company password vault.
- Restart the affected containers after configuration changes and verify Entra sign-in, notifications, uploads, and `/health`.

## 7. Go-live checklist

- Demo users are inactive and `SEED_DEMO_USERS=false`.
- Entra single-tenant sign-in and Conditional Access MFA pass with pilot users.
- The emergency local administrator works and is vaulted.
- Department and role assignments have been reviewed by data owners.
- HTTPS has no browser warnings and HTTP redirects to HTTPS.
- Email or Teams delivery and the daily manager digest have been tested.
- ClamAV blocks the EICAR test file in a controlled test.
- Off-server encrypted backups and a recovery exercise are complete.
- Database, Entra, webhook, and emergency credentials are unique production values.
