using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UserApplication.Migrations
{
    /// <inheritdoc />
    public partial class AddTaskAttachmentsAndAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AssignedByAdminId",
                table: "CompanyTasks",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AttachmentFileName",
                table: "CompanyTasks",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AttachmentStoredName",
                table: "CompanyTasks",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAt",
                table: "CompanyTasks",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AssignedByAdminId",
                table: "CompanyTasks");

            migrationBuilder.DropColumn(
                name: "AttachmentFileName",
                table: "CompanyTasks");

            migrationBuilder.DropColumn(
                name: "AttachmentStoredName",
                table: "CompanyTasks");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                table: "CompanyTasks");
        }
    }
}
