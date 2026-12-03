namespace Eden.Gameplay.Dogma;

public abstract record DogmaInspectionItem
{
    public sealed record Item(long Id) : DogmaInspectionItem;

    public sealed record Charge(long ShipId, int FlagId, int TypeId) : DogmaInspectionItem;
}

public sealed record DogmaGraphAttribute(DogmaValue.Attribute Address, double BaseValue, double Value);

public sealed record DogmaGraphModifier(
    int Depth,
    DogmaGraphAttribute Target,
    DogmaOperation Operation,
    double Operand,
    bool ExemptFromStacking,
    IReadOnlyList<DogmaGraphAttribute> Sources
);

public sealed record DogmaAttributeGraph(
    DogmaGraphAttribute Root,
    IReadOnlyList<DogmaGraphModifier> Incoming,
    IReadOnlyList<DogmaGraphModifier> Outgoing
);

public sealed record DogmaAttributeInspection(
    string ItemName,
    string AttributeName,
    bool Stackable,
    bool HighIsGood,
    double? TypeValue,
    double Value,
    DogmaAttributeGraph Graph
);

public interface IPilotDogmaInspection
{
    IReadOnlyDictionary<DogmaAttributeId, double> Attributes(long pilotId, long shipId, DogmaInspectionItem item);
    double Value(long pilotId, long shipId, DogmaInspectionItem item, DogmaAttributeId attribute);
    DogmaAttributeInspection Describe(long pilotId, long shipId, DogmaInspectionItem item, DogmaAttributeId attribute);
}
