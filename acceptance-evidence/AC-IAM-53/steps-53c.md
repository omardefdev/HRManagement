1. Negative: payroll-processor requests, on the form, a salary one above the grade's maximum → 400; the page names the
   grade, its minimum and its maximum; no request row.
2. Negative: on the API, the same employee with a valid salary from the 15th of next month → 400 («أول يوم من شهر»); no row.
3. Positive control: a valid request from next month → 201, pending.
4. Negative: a second request of the same employee → 409 («طلب تغيير راتب مفتوح»); still one row.
5. The request is cancelled; the employee's pay profiles are as they were through all of it.