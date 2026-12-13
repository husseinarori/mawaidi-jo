using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MawaidiClinics.Api.Migrations
{
    /// <inheritdoc />
    public partial class SecurityHardeningPhase6 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApiKeyHash",
                table: "Clinics",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PatientAccountId",
                table: "Appointments",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Clinics_ApiKeyHash",
                table: "Clinics",
                column: "ApiKeyHash",
                unique: true,
                filter: "[ApiKeyHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_PatientAccountId",
                table: "Appointments",
                column: "PatientAccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_Appointments_PatientAccounts_PatientAccountId",
                table: "Appointments",
                column: "PatientAccountId",
                principalTable: "PatientAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Appointments_PatientAccounts_PatientAccountId",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "UX_Clinics_ApiKeyHash",
                table: "Clinics");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_PatientAccountId",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "ApiKeyHash",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "PatientAccountId",
                table: "Appointments");
        }
    }
}
