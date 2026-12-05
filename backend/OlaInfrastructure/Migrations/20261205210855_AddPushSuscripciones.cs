using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace OlaInfrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPushSuscripciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tipos según el proveedor (SQLite en dev, PostgreSQL en Supabase), igual que AddNotificaciones.
            var sqlite = migrationBuilder.ActiveProvider.Contains("Sqlite");
            var tInt = "INTEGER";
            var tText = sqlite ? "TEXT" : "text";
            var tFecha = sqlite ? "TEXT" : "timestamp with time zone";

            migrationBuilder.CreateTable(
                name: "PushSuscripciones",
                columns: table => new
                {
                    Id = table.Column<int>(type: tInt, nullable: false)
                        .Annotation("Sqlite:Autoincrement", true)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AlumnoId = table.Column<int>(type: tInt, nullable: false),
                    Endpoint = table.Column<string>(type: tText, maxLength: 1000, nullable: false),
                    P256dh = table.Column<string>(type: tText, maxLength: 200, nullable: false),
                    Auth = table.Column<string>(type: tText, maxLength: 100, nullable: false),
                    UserAgent = table.Column<string>(type: tText, maxLength: 300, nullable: true),
                    FechaCreacion = table.Column<DateTime>(type: tFecha, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PushSuscripciones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PushSuscripciones_Alumnos_AlumnoId",
                        column: x => x.AlumnoId,
                        principalTable: "Alumnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PushSuscripciones_AlumnoId",
                table: "PushSuscripciones",
                column: "AlumnoId");

            migrationBuilder.CreateIndex(
                name: "IX_PushSuscripciones_Endpoint",
                table: "PushSuscripciones",
                column: "Endpoint",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PushSuscripciones");
        }
    }
}
