1. The server-check files (src/Tests/HRManagement.AcceptanceTests/*Vps*.cs) read by VpsWriteDeclarationGuard: no check writes
   (HTTP write, form click, SQL write, stack change) without [VpsWrites]; no SQL write into an undeclared table.
2. Negative: testdata/qa/false-evidence/VpsUndeclaredWriteSample.cs.txt -> the two planted checks named, the read-only one not.