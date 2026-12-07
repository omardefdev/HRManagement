1. IEmployeeCreated published twice with one MessageId (new ids for this run) to Auth.Directory's queue.
2. auth_directory_db, polled up to 60 s: IntegrationMessageReceipts of the MessageId and tenant, AuthUsers of the employee and tenant.
3. Both are 1; read again 15 s later: still 1 (the second delivery made nothing).