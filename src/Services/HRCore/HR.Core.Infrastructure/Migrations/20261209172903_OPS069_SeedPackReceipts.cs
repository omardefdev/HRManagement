using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HR.Core.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OPS069_SeedPackReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // PLAN-69 (P-6): the acceptance seed's receipts, created here rather than at run time (an application role may not run
            // DDL); with its TenantId column the bootstrap's hardening puts it under row-level security. Empty outside the acceptance
            // profile. IF NOT EXISTS: an older acceptance database created it at run time.
            migrationBuilder.Sql(
                """
                CREATE TABLE IF NOT EXISTS "SeedPackReceipts" (
                    "TenantId" uuid NOT NULL,
                    "ServiceName" varchar(128) NOT NULL,
                    "PackId" varchar(64) NOT NULL,
                    "Version" varchar(32) NOT NULL,
                    "Fingerprint" varchar(128) NOT NULL,
                    "Status" varchar(32) NOT NULL,
                    "EntityCountsJson" jsonb NOT NULL,
                    "AppliedAt" timestamp with time zone NOT NULL,
                    PRIMARY KEY ("TenantId", "ServiceName", "PackId")
                );
                """);
            // PLAN-69 (P-6): under row-level security like every tenant table (TEN-002C hardens it again on the server).
            TenantRlsMigrationHelper.EnableRlsIfOwned(migrationBuilder, "SeedPackReceipts");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE IF EXISTS \"SeedPackReceipts\";");
        }
    }
}
