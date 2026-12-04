namespace Taboor_Domain.Entities;

/// <summary>
/// Represents the operating schedule for a specific day of the week at a <see cref="Branch"/>.
/// </summary>
public class BranchWorkingHour
{
    public int Id { get; private set; }
    public Guid BranchId { get; private set; }
    public DayOfWeek DayOfWeek { get; private set; }
    public bool IsOpen { get; private set; }
    public TimeOnly? OpenTime { get; private set; }
    public TimeOnly? CloseTime { get; private set; }

    public Branch Branch { get; private set; } = null!;

    private BranchWorkingHour() { }

    public static BranchWorkingHour Create(
        Guid branchId,
        DayOfWeek dayOfWeek,
        bool isOpen,
        TimeOnly? openTime,
        TimeOnly? closeTime)
    {
        return new BranchWorkingHour
        {
            BranchId = branchId,
            DayOfWeek = dayOfWeek,
            IsOpen = isOpen,
            OpenTime = isOpen ? openTime : null,
            CloseTime = isOpen ? closeTime : null
        };
    }

    public void Update(bool isOpen, TimeOnly? openTime, TimeOnly? closeTime)
    {
        IsOpen = isOpen;
        OpenTime = isOpen ? openTime : null;
        CloseTime = isOpen ? closeTime : null;
    }
}
