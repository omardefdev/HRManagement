1. hr-core-web is stopped. a-idcard submits a draft: the page says «تعذّر الوصول إلى محرك الاعتماد» and the request stays a draft with no instance (psql).
2. hr-core-web starts; the submission again: PendingApproval, and HR.Core holds exactly one instance for the request (psql).
3. Negative: no card request and no disciplinary action is PendingApproval without an instance (psql).