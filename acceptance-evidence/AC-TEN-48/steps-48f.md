1. central-a POST api/policies/drafts with scope National -> 403 (an Arabic message).
2. central-a POST api/policies/templates/{national custody template}/drafts -> 403, problem national-shared-write (NationalSharedWriteGuard).
3. By psql: the national template's versions are unchanged; agency A holds no template of scope National.