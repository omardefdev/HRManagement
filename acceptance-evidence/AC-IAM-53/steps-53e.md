The grade: one of agency A that pay profiles name, with no open request, and not G5 (the recruitment classes read G5).
1. payroll-processor posts the grade's edit form with a maximum 1000 higher, a reason and a legal reference → the request's
   page, pending; the grade row is as it was.
2. Negative: payroll-processor posts the approval of his own request → 403; still pending, the grade as it was.
3. payroll-approver approves → applied; the grade's maximum is the new one, its details page shows it, and the request's
   page and row hold the requester, the approver (another person) and the legal reference. (A page names a user by the
   span the browser fills from the gateway's registry, PLAN-67; the row holds both names as text.)
4. Negative: payroll-processor posts the grade's delete request → 409 with «لا تُحذف الدرجة»; the grade remains, and no
   request row is added.
5. The maximum is put back the same way (a request, approved by payroll-approver), so the seed's grade is as it was.