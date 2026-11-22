using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pipely.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FlowTriggerError : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TriggerError",
                table: "Flows",
                type: "TEXT",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TriggerError",
                table: "Flows");
        }
    }
}
