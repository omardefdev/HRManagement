# PLAN-62 — access cut off at separation, identity provisioned at hire, and a real clearance (SEP-C)

**The cut-off (G-SEP-03, G-IDA-01, the leaver of G-IAM-11):** the separation's Auth.Directory party cuts the leaver off in Keycloak
itself — the realm roles snapshotted first (committed on their own), taken, the user disabled by a partial update, its sessions and offline
sessions ended — and acknowledges `auth:idp-disabled:n` only after Keycloak confirms it. Keycloak down or the sync off where required faults
the party into the separation's intervention; no `ISeparationCompleted`. The compensation gives back only what its separation's snapshot owns
(a login disabled for security stays disabled). The status safety nets run the same cut-off; a daily reconciliation (and its endpoint
`POST api/auth-directory/admin/leaver-reconcile`) disables a leaver enabled again (`identity_leaver_drift_total`), and
`GET …/admin/identity-drift` with `scripts/sep062-identity-drift-report.ps1` reports the drift read-only.

- **Provisioning at hire (G-IDA-07, G-IDA-09 in part):** `IEmployeeCreated` provisions `u_<employeeId>` with `hr-employee` only, linked by
  `KeycloakUserId`, its three attributes read back (a lost one is a failure); `Failed` is visible («فشل التزويد») and `RetryProvision`
  retries for real; the hire party acknowledges `auth:kc:<id>` (kept in the audit log) and waits for it.
- **The sync is required in Production** (`appsettings.Production.json`: `Enabled`, `Required`): readiness is red when it is disabled,
  has no token or cannot query users. The realm gives `directory-sync` its three `realm-management` roles; `reconcile.sh` grants exactly
  those to a live realm and adds the manifest's missing profile attributes.
- **A real clearance (G-SEP-06):** no consumer returns custody or detaches a device. Admin.Logistics and IT.Infra mark and report the
  leaver's custody and devices; their owners close each item with evidence (a return with proof whatever the asset, an approved loss with
  its report and value, `UserDevices/ReturnFromLeaver` with a reference); the record shows «براءة الذمة» (`ClearanceStatus`,
  `ISeparationClearanceStatusChanged`) and completes on its date with it open. HR has no action on the items.
- **HR.Health is the eighth party (G-SEP-13 in part):** the leaver's insurance cancelled with the separation's marker (`InsuranceClosed`);
  the saga publishes `ISeparationCompleted` as version 3, which the four version-checking consumers accept.
- **Brought forward from PLAN-63 (D16):** an execution waiting in its intervention can be cancelled through it (`HrContractsApprove`, a
  reason of 20+ characters); the saga compensates; the record's own end stays PLAN-63's.

**Acceptance:** AC-SEP-62a..h, required, in a stage job of its own (`prodlike-identity`, group `identity`: it stops Keycloak and recreates
services; ~11 min). Locally on the prod-like profile: 8/8 twice on one stack (11m26s, 10m15s), then `main` 102/102, the isolated classes
alone, s2s42 (42i needs `kubectl`), leastpriv 9/9, and 8/8 again first on a fresh stack. One reference check and one independent review
(no high finding; its mediums and lows applied or recorded).

Details: `reports/plan62-progress.md`, `reports/plan62-final-report.md`.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
