using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OlaInfrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGeneraRecuperacionToAusencia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Sin "type" explícito: cada proveedor usa su tipo bool (INTEGER en SQLite, boolean en PostgreSQL).
            // Default true: las cancelaciones existentes ya sumaron una clase a recuperar.
            migrationBuilder.AddColumn<bool>(
                name: "GeneraRecuperacion",
                table: "AusenciasProgramadas",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GeneraRecuperacion",
                table: "AusenciasProgramadas");
        }
    }
}
