using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Authdoc.Src.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMicrosoftSignInBrowserBinding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BrowserBindingHash",
                table: "MicrosoftSignIns",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BrowserBindingHash",
                table: "MicrosoftSignIns");
        }
    }
}
