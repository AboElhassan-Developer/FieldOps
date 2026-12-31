using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FieldOps.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                schema: "identity",
                table: "Users",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedBy",
                schema: "identity",
                table: "Users",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ModifiedAt",
                schema: "identity",
                table: "Users",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ModifiedBy",
                schema: "identity",
                table: "Users",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                schema: "identity",
                table: "Tenants",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedBy",
                schema: "identity",
                table: "Tenants",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ModifiedAt",
                schema: "identity",
                table: "Tenants",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ModifiedBy",
                schema: "identity",
                table: "Tenants",
                type: "uniqueidentifier",
                nullable: true);

            // Rows created before auditing existed get the migration time instead of an empty date.
            // EXEC defers compilation until the column exists: in an idempotent script the whole migration
            // is one batch, and SQL Server compiles a batch before running any of it.
            migrationBuilder.Sql(
                "EXEC(N'UPDATE [identity].[Tenants] SET [CreatedAt] = TODATETIMEOFFSET(SYSUTCDATETIME(), ''+00:00'') WHERE [CreatedAt] = ''0001-01-01T00:00:00+00:00'';');");
            migrationBuilder.Sql(
                "EXEC(N'UPDATE [identity].[Users] SET [CreatedAt] = TODATETIMEOFFSET(SYSUTCDATETIME(), ''+00:00'') WHERE [CreatedAt] = ''0001-01-01T00:00:00+00:00'';');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedAt",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ModifiedAt",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ModifiedBy",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                schema: "identity",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                schema: "identity",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "ModifiedAt",
                schema: "identity",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "ModifiedBy",
                schema: "identity",
                table: "Tenants");
        }
    }
}
