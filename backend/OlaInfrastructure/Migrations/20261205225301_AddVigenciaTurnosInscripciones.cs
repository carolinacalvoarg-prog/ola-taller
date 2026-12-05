using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OlaInfrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddVigenciaTurnosInscripciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tipo según el proveedor (SQLite en dev, PostgreSQL en Supabase). Sin esto EF toma el tipo
            // del modelo generado con SQLite y en Postgres crea columnas text.
            // Null = sin límite, así que las clases e inscripciones existentes quedan igual.
            var tFecha = migrationBuilder.ActiveProvider.Contains("Sqlite") ? "TEXT" : "timestamp with time zone";
            migrationBuilder.AddColumn<DateTime>(
                name: "FechaDesde",
                table: "Turnos",
                type: tFecha,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaHasta",
                table: "Turnos",
                type: tFecha,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaDesde",
                table: "Inscripciones",
                type: tFecha,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaHasta",
                table: "Inscripciones",
                type: tFecha,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FechaDesde",
                table: "Turnos");

            migrationBuilder.DropColumn(
                name: "FechaHasta",
                table: "Turnos");

            migrationBuilder.DropColumn(
                name: "FechaDesde",
                table: "Inscripciones");

            migrationBuilder.DropColumn(
                name: "FechaHasta",
                table: "Inscripciones");
        }
    }
}
