using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LiveContest.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMediaUpload : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ImagenObjectKey",
                table: "Preguntas",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<Dictionary<string, string>>(
                name: "ImagenVariantes",
                table: "Preguntas",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MediaAssets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OrganizadorId = table.Column<int>(type: "integer", nullable: false),
                    Tipo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    EntidadId = table.Column<int>(type: "integer", nullable: true),
                    Posicion = table.Column<int>(type: "integer", nullable: true),
                    Fuente = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    UrlExterna = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    ObjectKey = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    Variantes = table.Column<Dictionary<string, string>>(type: "jsonb", nullable: true),
                    MimeType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TamanoBytes = table.Column<long>(type: "bigint", nullable: true),
                    Ancho = table.Column<int>(type: "integer", nullable: true),
                    Alto = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MediaAssets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MediaAssets_Organizadores_OrganizadorId",
                        column: x => x.OrganizadorId,
                        principalTable: "Organizadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MediaAssets_OrganizadorId",
                table: "MediaAssets",
                column: "OrganizadorId");

            migrationBuilder.CreateIndex(
                name: "IX_MediaAssets_OrganizadorId_Tipo",
                table: "MediaAssets",
                columns: new[] { "OrganizadorId", "Tipo" });

            migrationBuilder.CreateIndex(
                name: "IX_MediaAssets_Tipo_EntidadId",
                table: "MediaAssets",
                columns: new[] { "Tipo", "EntidadId" });

            // Data-migration: convertir Elementos.Imagenes jsonb (URLs externas) a filas MediaAsset con fuente=externa
            migrationBuilder.Sql(@"
                INSERT INTO ""MediaAssets"" (""OrganizadorId"", ""Tipo"", ""EntidadId"", ""Posicion"", ""Fuente"", ""UrlExterna"", ""CreatedAt"")
                SELECT ""OrganizadorId"", 'elemento', ""Id"", ord - 1, 'externa', elem, NOW() AT TIME ZONE 'UTC'
                FROM ""Elementos"",
                LATERAL jsonb_array_elements_text(""Imagenes"") WITH ORDINALITY AS t(elem, ord)
                WHERE ""Imagenes"" IS NOT NULL AND jsonb_typeof(""Imagenes"") = 'array' AND jsonb_array_length(""Imagenes"") > 0;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "ImagenObjectKey",
                table: "Preguntas");

            migrationBuilder.DropColumn(
                name: "ImagenVariantes",
                table: "Preguntas");
        }
    }
}
