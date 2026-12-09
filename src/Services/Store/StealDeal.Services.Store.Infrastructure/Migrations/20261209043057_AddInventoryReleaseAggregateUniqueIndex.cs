using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StealDeal.Services.Store.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryReleaseAggregateUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ProcessedMessages_AggregateId_ConsumerName_EventType",
                table: "ProcessedMessages",
                columns: new[] { "AggregateId", "ConsumerName", "EventType" },
                unique: true,
                filter: "[AggregateId] IS NOT NULL AND [EventType] = N'inventory.release_requested'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProcessedMessages_AggregateId_ConsumerName_EventType",
                table: "ProcessedMessages");
        }
    }
}
