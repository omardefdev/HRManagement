1. Fixture: a copy with its account; its separation executed → its Keycloak user disabled (IdpDisabledAt set).
2. a-directory-maker runs the reconciliation once (it settles any older drift of the stack); then the user is enabled again by
   hand through the admin API (as an administrator's console would).
3. identity_leaver_drift_total read inside auth-directory-web; a-directory-maker posts the reconciliation (with its antiforgery
   token) → the user disabled again, no realm role but default-roles-*; the counter one higher.
4. Negative: a-contracts-maker's call → 403.