using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Promuse.Persistence.Migrations
{
    /// <summary>
    /// 示例卡池和活动延到2027年底 / The sample banner and the event beside it ended on 2026-12-31, which left the
    /// headhunting screen with one banner and the event screen with nothing. They run through 2027.
    ///
    /// 只改没动过的 / Only where the end is still the seeded one. The event is edited on the admin page, and
    /// EF's own update would write the seed over the whole of it. The version moves, so an admin page opened
    /// before this cannot save the old date back.
    /// </summary>
    public partial class SampleBannerAndEventThrough2027 : Migration
    {
        private const string Seeded = "2026-12-31T23:59:59+00:00";
        private const string Extended = "2027-12-31T23:59:59+00:00";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => Move(migrationBuilder, Seeded, Extended);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) => Move(migrationBuilder, Extended, Seeded);

        private static void Move(MigrationBuilder migrationBuilder, string from, string to)
        {
            migrationBuilder.Sql(
                $"UPDATE gacha_banners SET ends_at = '{to}' WHERE banner_id = 'event_amiya' AND ends_at = '{from}';");

            migrationBuilder.Sql(
                $"UPDATE game_events SET ends_at = '{to}', definition = jsonb_set(definition, '{{endsAt}}', '\"{to}\"'), " +
                "version = version + 1, updated_at = now() " +
                $"WHERE event_id = 'resonant_dawn' AND ends_at = '{from}';");
        }
    }
}
