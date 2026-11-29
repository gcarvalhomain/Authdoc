using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Authdoc.Src.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentCountry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Every document saved before countries existed was a Brazilian one.
            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "Documents",
                type: "nvarchar(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "BR");

            // The old type was free text. It moves to the description, so no data is lost,
            // and every old document becomes OTHER, because its number may not match any pattern.
            // SQL Server reads the old Type in every SET expression, so the order of the two is safe.
            migrationBuilder.Sql(
                "UPDATE Documents SET " +
                "Description = CASE WHEN Description IS NULL THEN Type ELSE LEFT(Type + N' - ' + Description, 500) END, " +
                "Type = N'OTHER';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The old free-text types cannot come back: Down only removes the country.
            migrationBuilder.DropColumn(
                name: "Country",
                table: "Documents");
        }
    }
}
