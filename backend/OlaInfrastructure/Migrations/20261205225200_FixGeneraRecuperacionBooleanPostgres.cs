using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using OlaInfrastructure.Data;

#nullable disable

namespace OlaInfrastructure.Migrations
{
    /// <summary>
    /// AddGeneraRecuperacionToAusencia creó la columna como INTEGER también en PostgreSQL (tomó el tipo
    /// del modelo generado con SQLite). Npgsql no puede guardar un bool en una columna integer, así que
    /// cancelar clases daba error 500. Acá se convierte a boolean, solo si hace falta.
    /// </summary>
    [DbContext(typeof(OlaDbContext))]
    [Migration("20261205225200_FixGeneraRecuperacionBooleanPostgres")]
    public partial class FixGeneraRecuperacionBooleanPostgres : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            if (migrationBuilder.ActiveProvider.Contains("Sqlite"))
                return; // en SQLite INTEGER es el tipo correcto para bool

            migrationBuilder.Sql(@"
DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = current_schema()
          AND table_name = 'AusenciasProgramadas'
          AND column_name = 'GeneraRecuperacion'
          AND data_type <> 'boolean'
    ) THEN
        ALTER TABLE ""AusenciasProgramadas"" ALTER COLUMN ""GeneraRecuperacion"" DROP DEFAULT;
        ALTER TABLE ""AusenciasProgramadas"" ALTER COLUMN ""GeneraRecuperacion"" TYPE boolean USING (""GeneraRecuperacion"" <> 0);
        ALTER TABLE ""AusenciasProgramadas"" ALTER COLUMN ""GeneraRecuperacion"" SET DEFAULT TRUE;
    END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No se vuelve a integer: era el error.
        }
    }
}
