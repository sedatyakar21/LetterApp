using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClearEmptyCarrierMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // PTT, kabulden önceki sorguda işlemi boş bir satır döndürünce "-" hareket olarak kaydedilmişti:
            // bu sahte hareket ve geçmişteki "PTT: -" notu silinir (kaydın iptal düğmesi yeniden görünür).
            migrationBuilder.Sql("""
                DELETE h FROM LetterStatusHistory h
                JOIN Letters l ON l.Id = h.LetterId
                WHERE l.Carrier IS NOT NULL AND (h.Note = l.Carrier + N': -' OR h.Note LIKE l.Carrier + N': - (%');

                UPDATE Letters SET CarrierLastMovement = NULL, CarrierLastMovementAt = NULL
                WHERE Carrier IS NOT NULL AND CarrierLastMovementAt IS NULL
                  AND (CarrierLastMovement = N'-' OR CarrierLastMovement LIKE N'- (%');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
