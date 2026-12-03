using System.Text.Json;
using Eden.Data.World.Redemption;
using Eden.Gameplay.Redemption;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Redemption;

internal static class QaRedeemTokenSchema
{
    internal static void Configure(ModelBuilder model) =>
        model
            .Entity<SavedRedeemToken>()
            .Property(token => token.QaOptions)
            .HasColumnName("QaOptions")
            .HasConversion(options => Serialize(options!), json => Deserialize(json));

    private static string Serialize(QaRedeemOptions options) => JsonSerializer.Serialize(options);

    internal static QaRedeemOptions? Deserialize(string value) => JsonSerializer.Deserialize<QaRedeemOptions>(value);

    internal static void Upgrade(WorldDbContext world)
    {
        if (!world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldRedeemToken')").Contains("QaOptions"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldRedeemToken ADD COLUMN QaOptions TEXT");
        }
    }
}
