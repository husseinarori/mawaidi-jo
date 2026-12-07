using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MawaidiClinics.Api.Migrations
{
    /// <inheritdoc />
    public partial class Phase2BookingConcurrencyAndLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "AppointmentStatusHistories",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "System");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Appointments",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Source",
                table: "AppointmentStatusHistories");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Appointments");
        }
    }
}
