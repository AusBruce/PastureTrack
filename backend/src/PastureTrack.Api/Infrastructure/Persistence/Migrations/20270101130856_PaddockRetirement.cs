using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PastureTrack.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaddockRetirement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "RetiredAt",
                table: "Paddocks",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RetiredAt",
                table: "Paddocks");
        }
    }
}
