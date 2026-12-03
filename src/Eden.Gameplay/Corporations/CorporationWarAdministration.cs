namespace Eden.Gameplay.Corporations;

public enum CorporationWarAllyAdjustment
{
    Activate,
    Deactivate,
    ExtendOneWeek,
}

public interface ICorporationWarAdministration
{
    void SetDeclarationTime(long pilotId, long warId, long declaredAt);
    void SetFinishTime(long pilotId, long warId, long finishesAt);
    void JoinDefender(long pilotId, long warId, int attackerId, int joiningOwnerId);
    void AdjustAlly(long pilotId, long warId, int allyId, CorporationWarAllyAdjustment adjustment);
}
