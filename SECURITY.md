# Security policy

## Reporting a vulnerability

Do not open a public GitHub issue for suspected vulnerabilities, credentials, personal data, or company records. Report them privately to the repository owner or the company security team.

Include:

- the affected component and version;
- reproducible steps that do not expose real company data;
- expected and observed behavior;
- the likely impact;
- any suggested mitigation.

## Supported deployment

The Docker production profile is the security baseline. It requires HTTPS, Microsoft Entra employee authentication, demo-account removal, strong external secrets, persistent data-protection keys, antivirus scanning, and backups.

Development mode, demonstration users, localhost HTTP callbacks, Swagger, and disabled antivirus are not approved for company production data.

## Secrets

Never commit:

- `.env` or other completed environment files;
- database passwords;
- Entra tenant secrets or certificates;
- Microsoft Graph credentials;
- Teams webhook URLs;
- TLS certificates or private keys;
- database dumps, attachments, logs, or backups.

If a credential is exposed, revoke or rotate it immediately. Git history should be treated as permanent even after a file is edited or deleted.
