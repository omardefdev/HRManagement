1. central-a imports a job catalog change and sends two submissions at once.
2. Expected: one running instance for the change, and the change links it. Each response is a success or, when it read after the
   first had committed, the refusal of a request that is no longer a draft. Neither leaves a second instance.