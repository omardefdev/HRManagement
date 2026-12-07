1. Fixture: a copy of a-leaver (Employees/Create → IEmployeeCreated → its Keycloak user provisioned, hr-employee); its password
   set in memory through the admin API (directory-sync).
2. The copy signs in twice: a password grant (its refresh token kept) and a cookie session through the gateway (code flow).
3. Its separation (Termination, today) is approved, decided, notified and executed by a-contracts-checker on PLAN-60's path.
4. Within two minutes: the Keycloak user enabled=false, no realm role but default-roles-*, no session online or offline,
   IdpDisabledAt set and the login inactive, AccountDisabled completed with auth:idp-disabled:1.
5. A new password grant is refused; the refresh token from before is refused at its first use; the cookie session is refused at
   its first token refresh (the time from the cut-off recorded).