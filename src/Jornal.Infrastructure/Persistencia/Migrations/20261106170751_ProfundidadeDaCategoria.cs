using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jornal.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class ProfundidadeDaCategoria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "profundidade",
                table: "perfil_categoria",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "normal");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "profundidade",
                table: "perfil_categoria");
        }
    }
}
