using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebChamThi.API.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomChecker : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CheckerScript",
                table: "Questions",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CheckerScript",
                table: "Questions");
        }
    }
}
