using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace FieldOps.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeedRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "identity",
                table: "Roles",
                columns: new[] { "Id", "ConcurrencyStamp", "Name", "NormalizedName" },
                values: new object[,]
                {
                    { new Guid("0193b5a0-0000-7000-8000-000000000001"), "0193b5a0-0000-7000-8000-000000000001", "PlatformAdmin", "PLATFORMADMIN" },
                    { new Guid("0193b5a0-0000-7000-8000-000000000002"), "0193b5a0-0000-7000-8000-000000000002", "TenantAdmin", "TENANTADMIN" },
                    { new Guid("0193b5a0-0000-7000-8000-000000000003"), "0193b5a0-0000-7000-8000-000000000003", "Dispatcher", "DISPATCHER" },
                    { new Guid("0193b5a0-0000-7000-8000-000000000004"), "0193b5a0-0000-7000-8000-000000000004", "Technician", "TECHNICIAN" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "identity",
                table: "Roles",
                keyColumn: "Id",
                keyValue: new Guid("0193b5a0-0000-7000-8000-000000000001"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "Roles",
                keyColumn: "Id",
                keyValue: new Guid("0193b5a0-0000-7000-8000-000000000002"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "Roles",
                keyColumn: "Id",
                keyValue: new Guid("0193b5a0-0000-7000-8000-000000000003"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "Roles",
                keyColumn: "Id",
                keyValue: new Guid("0193b5a0-0000-7000-8000-000000000004"));
        }
    }
}
