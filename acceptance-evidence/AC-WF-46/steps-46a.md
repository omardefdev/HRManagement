1. a-idcard creates a card request on the Create page (a draft) and submits it: PendingApproval with an instance (psql).
2. The request is in a-idcard-2's inbox; a-idcard-2 approves on the generic page: the instance is Completed.
3. Within 30 s the request is Approved (the outcome event); a-idcard processes it: Processed, with an Active card (psql).