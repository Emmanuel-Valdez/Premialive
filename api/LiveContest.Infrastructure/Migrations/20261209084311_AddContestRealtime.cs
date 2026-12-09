using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LiveContest.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddContestRealtime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameIndex(
                name: "IX_Respuestas_PreguntaId",
                table: "Respuestas",
                newName: "idx_respuestas_evento");

            migrationBuilder.RenameIndex(
                name: "IX_Respuestas_ParticipanteId_PreguntaId",
                table: "Respuestas",
                newName: "ux_respuesta_participante_pregunta");

            migrationBuilder.AddColumn<bool>(
                name: "ContestPausado",
                table: "Eventos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "ContestStartedAt",
                table: "Eventos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CountdownStartedAt",
                table: "Eventos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PreguntaActualExpiraEn",
                table: "Eventos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreguntaActualIndice",
                table: "Eventos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PreguntaActualIniciaEn",
                table: "Eventos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TiempoPorPreguntaSec",
                table: "Eventos",
                type: "integer",
                nullable: false,
                defaultValue: 35);

            migrationBuilder.AddColumn<int>(
                name: "TiempoTransicionSec",
                table: "Eventos",
                type: "integer",
                nullable: false,
                defaultValue: 4);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ContestPausado",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "ContestStartedAt",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "CountdownStartedAt",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "PreguntaActualExpiraEn",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "PreguntaActualIndice",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "PreguntaActualIniciaEn",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "TiempoPorPreguntaSec",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "TiempoTransicionSec",
                table: "Eventos");

            migrationBuilder.RenameIndex(
                name: "ux_respuesta_participante_pregunta",
                table: "Respuestas",
                newName: "IX_Respuestas_ParticipanteId_PreguntaId");

            migrationBuilder.RenameIndex(
                name: "idx_respuestas_evento",
                table: "Respuestas",
                newName: "IX_Respuestas_PreguntaId");
        }
    }
}
