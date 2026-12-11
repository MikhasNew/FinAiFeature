using EfcToXamarinAndroid.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EfcToXamarinAndroid.MigrationsHelper.Migrations;

[DbContext(typeof(DataItemContext))]
[Migration("20261212120000_AddPaymentTransactionLink")]
public partial class AddPaymentTransactionLink : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "ExtraPrincipal",
            table: "DebtPayments",
            type: "TEXT",
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<int>(
            name: "TransactionId",
            table: "DebtPayments",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_DebtPayments_TransactionId",
            table: "DebtPayments",
            column: "TransactionId");

        // NOTE: SQLite cannot ADD a foreign key to an existing table via
        // migration; the EF model declares the FK (SetNull) for new DBs and
        // the column is indexed here. Referential cleanup is app-level.
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_DebtPayments_TransactionId",
            table: "DebtPayments");

        migrationBuilder.DropColumn(
            name: "TransactionId",
            table: "DebtPayments");

        migrationBuilder.DropColumn(
            name: "ExtraPrincipal",
            table: "DebtPayments");
    }
}
