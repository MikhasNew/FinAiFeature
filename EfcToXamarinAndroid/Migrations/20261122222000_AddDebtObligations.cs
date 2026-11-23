using System;
using EfcToXamarinAndroid.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EfcToXamarinAndroid.MigrationsHelper.Migrations;

[DbContext(typeof(DataItemContext))]
[Migration("20261122222000_AddDebtObligations")]
public partial class AddDebtObligations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DebtObligations",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                Type = table.Column<int>(type: "INTEGER", nullable: false),
                Direction = table.Column<int>(type: "INTEGER", nullable: false),
                Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: true),
                PrincipalAmount = table.Column<decimal>(type: "TEXT", nullable: false),
                AnnualInterestRate = table.Column<decimal>(type: "TEXT", nullable: false),
                RepaymentMethod = table.Column<int>(type: "INTEGER", nullable: false),
                StartDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                FirstPaymentDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                TermMonths = table.Column<int>(type: "INTEGER", nullable: true),
                FlexibleDueDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                Notes = table.Column<string>(type: "TEXT", nullable: true),
                IsArchived = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_DebtObligations", x => x.Id));

        migrationBuilder.CreateTable(
            name: "DebtInstallments",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                DebtObligationId = table.Column<int>(type: "INTEGER", nullable: false),
                Number = table.Column<int>(type: "INTEGER", nullable: false),
                DueDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                PrincipalAmount = table.Column<decimal>(type: "TEXT", nullable: false),
                InterestAmount = table.Column<decimal>(type: "TEXT", nullable: false),
                PaidPrincipal = table.Column<decimal>(type: "TEXT", nullable: false),
                PaidInterest = table.Column<decimal>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DebtInstallments", x => x.Id);
                table.ForeignKey(
                    name: "FK_DebtInstallments_DebtObligations_DebtObligationId",
                    column: x => x.DebtObligationId,
                    principalTable: "DebtObligations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "DebtPayments",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                DebtObligationId = table.Column<int>(type: "INTEGER", nullable: false),
                DebtInstallmentId = table.Column<int>(type: "INTEGER", nullable: true),
                PaidAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                Amount = table.Column<decimal>(type: "TEXT", nullable: false),
                PrincipalAmount = table.Column<decimal>(type: "TEXT", nullable: false),
                InterestAmount = table.Column<decimal>(type: "TEXT", nullable: false),
                Note = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DebtPayments", x => x.Id);
                table.ForeignKey(
                    name: "FK_DebtPayments_DebtInstallments_DebtInstallmentId",
                    column: x => x.DebtInstallmentId,
                    principalTable: "DebtInstallments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_DebtPayments_DebtObligations_DebtObligationId",
                    column: x => x.DebtObligationId,
                    principalTable: "DebtObligations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DebtInstallments_DebtObligationId_Number",
            table: "DebtInstallments",
            columns: new[] { "DebtObligationId", "Number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_DebtInstallments_DueDate",
            table: "DebtInstallments",
            column: "DueDate");

        migrationBuilder.CreateIndex(
            name: "IX_DebtPayments_DebtInstallmentId",
            table: "DebtPayments",
            column: "DebtInstallmentId");

        migrationBuilder.CreateIndex(
            name: "IX_DebtPayments_DebtObligationId_PaidAt",
            table: "DebtPayments",
            columns: new[] { "DebtObligationId", "PaidAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "DebtPayments");
        migrationBuilder.DropTable(name: "DebtInstallments");
        migrationBuilder.DropTable(name: "DebtObligations");
    }
}
