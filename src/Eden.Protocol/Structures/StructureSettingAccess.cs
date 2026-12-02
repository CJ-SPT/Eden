using Eden.Gameplay.Structures;

namespace Eden.Protocol.Structures;

internal static class StructureSettingAccess
{
    internal static StructureService? Service(StructureSetting setting) =>
        setting switch
        {
            StructureSetting.None or StructureSetting.CanDock => StructureService.Docking,
            StructureSetting.ReprocessingTax => StructureService.Reprocessing,
            StructureSetting.MarketTax => StructureService.Market,
            StructureSetting.RentOffice => StructureService.Offices,
            StructureSetting.CloneBayTax => StructureService.JumpClone,
            StructureSetting.IndustryTax => StructureService.Industry,
            StructureSetting.BiochemicalReactionTax => StructureService.BiochemicalReactions,
            StructureSetting.HybridReactionTax => StructureService.HybridReactions,
            StructureSetting.CompositeReactionTax => StructureService.CompositeReactions,
            StructureSetting.ManufacturingTax => StructureService.BasicManufacturing,
            StructureSetting.CapitalManufacturingTax => StructureService.CapitalManufacturing,
            StructureSetting.SupercapitalManufacturingTax => StructureService.SupercapitalManufacturing,
            StructureSetting.ResearchTax => StructureService.TimeResearch,
            StructureSetting.InventionTax => StructureService.Invention,
            StructureSetting.JumpBridgeActivation => StructureService.JumpBridge,
            StructureSetting.CynoBeacon => StructureService.CynoBeacon,
            StructureSetting.AutomaticMoonMining => StructureService.AutomaticMoonMining,
            _ => null,
        };
}
