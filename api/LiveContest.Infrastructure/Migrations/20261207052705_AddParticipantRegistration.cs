using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LiveContest.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddParticipantRegistration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BasesVersion",
                table: "Participantes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ConsentimientoFecha",
                table: "Participantes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConsentimientoVersion",
                table: "Participantes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IpOrigen",
                table: "Participantes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserAgent",
                table: "Participantes",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BasesVersion",
                table: "Participantes");

            migrationBuilder.DropColumn(
                name: "ConsentimientoFecha",
                table: "Participantes");

            migrationBuilder.DropColumn(
                name: "ConsentimientoVersion",
                table: "Participantes");

            migrationBuilder.DropColumn(
                name: "IpOrigen",
                table: "Participantes");

            migrationBuilder.DropColumn(
                name: "UserAgent",
                table: "Participantes");
        }
    }
}
