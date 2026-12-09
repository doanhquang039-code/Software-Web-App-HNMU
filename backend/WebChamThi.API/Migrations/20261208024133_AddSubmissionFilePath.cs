using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebChamThi.API.Migrations
{
    /// <inheritdoc />
    public partial class AddSubmissionFilePath : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SourceFilePath",
                table: "Submissions",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SourceFilePath",
                table: "Submissions");
        }
    }
}
