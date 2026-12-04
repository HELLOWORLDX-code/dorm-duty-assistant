namespace DormDuty.Core;

public sealed record DutyAssignment(string Person, string Area);
public sealed record DailySchedule(DateOnly Date, bool IsDutyDay, string Status, int RotationIndex, IReadOnlyList<DutyAssignment> Assignments);
