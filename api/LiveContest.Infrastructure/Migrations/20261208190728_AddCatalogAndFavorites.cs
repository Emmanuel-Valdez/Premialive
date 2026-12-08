using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LiveContest.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogAndFavorites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CatalogoHabilitado",
                table: "Eventos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<string>(
                name: "Imagenes",
                table: "Elementos",
                type: "jsonb",
                nullable: false,
                oldClrType: typeof(List<string>),
                oldType: "text[]");

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "Elementos",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "Elementos",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.CreateTable(
                name: "ElementoClicks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ElementoId = table.Column<int>(type: "integer", nullable: false),
                    EventoId = table.Column<int>(type: "integer", nullable: false),
                    ParticipanteId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ElementoClicks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ElementoClicks_Elementos_ElementoId",
                        column: x => x.ElementoId,
                        principalTable: "Elementos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ElementoClicks_Eventos_EventoId",
                        column: x => x.EventoId,
                        principalTable: "Eventos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ElementoClicks_Participantes_ParticipanteId",
                        column: x => x.ParticipanteId,
                        principalTable: "Participantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ElementoImpresiones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ElementoId = table.Column<int>(type: "integer", nullable: false),
                    EventoId = table.Column<int>(type: "integer", nullable: false),
                    ParticipanteId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ElementoImpresiones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ElementoImpresiones_Elementos_ElementoId",
                        column: x => x.ElementoId,
                        principalTable: "Elementos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ElementoImpresiones_Eventos_EventoId",
                        column: x => x.EventoId,
                        principalTable: "Eventos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ElementoImpresiones_Participantes_ParticipanteId",
                        column: x => x.ParticipanteId,
                        principalTable: "Participantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Favoritos_ParticipanteId",
                table: "Favoritos",
                column: "ParticipanteId");

            migrationBuilder.CreateIndex(
                name: "IX_Elementos_Categoria",
                table: "Elementos",
                column: "Categoria");

            migrationBuilder.CreateIndex(
                name: "IX_Elementos_Estado",
                table: "Elementos",
                column: "Estado");

            migrationBuilder.CreateIndex(
                name: "IX_ElementoClicks_ElementoId",
                table: "ElementoClicks",
                column: "ElementoId");

            migrationBuilder.CreateIndex(
                name: "IX_ElementoClicks_EventoId_ElementoId",
                table: "ElementoClicks",
                columns: new[] { "EventoId", "ElementoId" });

            migrationBuilder.CreateIndex(
                name: "IX_ElementoClicks_ParticipanteId",
                table: "ElementoClicks",
                column: "ParticipanteId");

            migrationBuilder.CreateIndex(
                name: "IX_ElementoClicks_ParticipanteId_ElementoId_EventoId",
                table: "ElementoClicks",
                columns: new[] { "ParticipanteId", "ElementoId", "EventoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ElementoImpresiones_ElementoId",
                table: "ElementoImpresiones",
                column: "ElementoId");

            migrationBuilder.CreateIndex(
                name: "IX_ElementoImpresiones_EventoId_ElementoId",
                table: "ElementoImpresiones",
                columns: new[] { "EventoId", "ElementoId" });

            migrationBuilder.CreateIndex(
                name: "IX_ElementoImpresiones_ParticipanteId",
                table: "ElementoImpresiones",
                column: "ParticipanteId");

            migrationBuilder.CreateIndex(
                name: "IX_ElementoImpresiones_ParticipanteId_ElementoId_EventoId",
                table: "ElementoImpresiones",
                columns: new[] { "ParticipanteId", "ElementoId", "EventoId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ElementoClicks");

            migrationBuilder.DropTable(
                name: "ElementoImpresiones");

            migrationBuilder.DropIndex(
                name: "IX_Favoritos_ParticipanteId",
                table: "Favoritos");

            migrationBuilder.DropIndex(
                name: "IX_Elementos_Categoria",
                table: "Elementos");

            migrationBuilder.DropIndex(
                name: "IX_Elementos_Estado",
                table: "Elementos");

            migrationBuilder.DropColumn(
                name: "CatalogoHabilitado",
                table: "Eventos");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Elementos");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Elementos");

            migrationBuilder.AlterColumn<List<string>>(
                name: "Imagenes",
                table: "Elementos",
                type: "text[]",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "jsonb");
        }
    }
}
