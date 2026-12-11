using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LiveContest.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWinnerAndPrizes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ConsueloDescartadoAt",
                table: "Eventos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ConsueloGanadorId",
                table: "Eventos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConsueloSnapshotJson",
                table: "Eventos",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ConsueloSorteadoAt",
                table: "Eventos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConsueloSorteoSeed",
                table: "Eventos",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "GanadorConfirmadoAt",
                table: "Eventos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GanadorConfirmadoPor",
                table: "Eventos",
                type: "character varying(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GanadorParticipanteId",
                table: "Eventos",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PremioEntregas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EventoId = table.Column<int>(type: "integer", nullable: false),
                    ParticipanteId = table.Column<int>(type: "integer", nullable: false),
                    OrganizadorId = table.Column<int>(type: "integer", nullable: false),
                    Tipo = table.Column<string>(type: "text", nullable: false),
                    Estado = table.Column<string>(type: "text", nullable: false),
                    DescripcionPremio = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FavoritoSnapshotJson = table.Column<string>(type: "jsonb", nullable: true),
                    Notas = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PremioEntregas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PremioEntregas_Eventos_EventoId",
                        column: x => x.EventoId,
                        principalTable: "Eventos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PremioEntregas_Participantes_ParticipanteId",
                        column: x => x.ParticipanteId,
                        principalTable: "Participantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Eventos_ConsueloGanadorId",
                table: "Eventos",
                column: "ConsueloGanadorId");

            migrationBuilder.CreateIndex(
                name: "IX_Eventos_GanadorParticipanteId",
                table: "Eventos",
                column: "GanadorParticipanteId");

            migrationBuilder.CreateIndex(
                name: "IX_PremioEntregas_EventoId",
                table: "PremioEntregas",
                column: "EventoId");

            migrationBuilder.CreateIndex(
                name: "IX_PremioEntregas_OrganizadorId",
                table: "PremioEntregas",
                column: "OrganizadorId");

            migrationBuilder.CreateIndex(
                name: "IX_PremioEntregas_ParticipanteId",
                table: "PremioEntregas",
                column: "ParticipanteId");

            migrationBuilder.CreateIndex(
                name: "ux_premio_evento_tipo",
                table: "PremioEntregas",
                columns: new[] { "EventoId", "Tipo" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Eventos_Participantes_ConsueloGanadorId",
                table: "Eventos",
                column: "ConsueloGanadorId",
                principalTable: "Participantes",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Eventos_Participantes_GanadorParticipanteId",
                table: "Eventos",
                column: "GanadorParticipanteId",
                principalTable: "Participantes",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Eventos_Participantes_ConsueloGanadorId",
                table: "Eventos");

            migrationBuilder.DropForeignKey(
                name: "FK_Eventos_Participantes_GanadorParticipanteId",
                table: "Eventos");

            migrationBuilder.DropTable(
                name: "PremioEntregas");

            migrationBuilder.DropIndex(
                name: "IX_Eventos_ConsueloGanadorId",
                table: "Eventos");

            migrationBuilder.DropIndex(
                name: "IX_Eventos_GanadorParticipanteId",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "ConsueloDescartadoAt",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "ConsueloGanadorId",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "ConsueloSnapshotJson",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "ConsueloSorteadoAt",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "ConsueloSorteoSeed",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "GanadorConfirmadoAt",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "GanadorConfirmadoPor",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "GanadorParticipanteId",
                table: "Eventos");
        }
    }
}
