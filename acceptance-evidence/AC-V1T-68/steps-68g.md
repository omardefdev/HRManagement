1. acceptance-evidence/ copied into a scratch git repository under the system's temp folder, scanned in git mode with the
   pinned image and .gitleaks.toml: 0 findings.
2. Negative: a scratch repository with acceptance-evidence/AC-X/db-checks.json holding a random 32-character value under
   "apiKey" and under "keycloakUserId", and a GUID under "keycloakUserId": 2 findings (the GUID line stays allowed).