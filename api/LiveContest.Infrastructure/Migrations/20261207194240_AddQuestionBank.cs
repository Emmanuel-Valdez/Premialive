using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LiveContest.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddQuestionBank : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Preguntas_Eventos_EventoId",
                table: "Preguntas");

            migrationBuilder.AlterColumn<int>(
                name: "EventoId",
                table: "Preguntas",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "Preguntas",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<string>(
                name: "ImagenUrl",
                table: "Preguntas",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "Preguntas",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<bool>(
                name: "PreguntasCongeladas",
                table: "Eventos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "EventoPreguntas",
                columns: table => new
                {
                    EventoId = table.Column<int>(type: "integer", nullable: false),
                    PreguntaId = table.Column<int>(type: "integer", nullable: false),
                    Orden = table.Column<int>(type: "integer", nullable: false),
                    SnapshotEnunciado = table.Column<string>(type: "text", nullable: false),
                    SnapshotOpciones = table.Column<string>(type: "jsonb", nullable: false),
                    SnapshotCorrectaIdx = table.Column<int>(type: "integer", nullable: false),
                    SnapshotCategoria = table.Column<string>(type: "text", nullable: true),
                    SnapshotDificultad = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventoPreguntas", x => new { x.EventoId, x.PreguntaId });
                    table.ForeignKey(
                        name: "FK_EventoPreguntas_Eventos_EventoId",
                        column: x => x.EventoId,
                        principalTable: "Eventos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EventoPreguntas_Preguntas_PreguntaId",
                        column: x => x.PreguntaId,
                        principalTable: "Preguntas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Preguntas_Categoria",
                table: "Preguntas",
                column: "Categoria");

            migrationBuilder.CreateIndex(
                name: "IX_Preguntas_Dificultad",
                table: "Preguntas",
                column: "Dificultad");

            migrationBuilder.CreateIndex(
                name: "IX_Preguntas_Estado",
                table: "Preguntas",
                column: "Estado");

            migrationBuilder.CreateIndex(
                name: "IX_EventoPreguntas_EventoId",
                table: "EventoPreguntas",
                column: "EventoId");

            migrationBuilder.CreateIndex(
                name: "IX_EventoPreguntas_PreguntaId",
                table: "EventoPreguntas",
                column: "PreguntaId");

            // Data migration: copiar relaciones 1:N existentes a N:M EventoPregunta con snapshot
            migrationBuilder.Sql(@"
                INSERT INTO ""EventoPreguntas"" (""EventoId"", ""PreguntaId"", ""Orden"", ""SnapshotEnunciado"", ""SnapshotOpciones"", ""SnapshotCorrectaIdx"", ""SnapshotCategoria"", ""SnapshotDificultad"", ""CreatedAt"")
                SELECT ""EventoId"", ""Id"", 0, ""Enunciado"", to_jsonb(""Opciones"")::text, ""CorrectaIdx"", ""Categoria"", ""Dificultad"", NOW()
                FROM ""Preguntas"" WHERE ""EventoId"" IS NOT NULL;
            ");

            migrationBuilder.AddForeignKey(
                name: "FK_Preguntas_Eventos_EventoId",
                table: "Preguntas",
                column: "EventoId",
                principalTable: "Eventos",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Preguntas_Organizadores_OrganizadorId",
                table: "Preguntas",
                column: "OrganizadorId",
                principalTable: "Organizadores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Preguntas_Eventos_EventoId",
                table: "Preguntas");

            migrationBuilder.DropForeignKey(
                name: "FK_Preguntas_Organizadores_OrganizadorId",
                table: "Preguntas");

            migrationBuilder.DropTable(
                name: "EventoPreguntas");

            migrationBuilder.DropIndex(
                name: "IX_Preguntas_Categoria",
                table: "Preguntas");

            migrationBuilder.DropIndex(
                name: "IX_Preguntas_Dificultad",
                table: "Preguntas");

            migrationBuilder.DropIndex(
                name: "IX_Preguntas_Estado",
                table: "Preguntas");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Preguntas");

            migrationBuilder.DropColumn(
                name: "ImagenUrl",
                table: "Preguntas");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Preguntas");

            migrationBuilder.DropColumn(
                name: "PreguntasCongeladas",
                table: "Eventos");

            migrationBuilder.AlterColumn<int>(
                name: "EventoId",
                table: "Preguntas",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Preguntas_Eventos_EventoId",
                table: "Preguntas",
                column: "EventoId",
                principalTable: "Eventos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
