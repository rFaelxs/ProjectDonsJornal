using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jornal.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class ScoreDaMateria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "score",
                table: "materia",
                type: "double precision",
                nullable: false,
                defaultValue: 0.0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "score",
                table: "materia");
        }
    }
}
