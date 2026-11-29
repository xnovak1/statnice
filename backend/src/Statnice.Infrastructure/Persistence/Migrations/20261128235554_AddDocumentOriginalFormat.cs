using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Statnice.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentOriginalFormat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Every document uploaded before Word support was a PDF.
            migrationBuilder.AddColumn<string>(
                name: "OriginalFormat",
                table: "Documents",
                type: "text",
                nullable: false,
                defaultValue: "Pdf");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OriginalFormat",
                table: "Documents");
        }
    }
}
