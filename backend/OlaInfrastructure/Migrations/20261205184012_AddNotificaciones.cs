using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace OlaInfrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificaciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tipos según el proveedor (SQLite en dev, PostgreSQL en Supabase), para no repetir
            // el problema de columnas TEXT/INTEGER en Postgres que arreglaron migraciones anteriores.
            var sqlite = migrationBuilder.ActiveProvider.Contains("Sqlite");
            var tInt = "INTEGER";
            var tText = sqlite ? "TEXT" : "text";
            var tFecha = sqlite ? "TEXT" : "timestamp with time zone";
            var tBool = sqlite ? "INTEGER" : "boolean";

            migrationBuilder.CreateTable(
                name: "Notificaciones",
                columns: table => new
                {
                    Id = table.Column<int>(type: tInt, nullable: false)
                        .Annotation("Sqlite:Autoincrement", true)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AlumnoId = table.Column<int>(type: tInt, nullable: false),
                    Tipo = table.Column<string>(type: tText, maxLength: 50, nullable: false),
                    TurnoId = table.Column<int>(type: tInt, nullable: true),
                    FechaClase = table.Column<DateTime>(type: tFecha, nullable: true),
                    Mensaje = table.Column<string>(type: tText, maxLength: 500, nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: tFecha, nullable: false),
                    Leida = table.Column<bool>(type: tBool, nullable: false),
                    EmailEnviado = table.Column<bool>(type: tBool, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notificaciones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Notificaciones_Alumnos_AlumnoId",
                        column: x => x.AlumnoId,
                        principalTable: "Alumnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Notificaciones_Turnos_TurnoId",
                        column: x => x.TurnoId,
                        principalTable: "Turnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Notificaciones_AlumnoId_Leida",
                table: "Notificaciones",
                columns: new[] { "AlumnoId", "Leida" });

            migrationBuilder.CreateIndex(
                name: "IX_Notificaciones_AlumnoId_TurnoId_FechaClase",
                table: "Notificaciones",
                columns: new[] { "AlumnoId", "TurnoId", "FechaClase" });

            migrationBuilder.CreateIndex(
                name: "IX_Notificaciones_TurnoId",
                table: "Notificaciones",
                column: "TurnoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Notificaciones");
        }
    }
}
