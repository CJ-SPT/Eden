using System.Text.Json;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Corporations;

internal static class UpwellOfficeBillingSchema
{
    internal const int Version = 255;
    internal const int NpcOfficeVersion = 256;

    internal static void Configure(ModelBuilder model)
    {
        var invoices = model.Entity<SavedUpwellOfficeInvoice>().ToTable("WorldUpwellOfficeInvoice");
        invoices.HasIndex(row => row.OfficeId).IsUnique().HasFilter("ProcessedAt IS NULL");
        invoices.HasIndex(row => new { row.DebtorId, row.ProcessedAt });
        invoices.HasIndex(row => new { row.CreditorId, row.ProcessedAt });
        invoices.HasIndex(row => new { row.StructureId, row.ProcessedAt });
    }

    internal static void Upgrade(WorldDbContext world, long now)
    {
        // Historical invoice identities survive removal of their office or structure.
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldUpwellOfficeInvoice(
                Id INTEGER PRIMARY KEY, OfficeId INTEGER NOT NULL,
                DebtorId INTEGER NOT NULL, CreditorId INTEGER NOT NULL, StructureId INTEGER NOT NULL,
                IssuedAt INTEGER NOT NULL, DueAt INTEGER NOT NULL CHECK(DueAt>IssuedAt),
                AmountCents INTEGER NOT NULL CHECK(AmountCents>=0), PaidAt INTEGER, PaidByOwnerId INTEGER, ProcessedAt INTEGER);
            CREATE UNIQUE INDEX IF NOT EXISTS IX_WorldUpwellOfficeInvoice_OfficeId
                ON WorldUpwellOfficeInvoice(OfficeId) WHERE ProcessedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_WorldUpwellOfficeInvoice_DebtorId_ProcessedAt
                ON WorldUpwellOfficeInvoice(DebtorId, ProcessedAt);
            CREATE INDEX IF NOT EXISTS IX_WorldUpwellOfficeInvoice_CreditorId_ProcessedAt
                ON WorldUpwellOfficeInvoice(CreditorId, ProcessedAt);
            CREATE INDEX IF NOT EXISTS IX_WorldUpwellOfficeInvoice_StructureId_ProcessedAt
                ON WorldUpwellOfficeInvoice(StructureId, ProcessedAt);
            """
        );
        long previous = LastReservedId(world);
        long due = checked(now + CorporationOfficeBillingRules.PeriodTicks);
        world.Database.ExecuteSql(
            $"""
            INSERT INTO WorldUpwellOfficeInvoice(Id,OfficeId,DebtorId,CreditorId,StructureId,IssuedAt,DueAt,AmountCents)
            SELECT {previous} + ROW_NUMBER() OVER(ORDER BY office.Id), office.Id, office.CorporationId,
                structure.CorporationId, structure.Id, {now}, {due}, office.FeeCents
            FROM WorldCorporationOffice AS office
            JOIN WorldStructure AS structure ON structure.Id=office.StationId
            JOIN WorldCorporation AS tenant ON tenant.Id=office.CorporationId AND tenant.ClosedAt IS NULL
            WHERE structure.State NOT IN ({(int)StructureState.Destroyed}, {(int)StructureState.Unanchored})
                AND NOT EXISTS(SELECT 1 FROM WorldUpwellOfficeInvoice bill
                    WHERE bill.OfficeId=office.Id AND bill.ProcessedAt IS NULL)
            """
        );
        ReserveIds(world);
    }

    internal static void UpgradeNpcOffices(WorldDbContext world, CatalogDbContext catalog, long now)
    {
        var columns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldCorporationOffice')");
        if (!columns.Contains("ImpoundedAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldCorporationOffice ADD COLUMN ImpoundedAt INTEGER");
        }
        var stationIds = world
            .Set<SavedCorporationOffice>()
            .Where(office => office.StationId < StructureRules.FirstStructureId && office.ImpoundedAt == null)
            .Select(office => office.StationId)
            .Distinct()
            .ToArray();
        var owners = stationIds
            .Select(id => (Id: id, Station: catalog.FindStation(id)))
            .Where(entry => entry.Station is { OwnerId: > 0 })
            .Select(entry => new { StationId = entry.Id, entry.Station!.OwnerId })
            .ToArray();
        if (owners.Length == 0)
        {
            return;
        }

        string locations = JsonSerializer.Serialize(owners);
        long previous = LastReservedId(world);
        long due = checked(now + CorporationOfficeBillingRules.PeriodTicks);
        world.Database.ExecuteSql(
            $"""
            INSERT INTO WorldUpwellOfficeInvoice(Id,OfficeId,DebtorId,CreditorId,StructureId,IssuedAt,DueAt,AmountCents)
            SELECT {previous} + ROW_NUMBER() OVER(ORDER BY office.Id), office.Id, office.CorporationId,
                json_extract(station.value,'$.OwnerId'), office.StationId, {now}, {due}, office.FeeCents
            FROM WorldCorporationOffice AS office
            JOIN json_each({locations}) AS station ON json_extract(station.value,'$.StationId')=office.StationId
            JOIN WorldCorporation AS tenant ON tenant.Id=office.CorporationId AND tenant.ClosedAt IS NULL
            WHERE office.ImpoundedAt IS NULL AND NOT EXISTS(SELECT 1 FROM WorldUpwellOfficeInvoice bill
                WHERE bill.OfficeId=office.Id AND bill.ProcessedAt IS NULL)
            """
        );
        ReserveIds(world);
    }

    private static long LastReservedId(WorldDbContext world) =>
        world
            .Database.SqlQueryRaw<long>(
                """
                SELECT MAX(
                    COALESCE((SELECT MAX(seq) FROM sqlite_sequence WHERE name='WorldAllianceBill'),0),
                    COALESCE((SELECT MAX(Id) FROM WorldAllianceBill),0),
                    COALESCE((SELECT MAX(BillId) FROM WorldCorporationWar),0),
                    COALESCE((SELECT MAX(Id) FROM WorldUpwellOfficeInvoice),0)) AS Value
                """
            )
            .Single();

    private static void ReserveIds(WorldDbContext world)
    {
        long maximum = world.Database.SqlQueryRaw<long>("SELECT COALESCE(MAX(Id),0) AS Value FROM WorldUpwellOfficeInvoice").Single();
        if (maximum > 0)
        {
            world.Database.ExecuteSql($"UPDATE sqlite_sequence SET seq=MAX(seq,{maximum}) WHERE name='WorldAllianceBill'");
            world.Database.ExecuteSql(
                $"""
                INSERT INTO sqlite_sequence(name,seq) SELECT 'WorldAllianceBill', {maximum}
                WHERE NOT EXISTS(SELECT 1 FROM sqlite_sequence WHERE name='WorldAllianceBill')
                """
            );
        }
    }
}
