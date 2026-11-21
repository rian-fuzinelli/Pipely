using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pipely.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExecutionTriggerData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TriggerDataJson",
                table: "Executions",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TriggerDataJson",
                table: "Executions");
        }
    }
}
