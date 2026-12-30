using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PastureTrack.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Farms",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    TimeZoneId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    LowBatteryPercent = table.Column<int>(type: "INTEGER", nullable: false),
                    OfflineMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    LiveRevision = table.Column<long>(type: "INTEGER", nullable: false),
                    DataSetId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Farms", x => x.Id);
                    table.CheckConstraint("CK_Farms_LowBatteryPercent", "\"LowBatteryPercent\" BETWEEN 0 AND 100");
                    table.CheckConstraint("CK_Farms_OfflineMinutes", "\"OfflineMinutes\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "Devices",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FarmId = table.Column<long>(type: "INTEGER", nullable: false),
                    DeviceIdentifier = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    NormalisedIdentifier = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    Label = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    LastBatteryPercent = table.Column<double>(type: "REAL", nullable: true),
                    LastLatitude = table.Column<double>(type: "REAL", nullable: true),
                    LastLongitude = table.Column<double>(type: "REAL", nullable: true),
                    LastRecordedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastReceivedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Version = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices", x => x.Id);
                    table.CheckConstraint("CK_Devices_Battery", "\"LastBatteryPercent\" BETWEEN 0 AND 100");
                    table.CheckConstraint("CK_Devices_Identifier", "\"NormalisedIdentifier\" <> ''");
                    table.ForeignKey(
                        name: "FK_Devices_Farms_FarmId",
                        column: x => x.FarmId,
                        principalTable: "Farms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Livestock",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FarmId = table.Column<long>(type: "INTEGER", nullable: false),
                    Identifier = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    NormalisedIdentifier = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    Type = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ArchivedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastLatitude = table.Column<double>(type: "REAL", nullable: true),
                    LastLongitude = table.Column<double>(type: "REAL", nullable: true),
                    LastLocationRecordedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LocationStale = table.Column<bool>(type: "INTEGER", nullable: false),
                    LiveRevision = table.Column<long>(type: "INTEGER", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Livestock", x => x.Id);
                    table.CheckConstraint("CK_Livestock_Identifier", "\"NormalisedIdentifier\" <> ''");
                    table.CheckConstraint("CK_Livestock_Position", "\"LastLatitude\" BETWEEN -90 AND 90 AND \"LastLongitude\" BETWEEN -180 AND 180");
                    table.CheckConstraint("CK_Livestock_Type", "\"Type\" IN ('Cattle', 'Sheep')");
                    table.ForeignKey(
                        name: "FK_Livestock_Farms_FarmId",
                        column: x => x.FarmId,
                        principalTable: "Farms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Paddocks",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FarmId = table.Column<long>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false, collation: "NOCASE"),
                    BoundaryJson = table.Column<string>(type: "TEXT", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Paddocks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Paddocks_Farms_FarmId",
                        column: x => x.FarmId,
                        principalTable: "Farms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Alerts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Type = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    LivestockId = table.Column<long>(type: "INTEGER", nullable: true),
                    DeviceId = table.Column<long>(type: "INTEGER", nullable: true),
                    RaisedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AcknowledgedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ResolvedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alerts", x => x.Id);
                    table.CheckConstraint("CK_Alerts_Subject", "(\"Type\" = 'BoundaryBreach' AND \"LivestockId\" IS NOT NULL AND \"DeviceId\" IS NULL) OR (\"Type\" IN ('LowBattery', 'Offline') AND \"DeviceId\" IS NOT NULL AND \"LivestockId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_Alerts_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Alerts_Livestock_LivestockId",
                        column: x => x.LivestockId,
                        principalTable: "Livestock",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeviceAssignments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DeviceId = table.Column<long>(type: "INTEGER", nullable: false),
                    LivestockId = table.Column<long>(type: "INTEGER", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceAssignments", x => x.Id);
                    table.CheckConstraint("CK_DeviceAssignments_Period", "\"EndedAt\" IS NULL OR \"EndedAt\" > \"StartedAt\"");
                    table.ForeignKey(
                        name: "FK_DeviceAssignments_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeviceAssignments_Livestock_LivestockId",
                        column: x => x.LivestockId,
                        principalTable: "Livestock",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Telemetry",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DeviceId = table.Column<long>(type: "INTEGER", nullable: false),
                    LivestockId = table.Column<long>(type: "INTEGER", nullable: true),
                    Latitude = table.Column<double>(type: "REAL", nullable: false),
                    Longitude = table.Column<double>(type: "REAL", nullable: false),
                    BatteryPercent = table.Column<double>(type: "REAL", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Telemetry", x => x.Id);
                    table.CheckConstraint("CK_Telemetry_Battery", "\"BatteryPercent\" BETWEEN 0 AND 100");
                    table.CheckConstraint("CK_Telemetry_Position", "\"Latitude\" BETWEEN -90 AND 90 AND \"Longitude\" BETWEEN -180 AND 180");
                    table.ForeignKey(
                        name: "FK_Telemetry_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Telemetry_Livestock_LivestockId",
                        column: x => x.LivestockId,
                        principalTable: "Livestock",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaddockAssignments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PaddockId = table.Column<long>(type: "INTEGER", nullable: false),
                    LivestockId = table.Column<long>(type: "INTEGER", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaddockAssignments", x => x.Id);
                    table.CheckConstraint("CK_PaddockAssignments_Period", "\"EndedAt\" IS NULL OR \"EndedAt\" > \"StartedAt\"");
                    table.ForeignKey(
                        name: "FK_PaddockAssignments_Livestock_LivestockId",
                        column: x => x.LivestockId,
                        principalTable: "Livestock",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaddockAssignments_Paddocks_PaddockId",
                        column: x => x.PaddockId,
                        principalTable: "Paddocks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_ActiveDevice",
                table: "Alerts",
                columns: new[] { "Type", "DeviceId" },
                unique: true,
                filter: "\"ResolvedAt\" IS NULL AND \"DeviceId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_ActiveLivestock",
                table: "Alerts",
                columns: new[] { "Type", "LivestockId" },
                unique: true,
                filter: "\"ResolvedAt\" IS NULL AND \"LivestockId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_DeviceId",
                table: "Alerts",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_LivestockId",
                table: "Alerts",
                column: "LivestockId");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceAssignments_ActiveDevice",
                table: "DeviceAssignments",
                column: "DeviceId",
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceAssignments_ActiveLivestock",
                table: "DeviceAssignments",
                column: "LivestockId",
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceAssignments_DeviceId_StartedAt",
                table: "DeviceAssignments",
                columns: new[] { "DeviceId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceAssignments_LivestockId_StartedAt",
                table: "DeviceAssignments",
                columns: new[] { "LivestockId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_FarmId",
                table: "Devices",
                column: "FarmId");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_NormalisedIdentifier",
                table: "Devices",
                column: "NormalisedIdentifier",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Livestock_FarmId",
                table: "Livestock",
                column: "FarmId");

            migrationBuilder.CreateIndex(
                name: "IX_Livestock_NormalisedIdentifier",
                table: "Livestock",
                column: "NormalisedIdentifier",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaddockAssignments_ActiveLivestock",
                table: "PaddockAssignments",
                column: "LivestockId",
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PaddockAssignments_LivestockId_StartedAt",
                table: "PaddockAssignments",
                columns: new[] { "LivestockId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PaddockAssignments_PaddockId",
                table: "PaddockAssignments",
                column: "PaddockId");

            migrationBuilder.CreateIndex(
                name: "IX_Paddocks_FarmId_Name",
                table: "Paddocks",
                columns: new[] { "FarmId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Telemetry_DeviceId_RecordedAt",
                table: "Telemetry",
                columns: new[] { "DeviceId", "RecordedAt" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Telemetry_LivestockId_RecordedAt",
                table: "Telemetry",
                columns: new[] { "LivestockId", "RecordedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Alerts");

            migrationBuilder.DropTable(
                name: "DeviceAssignments");

            migrationBuilder.DropTable(
                name: "PaddockAssignments");

            migrationBuilder.DropTable(
                name: "Telemetry");

            migrationBuilder.DropTable(
                name: "Paddocks");

            migrationBuilder.DropTable(
                name: "Devices");

            migrationBuilder.DropTable(
                name: "Livestock");

            migrationBuilder.DropTable(
                name: "Farms");
        }
    }
}
