using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OlaInfrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCambioCupoTurno : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tipos según el proveedor (SQLite en dev, PostgreSQL en Supabase): sin esto EF toma los
            // tipos del modelo generado con SQLite y en Postgres crea columnas text.
            var sqlite = migrationBuilder.ActiveProvider.Contains("Sqlite");
            var tInt = "INTEGER";
            var tFecha = sqlite ? "TEXT" : "timestamp with time zone";
            migrationBuilder.AddColumn<DateTime>(
                name: "CuposDesde",
                table: "Turnos",
                type: tFecha,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CuposNuevos",
                table: "Turnos",
                type: tInt,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CuposDesde",
                table: "Turnos");

            migrationBuilder.DropColumn(
                name: "CuposNuevos",
                table: "Turnos");
        }
    }
}
