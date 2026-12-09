1. pol049-validate.ps1 -SkipTests: PASS (governed 5, out of scope 15).
2. Negative: copies of PolicyDomains.cs and PolicyDomainCatalog.cs with Planted.Domain added (a constant and an OutOfScope entry),
   passed by -DomainsPath and -CatalogPath: FAIL, the out-of-scope row of Planted.Domain named.